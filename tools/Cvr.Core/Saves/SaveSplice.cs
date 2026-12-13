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
        byte[] value = property.ValueBytes;
        List<Cvr.Core.Saves.SaveEntryWalk.Walk> walks = SaveEntryWalk.Entries(value, list);
        List<byte[]> entries = walks.Select(walk => value[walk.Start..walk.End]).ToList();
        List<string> names = walks.Select(walk => walk.Name).ToList();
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
            IReadOnlyList<string> rows = Cvr.Core.Items.ItemGraph.RowNames(gameFolder);

            if (!rows.Any(row => string.Equals(row, name, StringComparison.Ordinal)))
            {
                throw new SaveEditException($"'{name}' is not a row of DT_ItemParameter, which holds {rows.Count} row(s), so it was not added.");
            }
        }

        if (present)
        {
            if (entries.Count == 0)
            {
                throw new SaveEditException($"{list} is empty in this save, so this build has no entry to model a new one on.");
            }

            entries.Add(SaveEntryWalk.With(walks[^1], entries[^1], name));
        }
        else
        {
            entries.RemoveAt(at);
        }

        byte[] rebuilt = BuildArray(Array.Empty<byte>(), entries);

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

    private static byte[] BuildArray(byte[] head, List<byte[]> entries)
    {
        var output = new List<byte>(head);
        output.AddRange(BitConverter.GetBytes(entries.Count));

        foreach (byte[] entry in entries) output.AddRange(entry);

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

        try
        {
            return (File.ReadAllBytes(from), Gvas.Read(from), from);
        }
        catch (Exception problem)
        {
            throw new SaveEditException($"{Path.GetFileName(from)} could not be read to its end ({problem.Message}), so nothing was written.");
        }
    }

    private static SaveProperty Property(SaveFile save, string from, string name) =>
        save.Properties.FirstOrDefault(item => item.Name == name)
        ?? throw new SaveEditException($"'{Path.GetFileName(from)}' holds no {name} property, so there is nothing to change.");

}
