using Cvr.Core.Deploy;
using Cvr.Core.Install;
using Cvr.Core.Mods;

namespace Cvr.Server;

/// <summary>
/// The mods part of the session. It answers over the same core the command line
/// calls, so the page and the terminal cannot disagree about a rule.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every game folder this machine knows, and which one is connected.</summary>
    public object Games()
    {
        IReadOnlyList<GameFolderInfo> folders = GameFolders.Discover();

        return new
        {
            folders,
            current = GameFolder is null ? null : GameFolders.Describe(GameFolder),
            shipped = folders.FirstOrDefault(folder => folder.IsShipped)?.Path,
        };
    }

    /// <summary>The mods installed in the connected game folder, in load order.</summary>
    public object Mods()
    {
        string game = RequireGame();
        IReadOnlyList<InstalledMod> mods = ModInstall.List(game);

        return new
        {
            game,
            kind = GameFolders.KindOf(game),
            shipped = GameFolders.KindOf(game) == "shipped",
            count = mods.Count,
            mods = mods.Select(mod => new
            {
                name = mod.Manifest.Name,
                version = mod.Manifest.Version,
                author = mod.Manifest.Author,
                description = mod.Manifest.Description,
                loadOrder = mod.Manifest.LoadOrder,
                files = mod.Manifest.Files.Count,
                folder = mod.Folder,
                installedAt = mod.InstalledAt,
            }),
        };
    }

    /// <summary>The one list of the packs this build wrote into the game's Paks folder.</summary>
    public object PakList()
    {
        string game = RequireGame();
        InstalledPaksReport report = InstalledPaks.List(game);

        return new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            files = report.Files,
            count = report.Packs.Count,
            bytes = report.Bytes,
            undo = InstalledPaks.Undo(report.GameFolder),
            summary = report.Summary(),
            packs = report.Packs.Select(pack => new
            {
                name = pack.Name,
                path = pack.Path,
                bytes = pack.Bytes,
                modified = pack.ModifiedUtc,
                sha256 = pack.Sha256,
                readable = pack.Readable,
                version = pack.Version,
                entries = pack.Entries,
                mount = pack.MountPoint,
                summary = pack.Summary(),
            }),
        };
    }

    /// <summary>Pack a mod folder into one archive, with a hash for every file.</summary>
    public object PackMod(string? folder, string? output)
    {
        string source = Full(folder, "mod_folder_missing");

        if (!Directory.Exists(source))
        {
            throw new SessionException("mod_folder_missing", $"no folder at '{source}'", 404);
        }

        string archive = string.IsNullOrWhiteSpace(output)
            ? source.TrimEnd('/', '\\') + ModPack.Extension
            : Full(output, "mod_path_bad");

        ModPackResult packed = ModPack.Pack(source, archive);

        return new
        {
            archive = packed.Path,
            bytes = packed.Bytes,
            sha256 = packed.Sha256,
            milliseconds = packed.Milliseconds,
            manifest = packed.Manifest,
            summary = packed.Summary(),
        };
    }

    /// <summary>Check an archive against its own manifest, before any install.</summary>
    public object CheckMod(string? file)
    {
        string archive = RequireFile(file);

        ModCheckResult result = ModPack.Check(archive);

        return new
        {
            archive = result.Path,
            ok = result.Ok,
            bad = result.Bad,
            files = result.Entries.Count,
            milliseconds = result.Milliseconds,
            manifest = result.Manifest,
            entries = result.Entries,
        };
    }

    /// <summary>Put a checked archive into the game folder, keeping what was there.</summary>
    public object InstallMod(string? file, bool force)
    {
        string game = RequireGame();
        string archive = RequireFile(file);

        ModInstallReport report = ModInstall.Install(archive, game, force);

        return new
        {
            game = report.GameFolder,
            unchanged = report.Unchanged,
            manifest = report.Manifest,
            summary = report.Summary(),
            changes = report.Changes,
        };
    }

    /// <summary>
    /// Choice B: write the pack into the game's <c>Content/Paks</c> as one new file, and
    /// read it back. Nothing the game shipped is written over, and no package is rebuilt.
    /// </summary>
    public object InstallPak(string? file)
    {
        string game = RequireGame();
        string archive = RequireFile(file);

        PakInstallReport report = PakInstall.Install(archive, game);

        return new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            name = report.Name,
            path = report.Path,
            source = report.Source,
            version = report.Version,
            mountPoint = report.MountPoint,
            bytes = report.Bytes,
            sha256 = report.Sha256,
            unchanged = report.Unchanged,
            entries = report.Entries,
            summary = report.Summary(),
        };
    }

    /// <summary>Choice B, undone: take away the one file an install added.</summary>
    public object UndoPak(string? name)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SessionException("pak_name_missing", "name the file to remove.");
        }

        PakUndoReport report = PakInstall.Undo(game, name);

        return new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            name = report.Name,
            path = report.Path,
            removed = 1,
            bytes = report.Bytes,
            filesBefore = report.FilesBefore,
            filesAfter = report.FilesAfter,
            summary = report.Summary(),
        };
    }

    /// <summary>Take a mod out again and put the previous files back.</summary>
    public object UninstallMod(string? name)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SessionException("mod_name_missing", "name the mod to remove.");
        }

        IReadOnlyList<ModChange> changes = ModInstall.Remove(game, name);

        return new
        {
            game,
            name,
            removed = changes.Count,
            changes,
            summary = $"removed {name} from {System.IO.Path.GetFileName(game)}: {changes.Count} file(s).",
        };
    }

    private string RequireGame() => GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");

    private static string RequireFile(string? file)
    {
        string path = Full(file, "mod_file_missing");

        if (!File.Exists(path))
        {
            throw new SessionException("mod_file_missing", $"no archive at '{path}'", 404);
        }

        return path;
    }

    private static string Full(string? path, string code)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new SessionException(code, "a path is needed.");
        }

        try
        {
            return System.IO.Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new SessionException(code, $"'{path}' is not a path this build can use.");
        }
    }
}
