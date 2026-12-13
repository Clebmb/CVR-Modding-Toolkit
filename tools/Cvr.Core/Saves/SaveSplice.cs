namespace Cvr.Core.Saves;

using System.Security.Cryptography;
using System.Text;
using Cvr.Core.Mods;
using Cvr.Core.Tables;

/// <summary>
/// Writes a value whose length changes. The property keeps its name, type and flags, its
/// size field is written again, and every byte after the value moves by the difference.
/// The whole file is read back afterwards, and every other property is compared.
/// </summary>
public static class SaveSplice
{
    /// <summary>The lists this build can change.</summary>
    public static readonly string[] Lists = { "ConsumableList", "ProgressionList" };

    /// <summary>Set a flag, or clear it. A flag that is already on, or not there to clear, is refused.</summary>
    public static SaveEditReport SetFlag(string source, string output, string flag, bool on)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(flag);
        (byte[] bytes, SaveFile save, string from) = Open(source);
        SaveProperty property = Property(save, from, "EventFlags");
        byte[] value = property.ValueBytes;
        List<string> names = Set(value, out byte[] head);
        int at = names.FindIndex(item => string.Equals(item, flag, StringComparison.Ordinal));

        if (on && at >= 0)
        {
            throw new SaveEditException($"the flag '{flag}' is already set in '{Path.GetFileName(from)}', so it was not set again.");
        }

        if (!on && at < 0)
        {
            throw new SaveEditException($"the flag '{flag}' is not set in '{Path.GetFileName(from)}', so there is nothing to clear; it holds {names.Count}: {string.Join(", ", names)}.");
        }

        if (on) names.Add(flag); else names.RemoveAt(at);

        byte[] rebuilt = BuildSet(head, names);

        return Write(bytes, save, from, output, property, rebuilt,
            on ? $"{flag} added to EventFlags" : $"{flag} removed from EventFlags",
            $"EventFlags {names.Count - (on ? 1 : -1)} item(s) to {names.Count}");
    }

    /// <summary>Add a name to a list, or remove it. The name must be a row of DT_ItemParameter.</summary>
    public static SaveEditReport SetListItem(string source, string output, string list, string name, bool present, string? gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!Lists.Contains(list, StringComparer.Ordinal))
        {
            throw new SaveEditException($"'{list}' is not a list this build writes; it writes {string.Join(" and ", Lists)}.");
        }

        (byte[] bytes, SaveFile save, string from) = Open(source);
        SaveProperty property = Property(save, from, list);
        (List<byte[]> entries, byte[] head) = Array(property.ValueBytes);
        List<string> names = entries.Select(EntryName).ToList();
        int at = names.FindIndex(item => string.Equals(item, name, StringComparison.Ordinal));

        if (present && at >= 0)
        {
            throw new SaveEditException($"'{name}' is already in {list}, so it was not added again.");
        }

        if (!present && at < 0)
        {
            throw new SaveEditException($"'{name}' is not in {list}, so there is nothing to remove.");
        }

        if (present && gameFolder is { Length: > 0 })
        {
            GameTableReport table = GameTables.Read(gameFolder, "Item/DT_ItemParameter");

            if (!table.Rows.Any(row => string.Equals(row.Name, name, StringComparison.Ordinal)))
            {
                throw new SaveEditException($"'{name}' is not a row of DT_ItemParameter, which holds {table.Rows.Count} row(s), so it was not added.");
            }
        }

        if (present)
        {
            if (entries.Count == 0)
            {
                throw new SaveEditException($"{list} is empty in this save, so this build has no entry to model a new one on.");
            }

            entries.Add(EntryWith(entries[^1], name));
        }
        else
        {
            entries.RemoveAt(at);
        }

        byte[] rebuilt = BuildArray(head, entries);

        return Write(bytes, save, from, output, property, rebuilt,
            present ? $"{name} added to {list}" : $"{name} removed from {list}",
            $"{list} {names.Count} item(s) to {entries.Count}");
    }

    /// <summary>The same value written again, which must give the same file: the header size test.</summary>
    public static SaveEditReport SameValue(string source, string output, string propertyName)
    {
        (byte[] bytes, SaveFile save, string from) = Open(source);
        SaveProperty property = Property(save, from, propertyName);

        return Write(bytes, save, from, output, property, property.ValueBytes, $"{propertyName} written back as it was",
            $"{propertyName} {property.Size} bytes written again");
    }

    // ---- the write itself -------------------------------------------------

    private static SaveEditReport Write(byte[] bytes, SaveFile save, string from, string output, SaveProperty property, byte[] value, string what, string change)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string to = SaveEdit.TargetOf(from, output);
        int position = save.Properties.ToList().FindIndex(item => ReferenceEquals(item, property) || item.Name == property.Name);

        if (position < 0 || position + 1 >= save.Properties.Count)
        {
            throw new SaveEditException($"'{Path.GetFileName(from)}' holds no property after {property.Name}, so this build cannot place its value.");
        }

        int valueStart = (int)save.Properties[position + 1].Offset - property.ValueBytes.Length;
        bool hasIndex = (property.Flags & 0x01) != 0;
        bool hasGuid = (property.Flags & 0x02) != 0;
        int sizeAt = valueStart - 1 - (hasIndex ? 4 : 0) - (hasGuid ? 16 : 0) - 4;

        if (valueStart < 0 || sizeAt < 0 || !bytes.AsSpan(valueStart, property.ValueBytes.Length).SequenceEqual(property.ValueBytes))
        {
            throw new SaveEditException($"the value of {property.Name} could not be placed at offset {valueStart}, so nothing was written.");
        }

        if (BitConverter.ToInt32(bytes, sizeAt) != property.Size)
        {
            throw new SaveEditException($"{property.Name} says {property.Size} bytes at offset {sizeAt}, and that is not its size, so nothing was written.");
        }

        byte[] edited = new byte[bytes.Length - property.ValueBytes.Length + value.Length];
        bytes.AsSpan(0, valueStart).CopyTo(edited);
        value.CopyTo(edited, valueStart);
        bytes.AsSpan(valueStart + property.ValueBytes.Length).CopyTo(edited.AsSpan(valueStart + value.Length));
        BitConverter.GetBytes(value.Length).CopyTo(edited, sizeAt);

        string toPath = output;
        Directory.CreateDirectory(Path.GetDirectoryName(toPath)!);
        File.WriteAllBytes(toPath, edited);

        SaveFile check = Gvas.Read(toPath);
        SaveProperty changed = check.Properties.SingleOrDefault(item => item.Name == property.Name)
            ?? throw new SaveEditException($"'{Path.GetFileName(toPath)}' was written, and it holds no {property.Name} any more.");
        var others = check.Properties.Where(item => item.Name != property.Name)
            .Where(item => !save.Properties.First(original => original.Name == item.Name).ValueBytes.SequenceEqual(item.ValueBytes))
            .Select(item => item.Name).ToList();

        if (others.Count > 0)
        {
            throw new SaveEditException($"'{Path.GetFileName(toPath)}' was written, and {string.Join(", ", others)} changed too, so the write was not kept.");
        }

        watch.Stop();

        return new SaveEditReport(
            from, toPath, bytes.Length, edited.Length, ModPack.Hash(bytes), ModPack.Hash(edited),
            new[] { new SaveChange(property.Name, property.Value, changed.Value) },
            $"{what}; {bytes.Length} to {edited.Length} bytes, {changed.Size} value bytes, and the other {check.Properties.Count - 1} properties read the same",
            (int)watch.ElapsedMilliseconds);
    }

    // ---- the two value shapes ---------------------------------------------

    private static List<string> Set(byte[] value, out byte[] head)
    {
        head = value[..4];
        int count = BitConverter.ToInt32(value, 4);
        var names = new List<string>();
        int at = 8;

        for (int i = 0; i < count; i++) names.Add(Text(value, ref at));

        return names;
    }

    private static byte[] BuildSet(byte[] head, List<string> names)
    {
        var output = new List<byte>(head);
        output.AddRange(BitConverter.GetBytes(names.Count));

        foreach (string name in names)
        {
            byte[] text = Encoding.UTF8.GetBytes(name);
            output.AddRange(BitConverter.GetBytes(text.Length + 1));
            output.AddRange(text);
            output.Add(0);
        }

        return output.ToArray();
    }

    private static (List<byte[]>, byte[]) Array(byte[] value)
    {
        byte[] head = value[..4];
        int count = BitConverter.ToInt32(value, 0);
        var entries = new List<byte[]>();
        int at = 4;

        for (int i = 0; i < count; i++) entries.Add(Entry(value, ref at));

        return (entries, head);
    }

    private static byte[] BuildArray(byte[] head, List<byte[]> entries)
    {
        var output = new List<byte>(head);
        output.AddRange(BitConverter.GetBytes(entries.Count));

        foreach (byte[] entry in entries) output.AddRange(entry);

        return output.ToArray();
    }

    /// <summary>One struct property, from its tag name to the end of its value.</summary>
    private static byte[] Entry(byte[] value, ref int at)
    {
        int start = at;
        int nameLength = BitConverter.ToInt32(value, at);
        at += 4 + nameLength;
        int typeLength = BitConverter.ToInt32(value, at);
        at += 4 + typeLength;
        int size = BitConverter.ToInt32(value, at);
        at += 4;
        byte flags = value[at];
        at += 1;

        if ((flags & 0x01) != 0) at += 4;
        if ((flags & 0x02) != 0) at += 16;

        at += size;

        if (at > value.Length)
        {
            throw new SaveEditException("a list entry runs past the end of its property, so this build cannot read the list.");
        }

        return value[start..at];
    }

    /// <summary>The name a struct property holds: the last text in the entry.</summary>
    private static string EntryName(byte[] entry)
    {
        int at = 0;
        int nameLength = BitConverter.ToInt32(entry, at);
        int start = at + 4 + nameLength;
        int typeLength = BitConverter.ToInt32(entry, start);
        int sizeAt = start + 4 + typeLength;
        int size = BitConverter.ToInt32(entry, sizeAt);
        byte flags = entry[sizeAt + 4];
        int valueStart = sizeAt + 5 + ((flags & 0x01) != 0 ? 4 : 0) + ((flags & 0x02) != 0 ? 16 : 0);
        int text = valueStart;

        return Text(entry, ref text);
    }

    /// <summary>The same entry, with the name it holds replaced.</summary>
    private static byte[] EntryWith(byte[] entry, string name)
    {
        int start = 0;
        int nameLength = BitConverter.ToInt32(entry, start);
        int typeAt = start + 4 + nameLength;
        int typeLength = BitConverter.ToInt32(entry, typeAt);
        int sizeAt = typeAt + 4 + typeLength;
        int header = sizeAt + 4;
        byte flags = entry[header];
        int valueStart = header + 1 + ((flags & 0x01) != 0 ? 4 : 0) + ((flags & 0x02) != 0 ? 16 : 0);
        byte[] text = Encoding.UTF8.GetBytes(name);

        var output = new List<byte>();
        output.AddRange(entry[..sizeAt]);
        output.AddRange(BitConverter.GetBytes(text.Length + 1));
        output.AddRange(entry[(sizeAt + 4)..valueStart]);
        output.AddRange(BitConverter.GetBytes(text.Length + 1));
        output.AddRange(text);
        output.Add(0);

        return output.ToArray();
    }

    /// <summary>One length-prefixed text, and the position after it.</summary>
    private static string Text(byte[] value, ref int at)
    {
        int length = BitConverter.ToInt32(value, at);
        string text = Encoding.UTF8.GetString(value, at + 4, Math.Max(0, length - 1));
        at += 4 + length;

        return text;
    }

    private static (byte[], SaveFile, string) Open(string source)
    {
        string from = Path.GetFullPath(source);

        if (!File.Exists(from))
        {
            throw new SaveEditException($"there is no save at '{from}', so nothing was written.");
        }

        return (File.ReadAllBytes(from), Gvas.Read(from), from);
    }

    private static SaveProperty Property(SaveFile save, string from, string name) =>
        save.Properties.FirstOrDefault(item => item.Name == name)
        ?? throw new SaveEditException($"'{Path.GetFileName(from)}' holds no {name} property, so there is nothing to change.");

}
