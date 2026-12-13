namespace Cvr.Core.Deploy;

using System.Text.Json;
using System.Text.Json.Serialization;
using Cvr.Core.Mods;

/// <summary>One file a backup holds, at its path inside the game folder.</summary>
public sealed record BackupFile(string Path, long Bytes, string Sha256);

/// <summary>What a backup folder says about the game it came from.</summary>
public sealed record BackupManifest(string Game, string SavedAt, IReadOnlyList<BackupFile> Files);

/// <summary>What a backup did.</summary>
public sealed record BackupResult(string Folder, string ManifestPath, int Files, long Bytes, int Milliseconds)
{
    public string Summary() => $"backed up {Files} file(s), {Bytes} bytes, to {Folder}";
}

/// <summary>One file as a restore found it.</summary>
public sealed record RestoreEntry(string Path, string Status, long Bytes);

/// <summary>What a restore did.</summary>
public sealed record RestoreResult(string Folder, int Restored, int Same, int Missing, IReadOnlyList<RestoreEntry> Entries, int Milliseconds)
{
    public bool Ok => Missing == 0;

    public string Summary() => $"{Restored} file(s) put back, {Same} already the same, {Missing} missing";
}

/// <summary>
/// A backup of named files in a game folder, and the restore that puts them back. The
/// backup keeps every file with its size and hash in <c>backup.json</c>, so a restore
/// can say which files it changed and which were already the same. Nothing is written
/// into the game folder except by <see cref="Restore"/>, which writes back a copy that
/// the backup holds.
/// </summary>
public static class GameBackup
{
    /// <summary>The manifest a backup folder holds.</summary>
    public const string ManifestName = "backup.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Back up the named files of a game folder.</summary>
    public static BackupResult Save(string gameFolder, string backupFolder, IEnumerable<string> relativePaths)
    {
        string game = Root(gameFolder, "nothing was backed up");

        if (relativePaths is null) throw new ArgumentNullException(nameof(relativePaths));

        string folder = Path.GetFullPath(backupFolder);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var files = new List<BackupFile>();

        foreach (string relative in relativePaths)
        {
            string saved = Inside(game, relative);
            string source = Path.Combine(game, saved.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"'{saved}' is not a file in '{game}', so it was not backed up.", source);
            }

            byte[] bytes = File.ReadAllBytes(source);
            string copy = Path.Combine(folder, "files", saved.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.WriteAllBytes(copy, bytes);
            files.Add(new BackupFile(saved, bytes.Length, ModPack.Hash(bytes)));
        }

        if (files.Count == 0)
        {
            throw new ArgumentException("a backup needs at least one file, and none was named.", nameof(relativePaths));
        }

        var manifest = new BackupManifest(game, DateTimeOffset.Now.ToString("O"), files);
        Directory.CreateDirectory(folder);
        string manifestPath = Path.Combine(folder, ManifestName);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, Json));
        watch.Stop();

        return new BackupResult(folder, manifestPath, files.Count, files.Sum(file => file.Bytes), (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Put the files of a backup back into the game folder.</summary>
    public static RestoreResult Restore(string gameFolder, string backupFolder)
    {
        string game = Root(gameFolder, "nothing was restored");
        string folder = Path.GetFullPath(backupFolder);
        string manifestPath = Path.Combine(folder, ManifestName);

        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException($"there is no {ManifestName} at '{folder}', so nothing was restored.", manifestPath);
        }

        BackupManifest manifest;

        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), Json)
                ?? throw new InvalidDataException($"'{manifestPath}' is empty.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"'{manifestPath}' does not parse: {error.Message}");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var entries = new List<RestoreEntry>();
        int restored = 0;
        int same = 0;
        int missing = 0;

        foreach (BackupFile file in manifest.Files)
        {
            string relative = Inside(game, file.Path);
            string copy = Path.Combine(folder, "files", relative.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(copy))
            {
                missing++;
                entries.Add(new RestoreEntry(relative, "missing", 0));
                continue;
            }

            byte[] bytes = File.ReadAllBytes(copy);
            string target = Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar));
            string status = File.Exists(target) && ModPack.Hash(File.ReadAllBytes(target)) == file.Sha256 ? "same" : "restored";

            if (status == "same")
            {
                same++;
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, bytes);
                restored++;
            }

            entries.Add(new RestoreEntry(relative, status, bytes.Length));
        }

        watch.Stop();

        return new RestoreResult(folder, restored, same, missing, entries, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The files a backup folder holds, as it recorded them.</summary>
    public static IReadOnlyList<BackupFile> Read(string backupFolder)
    {
        string manifestPath = Path.Combine(Path.GetFullPath(backupFolder), ManifestName);

        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException($"there is no {ManifestName} at '{backupFolder}', so there is no backup to read.", manifestPath);
        }

        BackupManifest manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), Json)
            ?? throw new InvalidDataException($"'{manifestPath}' is empty.");

        return manifest.Files;
    }

    /// <summary>A path inside the game folder, or a refusal.</summary>
    private static string Inside(string game, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar)));

        if (!path.StartsWith(game + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relative}' is outside '{game}', so it was not touched.", nameof(relative));
        }

        return Path.GetRelativePath(game, path).Replace('\\', '/');
    }

    private static string Root(string gameFolder, string what)
    {
        string game = Path.GetFullPath(gameFolder);

        if (!Directory.Exists(game))
        {
            throw new DirectoryNotFoundException($"there is no folder at '{game}', so {what}.");
        }

        return game;
    }
}
