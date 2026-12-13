namespace Cvr.Core.Locres;

using System.Security.Cryptography;
using System.Text;
using Cvr.Core.Tables;

/// <summary>A locres file that cannot be read or written. The message is shown as it is.</summary>
public sealed class LocresException : Exception
{
    public LocresException(string message) : base(message) { }
}

/// <summary>One text in the file's table, with how many keys point at it.</summary>
public sealed record LocresText(int Index, string Value, int References);

/// <summary>One key: its namespace, its hash, and the text it shows.</summary>
public sealed record LocresEntry(string Namespace, string Key, uint KeyHash, uint SourceHash, int TextIndex, string Value);

/// <summary>One locres file as it is on disk.</summary>
public sealed record LocresReport(
    string Path,
    long Bytes,
    int Version,
    long TextTableOffset,
    int EntryCount,
    int NamespaceCount,
    IReadOnlyList<string> Namespaces,
    IReadOnlyList<LocresText> Texts,
    IReadOnlyList<LocresEntry> Entries,
    string Sha256,
    int Milliseconds);

/// <summary>What one written text did.</summary>
public sealed record LocresWriteResult(
    string Path,
    string Namespace,
    string Key,
    string Value,
    string Output,
    bool DryRun,
    bool Proved,
    bool Shared,
    long BytesBefore,
    long BytesAfter,
    string Sha256,
    string Summary);

/// <summary>
/// Reads and writes <c>Content/Localization/&lt;Game&gt;/&lt;locale&gt;/&lt;Game&gt;.locres</c>.
/// </summary>
/// <remarks>
/// The file starts with 16 bytes of magic, then one byte of version, then the place
/// of the text table as a 64-bit offset. Then comes the key section: a count of
/// entries, a count of namespaces, and for each namespace its name hash, its name
/// and its keys, each key with its own hash, its name, a hash of the source text it
/// was translated from, and the index of the text in the table. The text table sits
/// at that offset: a count, then each text with a count of the keys that use it.
/// Two keys that show the same text share one entry, so writing a text that another
/// key uses adds a new entry and leaves the shared one alone.
/// </remarks>
public static class LocresFile
{
    /// <summary>The 16 bytes every optimized locres file starts with.</summary>
    public static readonly byte[] Magic =
    {
        0x0e, 0x14, 0x74, 0x75, 0x67, 0x4a, 0x03, 0xfc, 0x4a, 0x15, 0x90, 0x9d, 0xc3, 0x37, 0x7f, 0x1b,
    };

    /// <summary>The versions this build reads: 2 has CRC32 hashes, 3 has CityHash hashes.</summary>
    public static readonly IReadOnlyList<int> Versions = new[] { 3 };

    /// <summary>The locres file of one game folder and locale.</summary>
    public static string PathOf(string gameFolder, string culture = "en") =>
        System.IO.Path.Combine(gameFolder, "Content", "Localization", "Game", culture, "Game.locres");

    /// <summary>Read the file of a game folder.</summary>
    public static LocresReport Read(string gameFolder, string culture = "en") => ReadFile(PathOf(gameFolder, culture));

    /// <summary>Read one locres file by its path.</summary>
    public static LocresReport ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var watch = System.Diagnostics.Stopwatch.StartNew();

        if (!System.IO.File.Exists(path))
        {
            throw new LocresException($"there is no file at '{path}', so the file was not read.");
        }

        byte[] file = System.IO.File.ReadAllBytes(path);
        Parsed parsed = Parse(file, path);
        watch.Stop();

        return new LocresReport(
            path,
            file.LongLength,
            parsed.Version,
            parsed.TextTableOffset,
            parsed.EntryCount,
            parsed.Namespaces.Count,
            parsed.Namespaces.Select(item => item.Name).ToArray(),
            parsed.Texts,
            parsed.Entries,
            Sha(file),
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Write one key's text in a copy of the file, then read the copy back: the key
    /// shows the text asked for, every other key is unchanged, and the namespace
    /// names, key names and hashes are the same. With <paramref name="dryRun"/> the
    /// copy is deleted after the check.
    /// </summary>
    public static LocresWriteResult Set(string gameFolder, string @namespace, string key, string value, string output, bool dryRun = false, string culture = "en")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        GameTables.RefuseGameWrite(gameFolder, output);

        string path = PathOf(gameFolder, culture);
        byte[] file = System.IO.File.ReadAllBytes(path);
        Parsed parsed = Parse(file, path);
        LocresEntry entry = parsed.Entries.FirstOrDefault(item =>
            string.Equals(item.Namespace, @namespace, StringComparison.Ordinal) && string.Equals(item.Key, key, StringComparison.Ordinal))
            ?? throw new LocresException($"{System.IO.Path.GetFileName(path)} has no key named '{key}' in the namespace '{@namespace}', so nothing was written.");

        string before = entry.Value;
        bool shared = parsed.Texts[entry.TextIndex].References > 1;
        var texts = parsed.Texts.Select(text => text with { }).ToList();
        var entries = parsed.Entries.ToList();
        int at = entries.IndexOf(entry);

        if (shared)
        {
            // Another key shows this text, so it keeps its own entry and this key gets a new one.
            int index = texts.Count;
            texts.Add(new LocresText(index, value, 1));
            texts[entry.TextIndex] = texts[entry.TextIndex] with { References = texts[entry.TextIndex].References - 1 };
            entries[at] = entry with { TextIndex = index, Value = value };
        }
        else
        {
            texts[entry.TextIndex] = texts[entry.TextIndex] with { Value = value };
            entries[at] = entry with { Value = value };
        }

        byte[] rebuilt = Build(parsed, texts, entries);
        string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output)) ?? throw new LocresException($"'{output}' is not a file path");
        Directory.CreateDirectory(folder);

        try
        {
            System.IO.File.WriteAllBytes(output, rebuilt);
        }
        catch (IOException error)
        {
            throw new LocresException($"{System.IO.Path.GetFileName(path)} could not be written: {error.Message}");
        }

        try
        {
            byte[] written = System.IO.File.ReadAllBytes(output);
            Parsed check = Parse(written, output);

            if (check.Texts.Count != texts.Count || check.Entries.Count != entries.Count)
            {
                throw new LocresException($"{System.IO.Path.GetFileName(path)} read back with {check.Entries.Count} key(s) instead of {entries.Count}, so nothing was written");
            }

            LocresEntry? readBack = check.Entries.FirstOrDefault(item =>
                string.Equals(item.Namespace, @namespace, StringComparison.Ordinal) && string.Equals(item.Key, key, StringComparison.Ordinal));

            if (readBack is null || !string.Equals(readBack.Value, value, StringComparison.Ordinal))
            {
                throw new LocresException($"{System.IO.Path.GetFileName(path)} key '{key}' reads back '{readBack?.Value}' instead of '{value}', so nothing was written");
            }

            if (!check.Entries.Where((item, index) => index != at).SequenceEqual(entries.Where((item, index) => index != at), EntryComparer.Instance))
            {
                throw new LocresException($"{System.IO.Path.GetFileName(path)} read back a different text under another key, so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {@namespace}.{key} would read '{Short(value)}' instead of '{Short(before)}'; nothing was written"
                : $"{@namespace}.{key} now reads '{Short(value)}' instead of '{Short(before)}'";

            return new LocresWriteResult(
                path,
                @namespace,
                key,
                value,
                output,
                dryRun,
                true,
                shared,
                file.LongLength,
                written.LongLength,
                Sha(written),
                summary);
        }
        finally
        {
            if (dryRun && System.IO.File.Exists(output)) System.IO.File.Delete(output);
        }
    }

    /// <summary>The one-line form of a text, for a note beside the file.</summary>
    public static string Short(string value) =>
        value.Length <= 40 ? value.Replace("\r", " ").Replace("\n", " ") : value[..40].Replace("\r", " ").Replace("\n", " ") + "…";

    private static string Sha(byte[] file) => Convert.ToHexString(SHA256.HashData(file));

    private sealed class EntryComparer : IEqualityComparer<LocresEntry>
    {
        public static readonly EntryComparer Instance = new();

        public bool Equals(LocresEntry? left, LocresEntry? right) =>
            left is not null && right is not null &&
            string.Equals(left.Namespace, right.Namespace, StringComparison.Ordinal) &&
            string.Equals(left.Key, right.Key, StringComparison.Ordinal) &&
            left.KeyHash == right.KeyHash &&
            left.SourceHash == right.SourceHash &&
            left.TextIndex == right.TextIndex &&
            string.Equals(left.Value, right.Value, StringComparison.Ordinal);

        public int GetHashCode(LocresEntry entry) => HashCode.Combine(entry.Namespace, entry.Key, entry.TextIndex, entry.Value);
    }

    private sealed record Namespace(string Name, uint Hash, int KeyCount);

    private sealed record Parsed(
        int Version,
        long TextTableOffset,
        int EntryCount,
        List<Namespace> Namespaces,
        List<LocresText> Texts,
        List<LocresEntry> Entries,
        int KeysEnd,
        int TextsEnd);

    private static Parsed Parse(byte[] file, string path)
    {
        string name = System.IO.Path.GetFileName(path);

        if (file.Length < 32)
        {
            throw new LocresException($"{name} holds {file.Length} bytes, which is smaller than a locres header, so nothing was read.");
        }

        if (!file.Take(16).SequenceEqual(Magic))
        {
            throw new LocresException($"{name} does not start with the locres magic ({Convert.ToHexString(file.Take(16).ToArray())}); it is a legacy file or another format. Nothing was read.");
        }

        int version = file[16];

        if (!Versions.Contains(version))
        {
            throw new LocresException($"{name} states version {version}, which this build does not read. It reads version 3, whose names hash with CityHash64. Nothing was read.");
        }

        long tableOffset = BitConverter.ToInt64(file, 17);

        if (tableOffset < 25 || tableOffset > file.Length - 4)
        {
            throw new LocresException($"{name} states its text table at byte {tableOffset} of {file.Length}, which is outside the file; its size does not match. Nothing was read.");
        }

        int at = 25;
        (int entryCount, at) = Count(file, at, name, "the entry count");
        (int namespaceCount, at) = Count(file, at, name, "the namespace count");

        var namespaces = new List<Namespace>(namespaceCount);
        var entries = new List<LocresEntry>(entryCount);

        for (int index = 0; index < namespaceCount; index++)
        {
            (uint hash, at) = Word(file, at, name, $"the hash of namespace {index + 1}");
            (string space, at) = Text(file, at, name, $"the name of namespace {index + 1}");
            (int keys, at) = Count(file, at, name, $"the key count of namespace '{space}'");

            if (CityHash32.Fold(space) != hash)
            {
                throw new LocresException(
                    $"{name} keeps the hash {hash:x8} beside the namespace '{space}', but its name hashes to {CityHash32.Fold(space):x8}; the name does not match its hash. Nothing was read.");
            }

            namespaces.Add(new Namespace(space, hash, keys));

            for (int key = 0; key < keys; key++)
            {
                (uint keyHash, at) = Word(file, at, name, $"the hash of key {key + 1} of '{space}'");
                (string text, at) = Text(file, at, name, $"key {key + 1} of '{space}'");
                (uint sourceHash, at) = Word(file, at, name, $"the source hash of '{space}.{text}'");
                (int textIndex, at) = Count(file, at, name, $"the text index of '{space}.{text}'");

                if (CityHash32.Fold(text) != keyHash)
                {
                    throw new LocresException(
                        $"{name} keeps the hash {keyHash:x8} beside the key '{text}', but its name hashes to {CityHash32.Fold(text):x8}; the name does not match its hash. Nothing was read.");
                }

                entries.Add(new LocresEntry(space, text, keyHash, sourceHash, textIndex, string.Empty));
            }
        }

        if (at != tableOffset)
        {
            throw new LocresException($"{name} ends its keys at byte {at}, but names its text table at byte {tableOffset}; its size does not match. Nothing was read.");
        }

        if (entryCount != entries.Count)
        {
            throw new LocresException($"{name} states {entryCount} entries, but holds {entries.Count}; its size does not match. Nothing was read.");
        }

        int table = (int)tableOffset;
        (int textCount, table) = Count(file, table, name, "the text count");
        var texts = new List<LocresText>(textCount);

        for (int index = 0; index < textCount; index++)
        {
            (string value, table) = Text(file, table, name, $"text {index + 1}");
            (int references, table) = Count(file, table, name, $"the reference count of text {index + 1}");
            texts.Add(new LocresText(index, value, references));
        }

        if (table != file.Length)
        {
            throw new LocresException($"{name} ends at byte {table} but holds {file.Length} bytes; its size does not match. Nothing was read.");
        }

        for (int index = 0; index < entries.Count; index++)
        {
            LocresEntry entry = entries[index];

            if (entry.TextIndex < 0 || entry.TextIndex >= texts.Count)
            {
                throw new LocresException(
                    $"{name} points the key '{entry.Namespace}.{entry.Key}' at text {entry.TextIndex}, but the table holds {texts.Count}; its size does not match. Nothing was read.");
            }

            entries[index] = entry with { Value = texts[entry.TextIndex].Value };
        }

        return new Parsed(version, tableOffset, entryCount, namespaces, texts, entries, at, table);
    }

    /// <summary>
    /// The header, the same namespaces and keys with the text index each entry now
    /// holds, then the text table. The names and the counts do not change, so the key
    /// section keeps its size and the table stays at the same offset.
    /// </summary>
    private static byte[] Build(Parsed parsed, List<LocresText> texts, List<LocresEntry> entries)
    {
        using var keys = new MemoryStream(parsed.KeysEnd);
        using var keyWriter = new BinaryWriter(keys);

        keyWriter.Write(parsed.EntryCount);
        keyWriter.Write(parsed.Namespaces.Count);

        foreach (Namespace space in parsed.Namespaces)
        {
            keyWriter.Write(space.Hash);
            WriteText(keyWriter, space.Name);
            List<LocresEntry> own = entries.Where(entry => string.Equals(entry.Namespace, space.Name, StringComparison.Ordinal)).ToList();
            keyWriter.Write(own.Count);

            foreach (LocresEntry entry in own)
            {
                keyWriter.Write(entry.KeyHash);
                WriteText(keyWriter, entry.Key);
                keyWriter.Write(entry.SourceHash);
                keyWriter.Write(entry.TextIndex);
            }
        }

        keyWriter.Flush();

        if (keys.Length + 25 != parsed.KeysEnd)
        {
            throw new LocresException($"the keys of this file changed size while the text was written, so nothing was written");
        }

        using var stream = new MemoryStream(parsed.TextsEnd + 256);
        using var writer = new BinaryWriter(stream);

        writer.Write(Magic);
        writer.Write((byte)parsed.Version);
        writer.Write(parsed.TextTableOffset);
        writer.Write(keys.ToArray());
        writer.Write(texts.Count);

        foreach (LocresText text in texts)
        {
            WriteText(writer, text.Value);
            writer.Write(text.References);
        }

        writer.Flush();

        return stream.ToArray();
    }

    private static (int Value, int Next) Count(byte[] file, int at, string name, string what)
    {
        if (at + 4 > file.Length)
        {
            throw new LocresException($"{name} ends before {what}, so its size does not match. Nothing was read.");
        }

        int value = BitConverter.ToInt32(file, at);

        if (value < 0)
        {
            throw new LocresException($"{name} states {what} as {value}, which is not a size; its size does not match. Nothing was read.");
        }

        return (value, at + 4);
    }

    private static (uint Value, int Next) Word(byte[] file, int at, string name, string what)
    {
        if (at + 4 > file.Length)
        {
            throw new LocresException($"{name} ends before {what}, so its size does not match. Nothing was read.");
        }

        return (BitConverter.ToUInt32(file, at), at + 4);
    }

    private static (string Value, int Next) Text(byte[] file, int at, string name, string what)
    {
        if (at + 4 > file.Length)
        {
            throw new LocresException($"{name} ends before {what}, so its size does not match. Nothing was read.");
        }

        int length = BitConverter.ToInt32(file, at);
        at += 4;

        if (length == 0) return (string.Empty, at);

        int bytes = length > 0 ? length : -length * 2;

        if (bytes < 1 || at + bytes > file.Length)
        {
            throw new LocresException($"{name} holds a length of {length} at byte {at - 4} for {what}, which runs past the file; its size does not match. Nothing was read.");
        }

        string text = length > 0
            ? Encoding.ASCII.GetString(file, at, bytes - 1)
            : Encoding.Unicode.GetString(file, at, bytes - 2);

        return (text, at + bytes);
    }

    private static void WriteText(BinaryWriter writer, string text)
    {
        if (text.All(character => character < 128))
        {
            writer.Write(Encoding.ASCII.GetByteCount(text) + 1);
            writer.Write(Encoding.ASCII.GetBytes(text));
            writer.Write((byte)0);
            return;
        }

        writer.Write(-(text.Length + 1));
        writer.Write(Encoding.Unicode.GetBytes(text));
        writer.Write((short)0);
    }
}
