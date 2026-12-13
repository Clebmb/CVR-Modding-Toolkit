namespace Cvr.Core.Deploy;

using System.Text.Json;
using System.Text.Json.Serialization;
using Cvr.Core.Mods;

/// <summary>One file the install touched.</summary>
public sealed record InstallEntry(string Path, string Action, string Before, string After, long Bytes);

/// <summary>The journal of one install, which the undo reads.</summary>
public sealed record InstallJournal(string Project, string Pack, string InstalledAt, IReadOnlyList<InstallEntry> Files);

/// <summary>What one install did.</summary>
public sealed record InstallReport(
    string Project,
    string Pack,
    int Added,
    int Replaced,
    int Verified,
    string JournalPath,
    IReadOnlyList<InstallEntry> Files,
    int Milliseconds)
{
    public string Summary() => $"{Files.Count} file(s): {Added} added, {Replaced} replaced, {Verified} read back the same";
}

/// <summary>One file as the undo found it.</summary>
public sealed record UndoEntry(string Path, string Status, string Message);

/// <summary>What one undo did.</summary>
public sealed record UndoReport(string Project, int Restored, int Removed, IReadOnlyList<UndoEntry> Failures, int Milliseconds)
{
    public bool Ok => Failures.Count == 0;

    public string Summary() => Failures.Count == 0
        ? $"{Restored} file(s) put back, {Removed} added file(s) removed"
        : $"{Restored} file(s) put back, {Removed} removed, {Failures.Count} could not be undone";
}

/// <summary>
/// Installs a pack into a source project: every file the pack carries is written under
/// the project, a copy of the file it replaces sits beside it as <c>.bak</c>, and each
/// write is read back against the hash the pack holds. <see cref="Undo"/> reads the
/// journal, puts every <c>.bak</c> back, removes every added file, and names each failure
/// in a sentence of its own.
/// </summary>
public static class SourceInstall
{
    /// <summary>The journal the undo reads.</summary>
    public const string JournalName = "install.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Install one pack into a source project folder.</summary>
    public static InstallReport Install(string projectFolder, string packPath)
    {
        string project = Root(projectFolder, "nothing was installed");
        string pack = Path.GetFullPath(packPath);

        if (!File.Exists(pack))
        {
            throw new FileNotFoundException($"there is no pack at '{pack}', so nothing was installed.", pack);
        }

        PackV2Result read = PackV2.Read(pack);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var entries = new List<InstallEntry>();
        int added = 0;
        int replaced = 0;
        int verified = 0;

        foreach (ModFile file in read.Manifest.Files)
        {
            string relative = Inside(project, file.Path);
            string target = Path.Combine(project, relative.Replace('/', Path.DirectorySeparatorChar));
            string before = File.Exists(target) ? ModPack.Hash(File.ReadAllBytes(target)) : string.Empty;

            if (before.Length > 0)
            {
                File.Copy(target, target + ".bak", overwrite: true);
                replaced++;
            }
            else
            {
                added++;
            }

            byte[] bytes = FromArchive(pack, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);

            // Every write is read back: the file must hold the bytes and the hash of the pack.
            byte[] written = File.ReadAllBytes(target);
            string after = ModPack.Hash(written);

            if (after != file.Sha256 || written.Length != file.Bytes)
            {
                throw new InvalidOperationException($"'{relative}' was written, and it reads back as {written.Length} bytes and {after}, where the pack holds {file.Bytes} and {file.Sha256}.");
            }

            verified++;
            entries.Add(new InstallEntry(relative, before.Length > 0 ? "replaced" : "added", before, after, written.Length));
        }

        var journal = new InstallJournal(project, pack, DateTimeOffset.Now.ToString("O"), entries);
        string journalPath = Path.Combine(project, JournalName);
        File.WriteAllText(journalPath, JsonSerializer.Serialize(journal, Json));
        watch.Stop();

        return new InstallReport(project, pack, added, replaced, verified, journalPath, entries, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Put every file back, and name each failure in its own sentence.</summary>
    public static UndoReport Undo(string projectFolder)
    {
        string project = Root(projectFolder, "nothing was undone");
        string journalPath = Path.Combine(project, JournalName);

        if (!File.Exists(journalPath))
        {
            throw new FileNotFoundException($"there is no {JournalName} at '{project}', so there is no install to undo.", journalPath);
        }

        InstallJournal journal;

        try
        {
            journal = JsonSerializer.Deserialize<InstallJournal>(File.ReadAllText(journalPath), Json)
                ?? throw new InvalidDataException($"'{journalPath}' is empty.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"'{journalPath}' does not parse: {error.Message}");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var failures = new List<UndoEntry>();
        int restored = 0;
        int removed = 0;

        foreach (InstallEntry entry in journal.Files)
        {
            string relative = Inside(project, entry.Path);
            string target = Path.Combine(project, relative.Replace('/', Path.DirectorySeparatorChar));

            if (entry.Action == "added")
            {
                if (!File.Exists(target))
                {
                    failures.Add(new UndoEntry(relative, "gone", $"'{relative}' was added by the install, and it is no longer there, so there is nothing to remove."));
                    continue;
                }

                File.Delete(target);
                removed++;
                continue;
            }

            string backup = target + ".bak";

            if (!File.Exists(backup))
            {
                failures.Add(new UndoEntry(relative, "no-backup", $"'{relative}' was replaced by the install, and its .bak is gone, so the old bytes cannot be put back."));
                continue;
            }

            string before = ModPack.Hash(File.ReadAllBytes(backup));

            if (entry.Before.Length > 0 && before != entry.Before)
            {
                failures.Add(new UndoEntry(relative, "backup-changed", $"'{relative}' has a .bak whose hash is {before}, and the journal says {entry.Before}, so it was not put back."));
                continue;
            }

            File.Copy(backup, target, overwrite: true);
            File.Delete(backup);

            if (ModPack.Hash(File.ReadAllBytes(target)) != entry.Before)
            {
                failures.Add(new UndoEntry(relative, "read-back", $"'{relative}' was put back, and it reads back with a hash the journal does not name."));
                continue;
            }

            restored++;
        }

        File.Delete(journalPath);
        watch.Stop();

        return new UndoReport(project, restored, removed, failures, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The journal of a project, when it holds one.</summary>
    public static InstallJournal? ReadJournal(string projectFolder)
    {
        string journalPath = Path.Combine(Path.GetFullPath(projectFolder), JournalName);

        return File.Exists(journalPath)
            ? JsonSerializer.Deserialize<InstallJournal>(File.ReadAllText(journalPath), Json)
            : null;
    }

    /// <summary>One file of a pack, as the archive holds it.</summary>
    private static byte[] FromArchive(string pack, string path)
    {
        using FileStream stream = File.OpenRead(pack);
        using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
        System.IO.Compression.ZipArchiveEntry entry = archive.GetEntry(path)
            ?? throw new InvalidDataException($"the pack names '{path}', and the archive holds no such file.");

        using Stream content = entry.Open();
        using var memory = new MemoryStream();
        content.CopyTo(memory);

        return memory.ToArray();
    }

    /// <summary>A path inside the project, or a refusal.</summary>
    private static string Inside(string project, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(project, relative.Replace('/', Path.DirectorySeparatorChar)));

        if (!path.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relative}' is outside '{project}', so it was not written.", nameof(relative));
        }

        return Path.GetRelativePath(project, path).Replace('\\', '/');
    }

    private static string Root(string folder, string what)
    {
        string project = Path.GetFullPath(folder);

        if (!Directory.Exists(project))
        {
            throw new DirectoryNotFoundException($"there is no folder at '{project}', so {what}.");
        }

        return project;
    }
}
