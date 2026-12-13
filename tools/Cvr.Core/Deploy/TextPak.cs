using Cvr.Core.Locres;

namespace Cvr.Core.Deploy;

/// <summary>What one text override did, from the string to the pak the game will mount.</summary>
public sealed record TextPakReport(
    string Project,
    string Namespace,
    string Key,
    string OldValue,
    string NewValue,
    string LocresOut,
    long LocresBytesBefore,
    long LocresBytesAfter,
    string PakPath,
    long PakBytes,
    string PakSha256,
    string MountPoint,
    int PakEntries,
    string EntryPath,
    long EntryBytes,
    string EntrySha256,
    bool EntryMatches,
    bool KeyReadsBack,
    string Summary)
{
    /// <summary>True when every check passed: the entry is the file, and the key reads back.</summary>
    public bool Proven => EntryMatches && KeyReadsBack;
}

/// <summary>
/// One text, changed, in a pak that mounts after the game's own. The text lives in
/// <c>Content/Localization/Game/en/Game.locres</c>, which the game stores as a plain
/// file and reads without a cook, so a pak that holds this one file can change a word
/// the game shows. Nothing else in the game is touched.
/// </summary>
public static class TextPak
{
    /// <summary>The name the pak gives the file, from the pak's mount point at the game root.</summary>
    public const string EntryPath = "CVR/Content/Localization/Game/en/Game.locres";

    /// <summary>The texts of one project's locres, or the ones whose key or text holds a word.</summary>
    public static IReadOnlyList<LocresEntry> Find(string projectFolder, string? word = null, string culture = "en")
    {
        LocresReport report = LocresFile.Read(projectFolder, culture);

        if (string.IsNullOrWhiteSpace(word))
        {
            return report.Entries;
        }

        return report.Entries
            .Where(entry => entry.Key.Contains(word, StringComparison.OrdinalIgnoreCase)
                || entry.Namespace.Contains(word, StringComparison.OrdinalIgnoreCase)
                || entry.Value.Contains(word, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    /// <summary>
    /// Write one key's text in a copy of the locres, put that file in a pak, read the pak
    /// back and compare the entry with the file byte for byte, then read the key again.
    /// </summary>
    public static TextPakReport Override(string projectFolder, string key, string value, string pakPath, string culture = "en")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(pakPath);

        LocresReport before = LocresFile.Read(projectFolder, culture);
        LocresEntry entry = Pick(before, key);

        string pak = System.IO.Path.GetFullPath(pakPath);
        string? folder = System.IO.Path.GetDirectoryName(pak);

        if (folder is null)
        {
            throw new LocresException($"'{pakPath}' is not a file path.");
        }

        Directory.CreateDirectory(folder);
        string locresOut = System.IO.Path.Combine(folder, "Game.locres");

        LocresWriteResult changed = LocresFile.Set(projectFolder, entry.Namespace, entry.Key, value, locresOut, dryRun: false, culture);
        byte[] bytes = File.ReadAllBytes(locresOut);

        PakReport pakReport = PakFile.Build(pak, new[] { new PakSource(EntryPath, bytes) });
        PakReport read = PakFile.Read(pak);
        byte[] entryBytes = PakFile.ReadEntry(pak, EntryPath, read);

        bool matches = entryBytes.AsSpan().SequenceEqual(bytes);
        bool readsBack = LocresFile.ReadFile(locresOut).Entries
            .Any(candidate => candidate.Namespace == entry.Namespace && candidate.Key == entry.Key && candidate.Value == value);

        return new TextPakReport(
            System.IO.Path.GetFullPath(projectFolder),
            entry.Namespace,
            entry.Key,
            entry.Value,
            value,
            locresOut,
            changed.BytesBefore,
            changed.BytesAfter,
            pak,
            new FileInfo(pak).Length,
            pakReport.Sha256,
            pakReport.MountPoint,
            read.Entries.Count,
            EntryPath,
            entryBytes.LongLength,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(entryBytes)).ToLowerInvariant(),
            matches,
            readsBack,
            matches && readsBack
                ? $"{entry.Namespace}.{entry.Key}: '{entry.Value}' becomes '{value}', in {EntryPath} inside {System.IO.Path.GetFileName(pak)}, {read.Entries.Count} entry, and the pak reads back as that file."
                : $"{entry.Namespace}.{entry.Key}: not proved — the entry matches the file {matches}, the key reads back {readsBack}.");
    }

    /// <summary>One entry by <c>namespace.key</c> or by a key that is held once.</summary>
    public static LocresEntry Pick(LocresReport report, string key)
    {
        LocresEntry[] exact = report.Entries
            .Where(entry => string.Equals($"{entry.Namespace}.{entry.Key}", key, StringComparison.Ordinal))
            .ToArray();

        if (exact.Length == 1)
        {
            return exact[0];
        }

        LocresEntry[] byKey = report.Entries
            .Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal))
            .ToArray();

        if (byKey.Length == 1)
        {
            return byKey[0];
        }

        if (byKey.Length > 1)
        {
            throw new LocresException(
                $"the locres holds {byKey.Length} keys named '{key}', in {string.Join(", ", byKey.Select(entry => entry.Namespace).Distinct())}, so nothing was written. Give it as namespace.key.");
        }

        throw new LocresException(
            $"the locres of '{report.Path}' holds no key named '{key}', so nothing was written.");
    }
}
