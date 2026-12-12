using System.IO.Compression;
using System.Text.Json;

namespace Cvr.Core.Mods;

/// <summary>One file an install wrote, kept or took away.</summary>
public sealed record ModChange(string Path, string Action, long Bytes, string Sha256)
{
    /// <summary>The size of the file before the install, or 0 when the file is new.</summary>
    public long Was { get; init; }
}

/// <summary>What one install did, so the person can read it and undo it.</summary>
public sealed record ModInstallReport(
    string GameFolder,
    string ModFolder,
    ModManifest Manifest,
    bool Unchanged,
    IReadOnlyList<ModChange> Changes)
{
    /// <summary>Files the install added or replaced.</summary>
    public int FilesWritten => Changes.Count(change => change.Action is "added" or "replaced");

    /// <summary>The bytes those files held before the install.</summary>
    public long BytesBefore => Changes.Sum(change => change.Was);

    /// <summary>The bytes those files hold after the install.</summary>
    public long BytesAfter => Changes.Where(change => change.Action is "added" or "replaced").Sum(change => change.Bytes);

    /// <summary>One line for the terminal.</summary>
    public string Summary() => Unchanged
        ? $"{Manifest.Name} {Manifest.Version} is already installed, byte for byte. Nothing was written."
        : $"installed {Manifest.Name} {Manifest.Version}: {FilesWritten} file(s) written, {BytesAfter} bytes. The same file(s) held {BytesBefore} bytes before.";
}

/// <summary>What one undo did, with the size of the game's files before and after.</summary>
public sealed record ModUndoReport(
    string GameFolder,
    string Name,
    int FilesRestored,
    int FilesRemoved,
    int FilesBefore,
    long BytesBefore,
    int FilesAfter,
    long BytesAfter,
    IReadOnlyList<ModChange> Changes)
{
    /// <summary>One line for the terminal.</summary>
    public string Summary() =>
        $"undid {Name}: {FilesRestored} file(s) put back, {FilesRemoved} taken away. " +
        $"{FilesBefore} file(s), {BytesBefore} bytes before; {FilesAfter} file(s), {BytesAfter} bytes after.";
}

/// <summary>One mod as the game folder holds it.</summary>
public sealed record InstalledMod(ModManifest Manifest, string Folder, DateTimeOffset InstalledAt)
{
    /// <summary>One line for the terminal.</summary>
    public string Describe() => $"{Manifest.Describe()}, installed {InstalledAt:yyyy-MM-dd HH:mm}";
}

/// <summary>
/// Put a packed mod into a game folder, and take it out again. This build installs
/// layout files only: a <c>Maps/*.cvr</c>, which the game reads with no change of
/// its own. Other paths are refused here until the loader exists.
/// </summary>
public static class ModInstall
{
    /// <summary>The folder under the game folder that holds installed mods.</summary>
    public const string ModsFolder = "Mods";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Install a folder or an archive. A folder is packed first, so it is checked the same way.</summary>
    public static ModInstallReport InstallPath(string path, string gameFolder, bool force)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!Directory.Exists(path)) return Install(path, gameFolder, force);

        string archive = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "cvr-pack-" + Guid.NewGuid().ToString("n") + ModPack.Extension);

        try
        {
            ModPackResult packed = ModPack.Pack(path, archive);
            return Install(packed.Path, gameFolder, force);
        }
        finally
        {
            try
            {
                if (File.Exists(archive)) File.Delete(archive);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A temp archive left behind is not worth failing an install for.
            }
        }
    }

    /// <summary>Install one archive into the game's <c>Maps</c> folder, keeping what was there.</summary>
    public static ModInstallReport Install(string archive, string gameFolder, bool force)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archive);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string game = System.IO.Path.GetFullPath(gameFolder);
        Cvr.Core.Install.GameFolderCheck check = Cvr.Core.Install.GameInstall.CheckGameFolder(game);

        if (!check.IsGame)
        {
            throw new ArgumentException(check.Why, nameof(gameFolder));
        }

        ModCheckResult verified = ModPack.Check(archive);

        if (!verified.Ok)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(archive)} failed its own check: {verified.Bad} file(s) are missing or changed.");
        }

        ModManifest manifest = verified.Manifest;
        string folder = System.IO.Path.Combine(game, ModsFolder, manifest.Name);
        string record = System.IO.Path.Combine(folder, ModPack.ManifestName);
        bool installed = File.Exists(record);

        var targets = new List<(string Path, byte[] Bytes)>();

        using (FileStream stream = File.OpenRead(verified.Path))
        using (var source = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (ModFile file in manifest.Files)
            {
                string relative = CheckTarget(file.Path);
                ZipArchiveEntry entry = source.GetEntry(file.Path)
                    ?? throw new InvalidDataException($"the archive has no {file.Path}.");
                using Stream content = entry.Open();
                using var memory = new MemoryStream();
                content.CopyTo(memory);
                targets.Add((relative, memory.ToArray()));
            }
        }

        if (installed)
        {
            ModManifest previous = ReadRecord(record);

            if (previous.Version == manifest.Version && previous.Files.All(file => SameHash(game, file)))
            {
                return new ModInstallReport(game, folder, manifest, true, Array.Empty<ModChange>());
            }

            if (!force)
            {
                throw new InvalidOperationException($"{manifest.Name} {previous.Version} is already installed. Tick force to replace it with {manifest.Version}.");
            }
        }

        var changes = new List<ModChange>();

        foreach ((string relative, byte[] bytes) in targets)
        {
            string target = System.IO.Path.Combine(game, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
            string sha = ModPack.Hash(bytes);
            bool existed = File.Exists(target);

            if (existed && ModPack.Hash(File.ReadAllBytes(target)) == sha)
            {
                changes.Add(new ModChange(target, "kept", bytes.Length, sha));
                continue;
            }

            string? parent = System.IO.Path.GetDirectoryName(target);

            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            if (existed)
            {
                string backup = target + ".bak";
                long was = new FileInfo(target).Length;

                if (!File.Exists(backup))
                {
                    File.Copy(target, backup);
                    changes.Add(new ModChange(backup, "kept", new FileInfo(backup).Length, ModPack.Hash(File.ReadAllBytes(backup))));
                }

                File.WriteAllBytes(target, bytes);

                if (ModPack.Hash(File.ReadAllBytes(target)) != sha)
                {
                    throw new IOException($"the install wrote {relative} with the wrong bytes.");
                }

                changes.Add(new ModChange(target, "replaced", bytes.Length, sha) { Was = was });
                continue;
            }

            File.WriteAllBytes(target, bytes);

            if (ModPack.Hash(File.ReadAllBytes(target)) != sha)
            {
                throw new IOException($"the install wrote {relative} with the wrong bytes.");
            }

            changes.Add(new ModChange(target, "added", bytes.Length, sha));
        }

        Directory.CreateDirectory(folder);
        WriteRecord(record, manifest with { Files = manifest.Files }, DateTimeOffset.UtcNow);

        return new ModInstallReport(game, folder, manifest, false, changes);
    }

    /// <summary>Every installed mod, in load order and then by name.</summary>
    public static IReadOnlyList<InstalledMod> List(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = System.IO.Path.Combine(System.IO.Path.GetFullPath(gameFolder), ModsFolder);

        if (!Directory.Exists(root))
        {
            return Array.Empty<InstalledMod>();
        }

        var mods = new List<InstalledMod>();

        foreach (string record in Directory.EnumerateFiles(root, ModPack.ManifestName, SearchOption.AllDirectories))
        {
            try
            {
                using FileStream stream = File.OpenRead(record);
                JsonElement json = JsonDocument.Parse(stream).RootElement;
                ModManifest manifest = JsonSerializer.Deserialize<ModManifest>(json.GetRawText(), Json) ?? throw new InvalidDataException("empty manifest");
                DateTimeOffset at = json.TryGetProperty("installedAt", out JsonElement stamp) && stamp.TryGetDateTimeOffset(out DateTimeOffset value)
                    ? value
                    : File.GetLastWriteTime(record);

                mods.Add(new InstalledMod(manifest, System.IO.Path.GetDirectoryName(record)!, at));
            }
            catch (Exception error) when (error is JsonException or InvalidDataException)
            {
                // A broken record is left alone; the folder still counts as a mod folder.
            }
        }

        return mods
            .OrderBy(mod => mod.Manifest.LoadOrder)
            .ThenBy(mod => mod.Manifest.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Undo one install in one step: put back what it replaced, take away what it added.</summary>
    public static ModUndoReport Undo(string gameFolder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        string mod = ModPack.CheckName(name);
        string game = System.IO.Path.GetFullPath(gameFolder);
        string folder = System.IO.Path.Combine(game, ModsFolder, mod);
        string record = System.IO.Path.Combine(folder, ModPack.ManifestName);

        if (!File.Exists(record))
        {
            throw new DirectoryNotFoundException($"{mod} is not installed in {game}.");
        }

        ModManifest manifest = ReadRecord(record);
        var before = new List<(string Target, long Bytes)>();

        foreach (ModFile file in manifest.Files)
        {
            string target = System.IO.Path.Combine(game, CheckTarget(file.Path).Replace('/', System.IO.Path.DirectorySeparatorChar));

            if (File.Exists(target)) before.Add((target, new FileInfo(target).Length));
        }

        var changes = new List<ModChange>();
        int restored = 0;
        int removed = 0;

        foreach (ModFile file in manifest.Files)
        {
            string target = System.IO.Path.Combine(game, CheckTarget(file.Path).Replace('/', System.IO.Path.DirectorySeparatorChar));
            string backup = target + ".bak";

            if (File.Exists(backup))
            {
                long was = new FileInfo(target).Length;
                File.Copy(backup, target, overwrite: true);
                File.Delete(backup);
                restored++;
                changes.Add(new ModChange(target, "restored", new FileInfo(target).Length, ModPack.Hash(File.ReadAllBytes(target))) { Was = was });
            }
            else if (File.Exists(target))
            {
                long was = new FileInfo(target).Length;
                File.Delete(target);
                removed++;
                changes.Add(new ModChange(target, "removed", 0, string.Empty) { Was = was });
            }
        }

        Directory.Delete(folder, recursive: true);

        var after = new List<(string Target, long Bytes)>();

        foreach (ModFile file in manifest.Files)
        {
            string target = System.IO.Path.Combine(game, CheckTarget(file.Path).Replace('/', System.IO.Path.DirectorySeparatorChar));

            if (File.Exists(target)) after.Add((target, new FileInfo(target).Length));
        }

        return new ModUndoReport(
            game,
            mod,
            restored,
            removed,
            before.Count,
            before.Sum(item => item.Bytes),
            after.Count,
            after.Sum(item => item.Bytes),
            changes);
    }

    /// <summary>Take one mod out: put back what it replaced, and delete the rest.</summary>
    public static IReadOnlyList<ModChange> Remove(string gameFolder, string name) => Undo(gameFolder, name).Changes;

    /// <summary>A mod may write only a <c>.cvr</c> in <c>Maps/</c>, and never a path that leaves the game folder.</summary>
    public static string CheckTarget(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string text = path.Replace('\\', '/').Trim().TrimStart('/');

        if (text.Contains("..", StringComparison.Ordinal) || text.Contains(':'))
        {
            throw new InvalidDataException($"'{path}' leaves the game folder; a mod writes inside it only.");
        }

        if (!text.StartsWith("Maps/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"'{path}' is not under Maps/. This build installs layout mods only; other paths wait for the loader.");
        }

        string name = text["Maps/".Length..];

        if (name.Contains('/'))
        {
            throw new InvalidDataException($"'{path}' is a folder under Maps/; a mod writes files there, not folders.");
        }

        Cvr.Core.Install.GameInstall.CheckName(name);

        return "Maps/" + name;
    }

    /// <summary>True when the file the record names is in the game folder with the hash it was given.</summary>
    private static bool SameHash(string gameFolder, ModFile file)
    {
        string path = System.IO.Path.Combine(gameFolder, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
        return File.Exists(path) && ModPack.Hash(File.ReadAllBytes(path)) == file.Sha256;
    }

    private static ModManifest ReadRecord(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<ModManifest>(stream, Json)
            ?? throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} is empty.");
    }

    private static void WriteRecord(string path, ModManifest manifest, DateTimeOffset installedAt)
    {
        var record = new
        {
            manifest.Name,
            manifest.Version,
            manifest.Author,
            manifest.Description,
            manifest.LoadOrder,
            manifest.Files,
            installedAt,
        };

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(record, Json));
    }
}
