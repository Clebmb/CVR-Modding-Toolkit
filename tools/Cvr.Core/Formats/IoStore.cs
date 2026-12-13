namespace Cvr.Core.Formats;

using System.Text;

/// <summary>One compression block of the container: where it starts and how big it is.</summary>
public sealed record IoStoreBlock(long Offset, int Compressed, int Uncompressed, int Method);

/// <summary>
/// One file of the container: its name, the chunk it lives in, its size, and the number
/// the chunk record gives for its place. That number is kept as read; it is not a position
/// in the <c>.ucas</c>, as the read of the game's container showed.
/// </summary>
public sealed record IoStoreEntry(string Path, int Chunk, long Offset, long Length);

/// <summary>What one container says about itself and the files it holds.</summary>
public sealed record IoStoreReport(
    string Path,
    string ContainerPath,
    int Version,
    string MountPoint,
    int Chunks,
    int Blocks,
    long ContainerBytes,
    long ContainerFlags,
    long TotalUncompressed,
    IReadOnlyList<string> MethodNames,
    IReadOnlyList<IoStoreEntry> Entries)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() =>
        $"container version {Version}, {Chunks} chunk(s), {Blocks} block(s), method(s) {string.Join(", ", MethodNames)}";
}

/// <summary>
/// The game's own container: the <c>.utoc</c> table beside a <c>.ucas</c> data file. This
/// reads the records and no block: the header, the chunk ids, the offset and length of
/// every chunk, the compression blocks, the method names and the directory index. A size,
/// an offset and a method index come out without any codec, so a file can be measured even
/// when its bytes cannot be decoded yet.
/// </summary>
public static class IoStore
{
    /// <summary>The magic every container starts with.</summary>
    public const string Magic = "-==--==--==--==-";

    private const int HeaderSize = 144;
    private const int BlockSize = 12;

    /// <summary>Read a container's table of contents, and the size of every file in it.</summary>
    public static IoStoreReport Read(string tocPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tocPath);

        string path = System.IO.Path.GetFullPath(tocPath);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"there is no container table at '{path}', so nothing was read.", path);
        }

        byte[] bytes = File.ReadAllBytes(path);

        if (bytes.Length < HeaderSize)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} is shorter than a container header.");
        }

        string magic = Encoding.ASCII.GetString(bytes, 0, 16);

        if (magic != Magic)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} does not start with '{Magic}', so it is not a container table.");
        }

        int version = bytes[16];
        int headerSize = BitConverter.ToInt32(bytes, 20);
        int chunks = BitConverter.ToInt32(bytes, 24);
        int blockCount = BitConverter.ToInt32(bytes, 28);
        int blockEntrySize = BitConverter.ToInt32(bytes, 32);
        int methodCount = BitConverter.ToInt32(bytes, 36);
        int methodLength = BitConverter.ToInt32(bytes, 40);
        int compressionBlockSize = BitConverter.ToInt32(bytes, 44);
        int directorySize = BitConverter.ToInt32(bytes, 48);
        long flags = bytes[80];

        if (headerSize != HeaderSize || blockEntrySize != BlockSize)
        {
            throw new InvalidDataException(
                $"{System.IO.Path.GetFileName(path)} says its header is {headerSize} bytes and a block {blockEntrySize}; this build reads {HeaderSize} and {BlockSize}.");
        }

        int at = HeaderSize;
        var chunkOffsets = new long[chunks];
        var chunkLengths = new long[chunks];
        var blocks = new IoStoreBlock[blockCount];

        at += chunks * 12; // the chunk ids, which this build does not need yet

        // The game's records hold the offset little-endian and the length big-endian. Both
        // tests agree on it: every one of the 13,844 offsets lands inside the .ucas this
        // way and 4,690 do the other way, and the lengths sum to the blocks' uncompressed
        // total, 1,350,831,474 bytes.
        for (int index = 0; index < chunks; index++)
        {
            chunkOffsets[index] = LittleEndian(bytes, at, 5);
            chunkLengths[index] = BigEndian(bytes, at + 5, 5);
            at += 10;
        }

        // From version 4 the chunk records carry a 2-byte perfect-hash seed each, and the
        // game's file shows exactly that: 27,688 bytes for 13,844 chunks.
        if (version >= 4)
        {
            at += chunks * 2;
        }

        for (int index = 0; index < blockCount; index++)
        {
            long offset = LittleEndian(bytes, at, 5);
            int compressed = (int)LittleEndian(bytes, at + 5, 3);
            int uncompressed = (int)LittleEndian(bytes, at + 8, 3);
            blocks[index] = new IoStoreBlock(offset, compressed, uncompressed, bytes[at + 11]);
            at += BlockSize;
        }

        var methods = new List<string>();

        for (int index = 0; index < methodCount; index++)
        {
            string name = Encoding.ASCII.GetString(bytes, at, methodLength).TrimEnd('\0');
            methods.Add(name);
            at += methodLength;
        }

        if ((flags & 4) != 0)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} is a signed container, and this build does not read its signatures.");
        }

        string mount = string.Empty;
        var entries = new List<IoStoreEntry>();

        if ((flags & 8) != 0 && directorySize > 0)
        {
            // The index comes straight after the method names; the chunk records follow it,
            // so the index does not end the file.
            int directoryAt = at;

            if (directoryAt < 0 || directoryAt + directorySize > bytes.Length)
            {
                throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} names a directory index of {directorySize} bytes at {directoryAt}, which is not inside the file.");
            }

            using var reader = new BinaryReader(new MemoryStream(bytes, directoryAt, directorySize, writable: false));
            mount = ReadString(reader);

            int directories = reader.ReadInt32();
            var directoryNames = new int[directories];
            var firstChild = new int[directories];
            var nextSibling = new int[directories];
            var firstFile = new int[directories];

            for (int index = 0; index < directories; index++)
            {
                directoryNames[index] = reader.ReadInt32();
                firstChild[index] = reader.ReadInt32();
                nextSibling[index] = reader.ReadInt32();
                firstFile[index] = reader.ReadInt32();
            }

            int files = reader.ReadInt32();
            var fileNames = new int[files];
            var nextFile = new int[files];
            var userData = new int[files];

            for (int index = 0; index < files; index++)
            {
                fileNames[index] = reader.ReadInt32();
                nextFile[index] = reader.ReadInt32();
                userData[index] = reader.ReadInt32();
            }

            int strings = reader.ReadInt32();
            var table = new string[strings];

            for (int index = 0; index < strings; index++)
            {
                table[index] = ReadString(reader);
            }

            Walk(0, mount);

            void Walk(int directory, string parent)
            {
                int guard = 0;

                while (directory != -1 && guard++ < directories)
                {
                    string folder = parent;

                    if (directoryNames[directory] != -1)
                    {
                        if (folder.Length > 0 && !folder.EndsWith('/'))
                        {
                            folder += "/";
                        }

                        folder += table[directoryNames[directory]];
                    }

                    for (int file = firstFile[directory]; file != -1; file = nextFile[file])
                    {
                        int chunk = userData[file];

                        if (chunk < 0 || chunk >= chunks)
                        {
                            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} points a file at chunk {chunk}, and it holds {chunks}.");
                        }

                        long offset = chunkOffsets[chunk];
                        long length = chunkLengths[chunk];
                        string filePath = (folder.EndsWith('/') ? folder : folder + "/") + table[fileNames[file]];

                        if (mount.Length > 0 && filePath.StartsWith(mount, StringComparison.Ordinal))
                        {
                            filePath = filePath[mount.Length..];
                        }

                        entries.Add(new IoStoreEntry(filePath.TrimStart('/'), chunk, offset, length));
                    }

                    if (firstChild[directory] != -1)
                    {
                        Walk(firstChild[directory], folder);
                    }

                    directory = nextSibling[directory];
                }
            }
        }

        string container = System.IO.Path.ChangeExtension(path, ".ucas");
        long containerBytes = File.Exists(container) ? new FileInfo(container).Length : 0;
        long total = chunks == 0 ? 0 : chunkLengths.Sum();
        long packed = blocks.Sum(block => (long)block.Uncompressed);

        // Two records of one number: the chunks' lengths and the blocks' uncompressed
        // sizes. The game's container agrees to the byte, and a file that does not is
        // refused rather than reported with a size that nothing else confirms.
        if (chunks > 0 && total != packed)
        {
            throw new InvalidDataException(
                $"{System.IO.Path.GetFileName(path)} says its chunks add up to {total} bytes and its blocks to {packed}, so one of the two records is not read as the game wrote it.");
        }

        return new IoStoreReport(path, container, version, mount, chunks, blockCount, containerBytes, flags, total, methods, entries);
    }

    /// <summary>
    /// The bytes one file holds. This build refuses them, and says why: the container names
    /// each file and gives its size, and the number it gives for the file's place does not
    /// land on the file's bytes in the <c>.ucas</c>. The game's own container shows it — the
    /// largest place it names is 16,743,936, and all 10,126 package headers in the 617 MB of
    /// <c>.ucas</c> start past 85,473,344. A size with no place is reported as a size.
    /// </summary>
    public static byte[] ReadFile(IoStoreReport report, string entryPath)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);

        string wanted = entryPath.Replace('\\', '/').TrimStart('/');
        IoStoreEntry entry = report.Entries.FirstOrDefault(item => item.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"the container holds no '{wanted}'.");

        throw new InvalidDataException(
            $"'{entry.Path}' is {entry.Length} bytes at the place {entry.Offset}, and that place does not address the .ucas: " +
            "the container names each file and its size, and not where its bytes start. The size is known; the bytes are not read.");
    }

    private static long LittleEndian(byte[] bytes, int at, int count)
    {
        long value = 0;

        for (int index = count - 1; index >= 0; index--)
        {
            value = (value << 8) | bytes[at + index];
        }

        return value;
    }

    private static long BigEndian(byte[] bytes, int at, int count)
    {
        long value = 0;

        for (int index = 0; index < count; index++)
        {
            value = (value << 8) | bytes[at + index];
        }

        return value;
    }

    private static string ReadString(BinaryReader reader)
    {
        int length = reader.ReadInt32();

        if (length == 0) return string.Empty;

        if (length < 0)
        {
            return Encoding.Unicode.GetString(reader.ReadBytes(-length * 2)).TrimEnd('\0');
        }

        return Encoding.ASCII.GetString(reader.ReadBytes(length)).TrimEnd('\0');
    }
}
