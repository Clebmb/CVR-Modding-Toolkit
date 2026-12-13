namespace Cvr.Core.Deploy;

using System.Security.Cryptography;
using System.Text;

/// <summary>One file for a pak: the path inside it, and the bytes.</summary>
public sealed record PakSource(string Path, byte[] Bytes);

/// <summary>One file as a pak holds it, with where its data starts in the pak.</summary>
public sealed record PakEntry(string Path, long Offset, long PayloadOffset, long Bytes, string Sha256)
{
    /// <summary>The codec the file is stored with, or empty when it is stored as it is.</summary>
    public string Codec { get; init; } = string.Empty;

    /// <summary>True when the file is encrypted.</summary>
    public bool Encrypted { get; init; }
}

/// <summary>What one pak holds, as it was written or as it was read back.</summary>
public sealed record PakReport(
    string Path,
    string MountPoint,
    int Version,
    long Bytes,
    string Sha256,
    IReadOnlyList<PakEntry> Entries)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() =>
        $"pak version {Version}, mount point '{MountPoint}', {Entries.Count} file(s), {Bytes} bytes, sha256 {Sha256}";
}

/// <summary>
/// A writer and a reader for the engine's own pak, version 11, which is the version
/// the game's own <c>CVR-Windows.pak</c> uses. Every file is written stored, with no
/// compression and no encryption, and the index is the three-part one: a primary index
/// with the bit-packed records, a path hash index, and a full directory index, each
/// with its own SHA-1. The reader walks all of it again, so a write can be checked
/// against the engine's own layout without the engine.
/// </summary>
public static class PakFile
{
    /// <summary>The engine's magic number: <c>0x5A6F12E1</c>.</summary>
    public const uint Magic = 0x5A6F12E1;

    /// <summary>The pak version the game's own pak uses.</summary>
    public const int Version = 11;

    /// <summary>The mount point the game's own pak uses: three folders up.</summary>
    public const string MountPoint = "../../../";

    /// <summary>The extension the engine mounts.</summary>
    public const string Extension = ".pak";

    private const int MethodSlots = 5;
    private const int MethodSlotBytes = 32;
    private const int LocalHeader = 53;

    /// <summary>
    /// Write one pak holding every source, each stored, and read it straight back.
    /// A pak that does not read back as it was written throws, so a caller never
    /// has a file it cannot explain.
    /// </summary>
    public static PakReport Build(string output, IEnumerable<PakSource> sources)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        var files = (sources ?? throw new ArgumentNullException(nameof(sources))).ToList();

        if (files.Count == 0)
        {
            throw new ArgumentException("a pak needs at least one file, and none was named.", nameof(sources));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        long dataSize = 0;

        foreach (PakSource file in files)
        {
            string path = CheckPath(file.Path);

            if (!seen.Add(path))
            {
                throw new ArgumentException($"two files are called '{path}', so a reader could not tell them apart.", nameof(sources));
            }

            paths.Add(path);
            dataSize += LocalHeader + file.Bytes.Length;
        }

        byte[] data = new byte[dataSize];
        var blob = new MemoryStream();
        var offsets = new List<long>();
        long at = 0;

        for (int index = 0; index < files.Count; index++)
        {
            PakSource file = files[index];
            offsets.Add(blob.Length);

            using (var record = new BinaryWriter(blob, Encoding.UTF8, leaveOpen: true))
            {
                record.Write(0xE0000000u);
                record.Write((uint)at);
                record.Write((uint)file.Bytes.Length);
            }

            WriteLocalHeader(data, at, file.Bytes);
            Array.Copy(file.Bytes, 0, data, at + LocalHeader, file.Bytes.Length);
            at += LocalHeader + file.Bytes.Length;
        }

        byte[] phi = PathHashIndex(paths, offsets);
        byte[] fullDirectory = FullDirectoryIndex(paths, offsets);
        byte[] encoded = blob.ToArray();
        long indexOffset = dataSize;
        long primarySize = PrimarySize(encoded.Length);
        long phiOffset = indexOffset + primarySize;
        long fullDirectoryOffset = phiOffset + phi.Length;
        byte[] primary = Primary(MountPoint, paths.Count, phi, phiOffset, fullDirectory, fullDirectoryOffset, encoded);
        byte[] footer = Footer(indexOffset, primary);

        if (primary.Length != primarySize)
        {
            throw new InvalidDataException($"the index was measured at {primarySize} bytes and built at {primary.Length}.");
        }

        string target = Path.GetFullPath(output);
        string? parent = Path.GetDirectoryName(target);

        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        string temporary = target + ".building";

        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                stream.Write(data);
                stream.Write(primary);
                stream.Write(phi);
                stream.Write(fullDirectory);
                stream.Write(footer);
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        PakReport report = Read(target);

        if (report.Version != Version || report.MountPoint != MountPoint || report.Entries.Count != files.Count)
        {
            throw new InvalidDataException(
                $"{Path.GetFileName(target)} was written with {report.Entries.Count} file(s) and version {report.Version}, " +
                $"and not the {files.Count} file(s) and version {Version} it was meant to hold.");
        }

        for (int index = 0; index < files.Count; index++)
        {
            byte[] held = ReadEntry(target, report.Entries[index].Path, report);

            if (!held.AsSpan().SequenceEqual(files[index].Bytes))
            {
                throw new InvalidDataException(
                    $"{Path.GetFileName(target)} was written, and '{report.Entries[index].Path}' does not read back as it was written.");
            }
        }

        return report;
    }

    /// <summary>Read a pak's footer, index and entry list, and check every hash in it.</summary>
    public static PakReport Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string full = Path.GetFullPath(path);

        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"there is no pak at '{full}', so nothing was read.", full);
        }

        byte[] whole = File.ReadAllBytes(full);
        long magic = FindMagic(whole);
        long footer = magic - 17;

        using var stream = new MemoryStream(whole, writable: false);
        using var reader = new BinaryReader(stream);

        stream.Position = footer + 16;
        byte encrypted = reader.ReadByte();

        if (encrypted != 0)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} holds an encrypted index, and this build does not decrypt one.");
        }

        if (reader.ReadUInt32() != Magic)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} does not hold the engine's magic number, so it is not a pak.");
        }

        int version = reader.ReadInt32();
        long indexOffset = reader.ReadInt64();
        long indexSize = reader.ReadInt64();
        byte[] indexHash = reader.ReadBytes(20);
        byte[] methods = reader.ReadBytes(MethodSlots * MethodSlotBytes);
        var codecs = new List<string>();

        for (int slot = 0; slot < MethodSlots; slot++)
        {
            string name = Encoding.ASCII.GetString(methods, slot * MethodSlotBytes, MethodSlotBytes).TrimEnd('\0');
            codecs.Add(name);
        }

        if (version != Version)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} is pak version {version}; this build reads version {Version}.");
        }

        if (indexOffset < 0 || indexSize <= 0 || indexOffset + indexSize > whole.Length)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} names an index at {indexOffset} of {indexSize} bytes, which is not inside the file.");
        }

        byte[] index = whole.AsSpan((int)indexOffset, (int)indexSize).ToArray();

        if (!SHA1.HashData(index).AsSpan().SequenceEqual(indexHash))
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} holds an index whose sha1 does not match the one in its footer.");
        }

        using var primary = new BinaryReader(new MemoryStream(index, writable: false));
        string mount = ReadString(primary);
        uint count = primary.ReadUInt32();
        primary.ReadUInt64(); // the path hash seed

        var entries = new List<PakEntry>();
        bool hasPathHash = primary.ReadInt32() != 0;

        if (hasPathHash)
        {
            long pathHashOffset = primary.ReadInt64();
            long pathHashSize = primary.ReadInt64();
            byte[] pathHash = primary.ReadBytes(20);

            if (pathHashOffset < 0 || pathHashSize < 0 || pathHashOffset + pathHashSize > whole.Length)
            {
                throw new InvalidDataException($"{Path.GetFileName(full)} names a path hash index outside the file.");
            }

            if (!SHA1.HashData(whole.AsSpan((int)pathHashOffset, (int)pathHashSize)).AsSpan().SequenceEqual(pathHash))
            {
                throw new InvalidDataException($"{Path.GetFileName(full)} holds a path hash index whose sha1 does not match its header.");
            }
        }

        if (primary.ReadInt32() == 0)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} holds no full directory index, so its file names cannot be read.");
        }

        long directoryOffset = primary.ReadInt64();
        long directorySize = primary.ReadInt64();
        byte[] directoryHash = primary.ReadBytes(20);

        if (directoryOffset < 0 || directorySize <= 0 || directoryOffset + directorySize > whole.Length)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} names a directory index outside the file.");
        }

        byte[] directory = whole.AsSpan((int)directoryOffset, (int)directorySize).ToArray();

        if (!SHA1.HashData(directory).AsSpan().SequenceEqual(directoryHash))
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} holds a directory index whose sha1 does not match its header.");
        }

        int encodedSize = primary.ReadInt32();
        byte[] encoded = primary.ReadBytes(encodedSize);

        if (primary.ReadInt32() != 0)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} holds full entries outside its index, which this build does not read.");
        }

        using var directories = new BinaryReader(new MemoryStream(directory, writable: false));
        int directoryCount = directories.ReadInt32();

        for (int index0 = 0; index0 < directoryCount; index0++)
        {
            string folder = ReadString(directories);
            int files = directories.ReadInt32();

            for (int index1 = 0; index1 < files; index1++)
            {
                string name = ReadString(directories);
                int location = directories.ReadInt32();
                string path2 = (folder.StartsWith('/') ? folder[1..] : folder) + name;

                if (location < 0 || location + 12 > encoded.Length)
                {
                    throw new InvalidDataException($"{Path.GetFileName(full)} points '{path2}' at {location} in its records, which is not inside them.");
                }

                using var records = new BinaryReader(new MemoryStream(encoded, writable: false));
                records.BaseStream.Position = location;
                uint flags = records.ReadUInt32();
                int method = (int)((flags >> 23) & 0x3f);
                int blocks = (int)((flags >> 6) & 0xffff);
                bool isEncrypted = (flags & (1u << 22)) != 0;

                if ((flags & 0x3f) == 0x3f)
                {
                    records.ReadUInt32(); // the block size, written before the offset
                }

                long offset = (flags & (1u << 31)) != 0 ? records.ReadUInt32() : records.ReadInt64();
                long uncompressed = (flags & (1u << 30)) != 0 ? records.ReadUInt32() : records.ReadInt64();
                long size = method == 0
                    ? uncompressed
                    : (flags & (1u << 29)) != 0 ? records.ReadUInt32() : records.ReadInt64();

                if (method != 0 && blocks > 0 && (blocks > 1 || isEncrypted))
                {
                    for (int block = 0; block < blocks; block++)
                    {
                        records.ReadUInt32();
                    }
                }

                long header = LocalHeader + (method == 0 ? 0 : 4 + (16 * blocks));

                if (offset < 0 || size < 0 || offset + header + size > indexOffset)
                {
                    throw new InvalidDataException($"{Path.GetFileName(full)} points '{path2}' at {offset} of {size} bytes, which is not inside its data.");
                }

                string codec = method == 0
                    ? string.Empty
                    : method - 1 < codecs.Count && codecs[method - 1].Length > 0 ? codecs[method - 1] : $"method {method}";

                entries.Add(new PakEntry(path2, offset, offset + header, size, Hash(whole.AsSpan((int)(offset + header), (int)size)))
                {
                    Codec = codec,
                    Encrypted = isEncrypted,
                });
            }
        }

        if (entries.Count != count)
        {
            throw new InvalidDataException($"{Path.GetFileName(full)} says it holds {count} file(s), and its directory index names {entries.Count}.");
        }

        return new PakReport(full, mount, version, whole.Length, Hash(whole), entries);
    }

    /// <summary>
    /// The bytes one entry holds, decoded when this build can decode them. A stored file
    /// comes back as it is; a Zlib or Gzip file is decompressed block by block; any other
    /// codec, Oodle among them, is refused with the codec's name in the sentence.
    /// </summary>
    public static byte[] ReadEntry(string path, string entryPath, PakReport? report = null)
    {
        PakReport pak = report ?? Read(path);
        PakEntry entry = pak.Entries.FirstOrDefault(item => item.Path.Equals(entryPath, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{Path.GetFileName(path)} holds no '{entryPath}'.");

        if (entry.Encrypted)
        {
            throw new InvalidDataException($"'{entry.Path}' is encrypted, and this build does not hold the key.");
        }

        byte[] whole = File.ReadAllBytes(pak.Path);
        using var reader = new BinaryReader(new MemoryStream(whole, (int)entry.Offset, whole.Length - (int)entry.Offset, writable: false));

        if (reader.ReadInt64() != 0)
        {
            throw new InvalidDataException($"'{entry.Path}' holds a local offset other than 0, and this build writes 0 there.");
        }

        long size = reader.ReadInt64();
        long uncompressed = reader.ReadInt64();
        int method = reader.ReadInt32();
        byte[] hash = reader.ReadBytes(20);
        long headerSize = LocalHeader;
        var blocks = new List<(long Start, long End)>();

        if (method != 0)
        {
            int count = reader.ReadInt32();

            for (int block = 0; block < count; block++)
            {
                blocks.Add((reader.ReadInt64(), reader.ReadInt64()));
            }

            headerSize += 4 + (16 * count);
        }

        reader.ReadByte();
        reader.ReadUInt32();

        if (size != entry.Bytes || (method == 0) != (entry.Codec.Length == 0) || (method == 0 && uncompressed != size))
        {
            throw new InvalidDataException($"'{entry.Path}' holds a local header that does not agree with its index record.");
        }

        byte[] payload = whole.AsSpan((int)(entry.Offset + headerSize), (int)size).ToArray();

        if (!SHA1.HashData(payload).AsSpan().SequenceEqual(hash))
        {
            throw new InvalidDataException($"'{entry.Path}' holds bytes whose sha1 does not match its local header.");
        }

        if (method == 0)
        {
            return payload;
        }

        string codec = entry.Codec.ToLowerInvariant();

        if (codec is not ("zlib" or "gzip"))
        {
            throw new InvalidDataException(
                $"'{entry.Path}' is compressed with {entry.Codec}, and this build has no decoder for it. " +
                "The game keeps its Oodle decoder inside CVR-Win64-Shipping.exe and exports none of it, so no decoder can be added and this build reads no block of it.");
        }

        var output = new MemoryStream();

        foreach ((long start, long end) in blocks.Count == 0 ? new List<(long, long)> { (headerSize, headerSize + size) } : blocks)
        {
            byte[] block = whole.AsSpan((int)start, (int)(end - start)).ToArray();

            using Stream decoder = codec == "zlib"
                ? new System.IO.Compression.ZLibStream(new MemoryStream(block), System.IO.Compression.CompressionMode.Decompress)
                : new System.IO.Compression.GZipStream(new MemoryStream(block), System.IO.Compression.CompressionMode.Decompress);
            decoder.CopyTo(output);
        }

        if (output.Length != uncompressed)
        {
            throw new InvalidDataException(
                $"'{entry.Path}' decodes to {output.Length} bytes, and its header says {uncompressed}.");
        }

        return output.ToArray();
    }

    /// <summary>A path inside a pak: mount-relative, forward slashes, plain ASCII.</summary>
    public static string CheckPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string text = path.Replace('\\', '/').Trim().TrimStart('/');

        if (text.Length == 0)
        {
            throw new ArgumentException("a file in a pak needs a path.", nameof(path));
        }

        if (text.Contains("..", StringComparison.Ordinal) || text.Contains(':'))
        {
            throw new ArgumentException($"'{path}' leaves the mount point, so it was not written to a pak.", nameof(path));
        }

        foreach (char character in text)
        {
            if (character > 126 || character < 32)
            {
                throw new ArgumentException($"'{path}' holds a character this build does not write to a pak.", nameof(path));
            }
        }

        return text;
    }

    private static long FindMagic(byte[] whole)
    {
        long start = Math.Max(0, whole.Length - 512);

        for (long at = whole.Length - 4; at >= start; at--)
        {
            if (BitConverter.ToUInt32(whole, (int)at) == Magic)
            {
                return at;
            }
        }

        throw new InvalidDataException("this file holds no pak magic number near its end, so it is not a pak this build reads.");
    }

    private static long PrimarySize(int encodedSize) =>
        4 + MountPoint.Length + 1 + 4 + 8 + 4 + (8 + 8 + 20) + 4 + (8 + 8 + 20) + 4 + encodedSize + 4;

    private static byte[] Primary(string mount, int count, byte[] phi, long phiOffset, byte[] fullDirectory, long directoryOffset, byte[] encoded)
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        WriteString(writer, mount);
        writer.Write((uint)count);
        writer.Write(0ul);
        writer.Write(1);
        writer.Write(phiOffset);
        writer.Write((long)phi.Length);
        writer.Write(SHA1.HashData(phi));
        writer.Write(1);
        writer.Write(directoryOffset);
        writer.Write((long)fullDirectory.Length);
        writer.Write(SHA1.HashData(fullDirectory));
        writer.Write(encoded.Length);
        writer.Write(encoded);
        writer.Write(0);
        writer.Flush();

        return stream.ToArray();
    }

    private static byte[] PathHashIndex(IReadOnlyList<string> paths, IReadOnlyList<long> offsets)
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write((uint)paths.Count);

        for (int index = 0; index < paths.Count; index++)
        {
            writer.Write(PathHash(paths[index]));
            writer.Write((uint)offsets[index]);
        }

        writer.Write(0); // an empty pruned directory index
        writer.Flush();

        return stream.ToArray();
    }

    private static byte[] FullDirectoryIndex(IReadOnlyList<string> paths, IReadOnlyList<long> offsets)
    {
        var folders = new SortedDictionary<string, List<(string Name, long Offset)>>(StringComparer.Ordinal);

        for (int index = 0; index < paths.Count; index++)
        {
            string path = paths[index];
            int cut = path.LastIndexOf('/');
            string folder = cut < 0 ? "/" : path[..(cut + 1)];
            string name = cut < 0 ? path : path[(cut + 1)..];

            if (!folders.TryGetValue(folder, out List<(string Name, long Offset)>? files))
            {
                files = new List<(string Name, long Offset)>();
                folders[folder] = files;
            }

            files.Add((name, offsets[index]));
        }

        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(folders.Count);

        foreach (var folder in folders)
        {
            WriteString(writer, folder.Key);
            writer.Write(folder.Value.Count);

            foreach (var file in folder.Value)
            {
                WriteString(writer, file.Name);
                writer.Write((int)file.Offset);
            }
        }

        writer.Flush();

        return stream.ToArray();
    }

    private static byte[] Footer(long indexOffset, byte[] primary)
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(new byte[16]);
        writer.Write((byte)0);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(indexOffset);
        writer.Write((long)primary.Length);
        writer.Write(SHA1.HashData(primary));
        writer.Write(new byte[MethodSlots * MethodSlotBytes]);
        writer.Flush();

        return stream.ToArray();
    }

    private static void WriteLocalHeader(byte[] data, long at, byte[] payload)
    {
        using var writer = new BinaryWriter(new MemoryStream(data, (int)at, LocalHeader, writable: true), Encoding.UTF8, leaveOpen: true);

        writer.Write(0L);
        writer.Write((long)payload.Length);
        writer.Write((long)payload.Length);
        writer.Write(0);
        writer.Write(SHA1.HashData(payload));
        writer.Write((byte)0);
        writer.Write(0);
        writer.Flush();
    }

    private static void WriteString(BinaryWriter writer, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        writer.Write(bytes.Length + 1);
        writer.Write(bytes);
        writer.Write((byte)0);
    }

    private static string ReadString(BinaryReader reader)
    {
        int length = reader.ReadInt32();

        if (length == 0)
        {
            return string.Empty;
        }

        if (length < 0)
        {
            byte[] wide = reader.ReadBytes(-length * 2);
            return Encoding.Unicode.GetString(wide).TrimEnd('\0');
        }

        byte[] bytes = reader.ReadBytes(length);
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0');
    }

    /// <summary>The path hash the engine looks a file up by: FNV-1a 64, lowercased, UTF-16.</summary>
    private static ulong PathHash(string path)
    {
        const ulong basis = 0xcbf29ce484222325;
        const ulong prime = 0x00000100000001b3;
        ulong hash = basis;

        foreach (char character in path.ToLowerInvariant())
        {
            foreach (byte value in BitConverter.GetBytes(character))
            {
                hash ^= value;
                hash *= prime;
            }
        }

        return hash;
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
