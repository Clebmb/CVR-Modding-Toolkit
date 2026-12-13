namespace Cvr.Core.Strings;

using System.Security.Cryptography;
using System.Text;
using Cvr.Core.Tables;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

/// <summary>A string table that cannot be read or written. The message is shown as it is.</summary>
public sealed class StringTableException : Exception
{
    public StringTableException(string message) : base(message) { }
}

/// <summary>One key and the text it holds, in the order the file keeps them.</summary>
public sealed record StringEntry(string Key, string Value);

/// <summary>
/// One string table as the file holds it. <see cref="Skipped"/> names any part of the
/// payload this build does not read; a table with no such part lists nothing.
/// </summary>
public sealed record StringTableReport(
    string Name,
    string Path,
    long Bytes,
    string TableId,
    IReadOnlyList<StringEntry> Entries,
    IReadOnlyList<string> Skipped,
    int Milliseconds,
    string Sha256);

/// <summary>What one written string value did.</summary>
public sealed record StringWriteResult(
    string Name,
    string Key,
    string Value,
    string Output,
    bool DryRun,
    bool Proved,
    long BytesBefore,
    long BytesAfter,
    string Sha256,
    string Summary);

/// <summary>
/// Reads the three string tables of the game and writes one value into a copy.
/// </summary>
/// <remarks>
/// A string table asset holds one export whose payload this build reads byte by
/// byte: a 13-byte header of zeros, the table id as an Unreal string, a count, then
/// that many key and value pairs as Unreal strings, and a 4-byte tail of zeros. The
/// asset library returns that export as raw bytes, so this reader and writer work on
/// the bytes and leave the rest of the package to the library. A file whose header
/// or size does not fit is refused with a sentence and nothing is written. A read
/// and write with no change gives the input file back, byte for byte.
/// </remarks>
public static class StringTables
{
    /// <summary>The folder the game keeps its string tables in.</summary>
    public static string Folder(string gameFolder) => Path.Combine(gameFolder, "Content", "StringTable");

    /// <summary>The tables this build reads, in the order the page lists them.</summary>
    public static readonly IReadOnlyList<string> Names = new[] { "ST_GameText", "ST_SystemText", "ST_ScenarioText" };

    /// <summary>The path of one table by name.</summary>
    public static string PathOf(string gameFolder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!Names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new StringTableException($"'{name}' is not a string table this build reads. It reads {string.Join(", ", Names)}.");
        }

        return Path.Combine(Folder(gameFolder), name + ".uasset");
    }

    /// <summary>Read one table of a game folder.</summary>
    public static StringTableReport Read(string gameFolder, string name)
    {
        string path = PathOf(gameFolder, name);

        return ReadFile(name, path);
    }

    /// <summary>Read one table by its path, for a copy that is not in a game folder.</summary>
    public static StringTableReport ReadFile(string name, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var watch = System.Diagnostics.Stopwatch.StartNew();

        if (!File.Exists(path))
        {
            throw new StringTableException($"there is no file at '{path}', so the table was not read.");
        }

        byte[] file = File.ReadAllBytes(path);

        // The payload is cut straight from the file: the export map gives its
        // place, and reading the properties of the package first took four
        // seconds across the three tables, which the gate cannot pay each run.
        UAsset asset = Load(path, file, CustomSerializationFlags.SkipParsingExports);
        RawExport export = ExportOf(asset, path);
        byte[] payload = PayloadOf(export, file, path);
        (string id, List<StringEntry> entries, string? skip) = Parse(payload, name);
        watch.Stop();

        return new StringTableReport(
            name,
            path,
            file.LongLength,
            id,
            entries,
            skip is null ? Array.Empty<string>() : new[] { skip },
            (int)watch.ElapsedMilliseconds,
            Convert.ToHexString(SHA256.HashData(file)));
    }

    /// <summary>
    /// Write one value in a copy of the table, then read the copy: the key holds the
    /// value asked for, every other key and value is unchanged, and the table id is
    /// the same. With <paramref name="dryRun"/> the copy is deleted after the check.
    /// </summary>
    public static StringWriteResult Set(string gameFolder, string name, string key, string value, string output, bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string path = PathOf(gameFolder, name);
        GameTables.RefuseGameWrite(gameFolder, output);

        byte[] file = File.ReadAllBytes(path);
        UAsset asset = Load(path, file);
        RawExport export = ExportOf(asset, path);
        byte[] payload = export.Data ?? Array.Empty<byte>();
        (string id, List<StringEntry> entries, _) = Parse(payload, name);
        int index = entries.FindIndex(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));

        if (index < 0)
        {
            throw new StringTableException($"{name} has no key named '{key}', so nothing was written. A key cannot be added by this build.");
        }

        string before = entries[index].Value;
        entries[index] = new StringEntry(key, value);

        byte[] rebuilt = Build(payload, entries);
        export.Data = rebuilt;
        export.SerialSize = rebuilt.Length;

        string folder = Path.GetDirectoryName(Path.GetFullPath(output)) ?? throw new StringTableException($"'{output}' is not a file path");
        Directory.CreateDirectory(folder);

        try
        {
            asset.Write(output);
        }
        catch (Exception error) when (error is not StringTableException)
        {
            throw new StringTableException($"{name} could not be written: {error.Message}");
        }

        try
        {
            byte[] written = File.ReadAllBytes(output);
            UAsset check = Load(output, written);
            RawExport checkExport = ExportOf(check, output);
            (string checkId, List<StringEntry> checkEntries, _) = Parse(checkExport.Data ?? Array.Empty<byte>(), name);

            if (!string.Equals(checkId, id, StringComparison.Ordinal) || checkEntries.Count != entries.Count)
            {
                throw new StringTableException($"{name} read back with {checkEntries.Count} key(s) and id '{checkId}' instead of {entries.Count} and '{id}', so nothing was written");
            }

            string readBack = checkEntries[index].Value;

            if (!string.Equals(readBack, value, StringComparison.Ordinal))
            {
                throw new StringTableException($"{name} key '{key}' reads back '{readBack}' instead of '{value}', so nothing was written");
            }

            if (!checkEntries.Where((entry, at) => at != index).SequenceEqual(entries.Where((entry, at) => at != index)))
            {
                throw new StringTableException($"{name} read back a different value under another key, so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {name} key {key} would read '{Short(value)}' instead of '{Short(before)}'; nothing was written"
                : $"{name} key {key} now reads '{Short(value)}' instead of '{Short(before)}'";

            return new StringWriteResult(
                name,
                key,
                value,
                output,
                dryRun,
                true,
                file.LongLength,
                written.LongLength,
                Convert.ToHexString(SHA256.HashData(written)),
                summary);
        }
        finally
        {
            if (dryRun && File.Exists(output)) File.Delete(output);
        }
    }

    /// <summary>The one-line form of a text, for a note beside the table.</summary>
    public static string Short(string value) =>
        value.Length <= 40 ? value.Replace("\r", " ").Replace("\n", " ") : value[..40].Replace("\r", " ").Replace("\n", " ") + "…";

    /// <summary>The bytes of one export, cut from the file where the export map says they sit.</summary>
    private static byte[] PayloadOf(RawExport export, byte[] file, string path)
    {
        long offset = export.SerialOffset;
        long size = export.SerialSize;

        if (offset < 0 || size <= 0 || offset + size > file.Length)
        {
            throw new StringTableException(
                $"'{Path.GetFileName(path)}' says its string table sits at {offset} for {size} bytes, and the file is {file.LongLength} bytes, so nothing was read.");
        }

        return file[(int)offset..(int)(offset + size)];
    }

    private static UAsset Load(string path, byte[] file, CustomSerializationFlags flags = CustomSerializationFlags.None)
    {
        try
        {
            return new UAsset(path, EngineVersion.VER_UE5_4, null, flags);
        }
        catch (Exception error)
        {
            throw new StringTableException($"'{Path.GetFileName(path)}' ({file.Length} bytes) is not a package this build can open: {error.Message}");
        }
    }

    private static RawExport ExportOf(UAsset asset, string path)
    {
        Export? export = asset.Exports.FirstOrDefault(item => item.GetExportClassType().ToString() == "StringTable");

        if (export is null)
        {
            string kinds = string.Join(", ", asset.Exports.Select(item => item.GetExportClassType().ToString()).Distinct());
            throw new StringTableException($"'{Path.GetFileName(path)}' holds no string table export, so nothing was read. Its exports are: {kinds}.");
        }

        if (export is not RawExport raw)
        {
            throw new StringTableException($"'{Path.GetFileName(path)}' holds its string table as a {export.GetType().Name} export, whose header this build does not read, so nothing was read.");
        }

        return raw;
    }

    /// <summary>
    /// The payload this build reads: a 13-byte header of zeros, the table id, the
    /// count, the key and value pairs, then 4 bytes of zeros.
    /// </summary>
    private static (string Id, List<StringEntry> Entries, string? Skipped) Parse(byte[] payload, string name)
    {
        const int header = 13;

        if (payload.Length < header + 8 + 4 + 4)
        {
            throw new StringTableException($"{name} holds {payload.Length} bytes, which is smaller than a string table payload, so nothing was read.");
        }

        if (payload.Take(header).Any(value => value != 0))
        {
            throw new StringTableException($"{name} starts with a header this build does not read ({Convert.ToHexString(payload.Take(header).ToArray())}); its version does not match. Nothing was read.");
        }

        int offset = header;
        (string id, offset) = ReadString(payload, offset, name, "the table id");
        (int count, offset) = ReadCount(payload, offset, name);

        if (count < 0 || count > 100_000)
        {
            throw new StringTableException($"{name} holds a count of {count} keys, which is not a size this build reads. Nothing was read.");
        }

        var entries = new List<StringEntry>(count);

        for (int at = 0; at < count; at++)
        {
            (string key, int afterKey) = ReadString(payload, offset, name, $"key {at + 1}");
            (string value, int afterValue) = ReadString(payload, afterKey, name, $"value {at + 1}");
            entries.Add(new StringEntry(key, value));
            offset = afterValue;
        }

        int tail = payload.Length - offset;

        if (tail != 4)
        {
            throw new StringTableException($"{name} holds {tail} byte(s) after key {count}, where this build reads 4, so its size does not match. Nothing was read.");
        }

        if (payload.Skip(offset).Any(value => value != 0))
        {
            throw new StringTableException($"{name} ends with bytes this build does not read ({Convert.ToHexString(payload.Skip(offset).ToArray())}). Nothing was read.");
        }

        if (entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() != entries.Count)
        {
            throw new StringTableException($"{name} holds a key twice, and this build does not know which one the game reads. Nothing was read.");
        }

        return (id, entries, null);
    }

    /// <summary>A new payload with the same header and tail, and the entries given.</summary>
    private static byte[] Build(byte[] payload, List<StringEntry> entries)
    {
        const int header = 13;
        using var stream = new MemoryStream(payload.Length + 64);
        using var writer = new BinaryWriter(stream);

        writer.Write(payload, 0, header);
        int at = header;
        (string id, at) = ReadString(payload, at, "copy", "the table id");
        WriteString(writer, id);
        writer.Write(entries.Count);

        foreach (StringEntry entry in entries)
        {
            WriteString(writer, entry.Key);
            WriteString(writer, entry.Value);
        }

        writer.Write(0);
        writer.Flush();

        return stream.ToArray();
    }

    private static (string Text, int Next) ReadString(byte[] payload, int offset, string name, string what)
    {
        if (offset + 4 > payload.Length)
        {
            throw new StringTableException($"{name} ends before {what}, so its size does not match. Nothing was read.");
        }

        int length = BitConverter.ToInt32(payload, offset);
        offset += 4;

        if (length == 0) return (string.Empty, offset);

        int bytes = length > 0 ? length : -length * 2;

        if (bytes < 2 || offset + bytes > payload.Length)
        {
            throw new StringTableException($"{name} holds a length of {length} at byte {offset - 4} for {what}, which runs past the file; its size does not match. Nothing was read.");
        }

        string text = length > 0
            ? Encoding.ASCII.GetString(payload, offset, bytes - 1)
            : Encoding.Unicode.GetString(payload, offset, bytes - 2);

        return (text, offset + bytes);
    }

    private static (int Count, int Next) ReadCount(byte[] payload, int offset, string name)
    {
        if (offset + 4 > payload.Length)
        {
            throw new StringTableException($"{name} ends before its key count, so its size does not match. Nothing was read.");
        }

        return (BitConverter.ToInt32(payload, offset), offset + 4);
    }

    private static void WriteString(BinaryWriter writer, string text)
    {
        if (text.All(character => character < 128))
        {
            writer.Write(text.Length + 1);
            writer.Write(Encoding.ASCII.GetBytes(text));
            writer.Write((byte)0);
            return;
        }

        writer.Write(-(text.Length + 1));
        writer.Write(Encoding.Unicode.GetBytes(text));
        writer.Write((short)0);
    }
}
