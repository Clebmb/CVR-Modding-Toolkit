namespace Cvr.Core.Saves;

using System.Security.Cryptography;
using Cvr.Core.Mods;

/// <summary>A save that cannot be edited, with the sentence that says why.</summary>
public sealed class SaveEditException : Exception
{
    public SaveEditException(string message) : base(message) { }
}

/// <summary>One value the edit changed, as it was and as it is.</summary>
public sealed record SaveChange(string Property, string Before, string After);

/// <summary>What an edit wrote, and the proof that it wrote only that.</summary>
public sealed record SaveEditReport(
    string Source,
    string Output,
    long BytesBefore,
    long BytesAfter,
    string Sha256Before,
    string Sha256After,
    IReadOnlyList<SaveChange> Changes,
    string Sum,
    int Milliseconds);

/// <summary>
/// Edits a copy of a save. Nothing here writes the save the game reads: a source and an
/// output path are both required, and they must differ. Only a property this build reads
/// and writes whole is changed: the bytes of that property's value are replaced, and the
/// size of the file stays the same for a value of the same width. Every other property is
/// read back and compared before the edit reports itself.
/// </summary>
public static class SaveEdit
{
    /// <summary>The range this build accepts for <c>DeathCount</c>.</summary>
    public const int DeathsMin = 0;
    public const int DeathsMax = 999_999;

    /// <summary>A copy of a save, which must read back as the same bytes.</summary>
    public static SaveEditReport Copy(string source, string output)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string from = Path.GetFullPath(source);
        string to = TargetOf(from, output);

        if (!File.Exists(from))
        {
            throw new SaveEditException($"there is no save at '{from}', so nothing was written.");
        }

        byte[] bytes = File.ReadAllBytes(from);
        string before = ModPack.Hash(bytes);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.WriteAllBytes(to, bytes);

        byte[] written = File.ReadAllBytes(to);

        if (written.Length != bytes.Length || ModPack.Hash(written) != before)
        {
            throw new SaveEditException($"'{Path.GetFileName(to)}' was written, and it does not hold the same bytes as '{Path.GetFileName(from)}'.");
        }

        Gvas.Read(to);
        watch.Stop();

        return new SaveEditReport(from, to, bytes.Length, written.Length, before, before, Array.Empty<SaveChange>(),
            $"a copy of {bytes.Length} bytes, and the copy reads back as the same bytes", (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Set <c>DeathCount</c>, in place, so the size of the save does not change.</summary>
    public static SaveEditReport SetDeaths(string source, string output, int deaths)
    {
        if (deaths < DeathsMin || deaths > DeathsMax)
        {
            throw new SaveEditException($"a death count of {deaths} is out of range: this build writes {DeathsMin} to {DeathsMax}.");
        }

        return Replace(source, output, "DeathCount", BitConverter.GetBytes(deaths), deaths.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Replace the value bytes of one property, and read everything back. The property's
    /// size field must stay the same, so only a value of the same width is written here.
    /// </summary>
    private static SaveEditReport Replace(string source, string output, string name, byte[] value, string after)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string from = Path.GetFullPath(source);
        string to = TargetOf(from, output);

        if (!File.Exists(from))
        {
            throw new SaveEditException($"there is no save at '{from}', so nothing was written.");
        }

        byte[] bytes = File.ReadAllBytes(from);
        SaveFile save = Gvas.Read(from);
        SaveProperty property = save.Properties.FirstOrDefault(item => item.Name == name)
            ?? throw new SaveEditException($"'{Path.GetFileName(from)}' holds no {name} property, so there is nothing to change.");

        if (property.ValueBytes.Length != value.Length)
        {
            throw new SaveEditException($"{name} holds {property.ValueBytes.Length} bytes and this build writes {value.Length}, so a write in place would move the bytes after it.");
        }

        // The value ends where the next property begins, so its start is exact even
        // though its own length is the only thing the header says.
        int position = save.Properties.ToList().FindIndex(item => item.Name == name);

        if (position < 0 || position + 1 >= save.Properties.Count)
        {
            throw new SaveEditException($"'{Path.GetFileName(from)}' holds no property after {name}, so this build cannot place its value.");
        }

        int at = (int)save.Properties[position + 1].Offset - property.ValueBytes.Length;

        if (at < 0 || !bytes.AsSpan(at, property.ValueBytes.Length).SequenceEqual(property.ValueBytes))
        {
            throw new SaveEditException($"the value of {name} could not be placed at offset {at}, so nothing was written.");
        }

        byte[] edited = (byte[])bytes.Clone();
        value.CopyTo(edited, at);

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.WriteAllBytes(to, edited);

        // The read back: the new value, and every other property as it was.
        SaveFile check = Gvas.Read(to);
        SaveProperty changed = check.Properties.FirstOrDefault(item => item.Name == name)
            ?? throw new SaveEditException($"'{Path.GetFileName(to)}' was written, and it holds no {name} property any more.");
        var others = new List<string>();

        foreach (SaveProperty property2 in check.Properties.Where(item => item.Name != name))
        {
            SaveProperty original = save.Properties.First(item => item.Name == property2.Name);

            if (!original.ValueBytes.SequenceEqual(property2.ValueBytes)) others.Add(property2.Name);
        }

        if (others.Count > 0)
        {
            throw new SaveEditException($"'{Path.GetFileName(to)}' was written, and {string.Join(", ", others)} changed too, so the edit was not kept.");
        }

        watch.Stop();
        byte[] final = File.ReadAllBytes(to);
        string before2 = ModPack.Hash(bytes);
        string after2 = ModPack.Hash(final);

        return new SaveEditReport(
            from,
            to,
            bytes.Length,
            final.Length,
            before2,
            after2,
            new[] { new SaveChange(name, property.Value, after) },
            $"{name} {property.Value} to {after} in {Path.GetFileName(to)}; {final.Length} bytes before and after, and the other {check.Properties.Count - 1} properties read the same",
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The first place a run of bytes sits at or after an offset, or -1.</summary>
    private static int Index(byte[] file, byte[] value, int from)
    {
        if (value.Length == 0) return -1;

        for (int at = Math.Max(0, from); at <= file.Length - value.Length; at++)
        {
            if (file.AsSpan(at, value.Length).SequenceEqual(value)) return at;
        }

        return -1;
    }

    /// <summary>The output path, which must differ from the source.</summary>
    public static string TargetOf(string source, string output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string to = Path.GetFullPath(output);

        if (string.Equals(to, source, StringComparison.OrdinalIgnoreCase))
        {
            throw new SaveEditException("the output is the same file as the source, and this build writes a copy: give another path.");
        }

        return to;
    }
}
