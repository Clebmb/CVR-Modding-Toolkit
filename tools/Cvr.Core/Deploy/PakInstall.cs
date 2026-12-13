namespace Cvr.Core.Deploy;

using Cvr.Core.Install;
using Cvr.Core.Mods;

/// <summary>What one install into the installed game's pak folder did.</summary>
public sealed record PakInstallReport(
    string GameFolder,
    string PaksFolder,
    string Name,
    string Path,
    string Pack,
    long Bytes,
    string Sha256,
    bool Unchanged)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() => Unchanged
        ? $"{Name} is in Content/Paks with the bytes it already had (sha256 {Sha256}). Nothing was written."
        : $"{Name} is in Content/Paks: {Bytes} bytes, sha256 {Sha256}. No file of the game's own was touched.";
}

/// <summary>What one undo did: the one file it took away, and the size of the folder around it.</summary>
public sealed record PakUndoReport(
    string GameFolder,
    string PaksFolder,
    string Name,
    string Path,
    long Bytes,
    int FilesBefore,
    int FilesAfter)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() =>
        $"removed {Name} from Content/Paks: one file, {Bytes} bytes. " +
        $"The folder holds {FilesAfter} file(s) now, and held {FilesBefore} before; no file of the game's own was touched.";
}

/// <summary>
/// Choice B of the install: the pack a mod ships goes into the game's
/// <c>Content/Paks</c> as one new file, beside the game's own packages. Nothing that
/// exists there is written over, and <c>CVR-Windows.pak</c> is never rebuilt. The name
/// always starts with <see cref="Prefix"/> and ends in the pack extension, so a file of
/// the game's own can never be mistaken for one of these, and undo refuses to touch one.
/// </summary>
public static class PakInstall
{
    /// <summary>The folder in the game that holds the game's own packages.</summary>
    public const string Paks = "Content/Paks";

    /// <summary>Every file this build adds there starts with this.</summary>
    public const string Prefix = "~~toolkit-";

    private static readonly char[] Separators = { '/', '\\', ':' };

    /// <summary>The one file name a mod gets in <c>Content/Paks</c>.</summary>
    public static string TargetName(ModManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        string version = Slug(manifest.Version);

        if (version.Length == 0)
        {
            version = "0.0.0";
        }

        return CheckName(Prefix + Slug(manifest.Name) + "-" + version + ModPack.Extension);
    }

    /// <summary>
    /// Write the pack into <c>Content/Paks</c> as one file, then read it back and compare
    /// it with the pack. A file that already holds these bytes is left alone; a file that
    /// holds other bytes is refused, so nothing of the game's own is written over.
    /// </summary>
    public static PakInstallReport Install(string packPath, string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packPath);

        string pack = System.IO.Path.GetFullPath(packPath);

        if (!File.Exists(pack))
        {
            throw new FileNotFoundException($"there is no pack at '{pack}', so nothing was installed.", pack);
        }

        ModCheckResult check = ModPack.Check(pack);

        if (!check.Ok)
        {
            throw new InvalidDataException(
                $"{System.IO.Path.GetFileName(pack)} failed its own check: {check.Bad} file(s) are missing or changed, so nothing was installed.");
        }

        string folder = PaksFolder(gameFolder);
        string name = TargetName(check.Manifest);
        string target = System.IO.Path.Combine(folder, name);
        byte[] bytes = File.ReadAllBytes(pack);
        string sha = ModPack.Hash(bytes);

        if (File.Exists(target))
        {
            string there = ModPack.Hash(File.ReadAllBytes(target));

            if (there == sha)
            {
                return new PakInstallReport(System.IO.Path.GetFullPath(gameFolder), folder, name, target, pack, bytes.Length, sha, true);
            }

            throw new InvalidOperationException(
                $"Content/Paks already holds '{name}', and its bytes are not this pack's, so it was not written over. Nothing was written.");
        }

        // Write beside the target first, then move it into place in one step.
        string temporary = target + ".installing";

        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, target);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        string read = ModPack.Hash(File.ReadAllBytes(target));

        if (read != sha)
        {
            File.Delete(target);

            throw new IOException(
                $"'{name}' was written with sha256 {read}, and not the {sha} it holds, so it was removed. The folder holds what it held before.");
        }

        return new PakInstallReport(System.IO.Path.GetFullPath(gameFolder), folder, name, target, pack, bytes.Length, read, false);
    }

    /// <summary>
    /// Take away the one file an install added, and nothing else. A name this build did
    /// not write is refused, so a file of the game's own cannot be removed here.
    /// </summary>
    public static PakUndoReport Undo(string gameFolder, string name)
    {
        string mod = CheckName(name);
        string folder = PaksFolder(gameFolder);
        string target = System.IO.Path.Combine(folder, mod);

        if (!File.Exists(target))
        {
            throw new FileNotFoundException($"'{mod}' is not in Content/Paks, so there is nothing to remove.");
        }

        int before = Directory.EnumerateFiles(folder).Count();
        long bytes = new FileInfo(target).Length;

        File.Delete(target);

        int after = Directory.EnumerateFiles(folder).Count();

        return new PakUndoReport(System.IO.Path.GetFullPath(gameFolder), folder, mod, target, bytes, before, after);
    }

    /// <summary>
    /// A name this build writes: no path, the toolkit prefix, the pack extension. A name
    /// of the game's own such as <c>CVR-Windows.pak</c> fails every one of those rules.
    /// </summary>
    public static string CheckName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        string text = name.Trim();

        if (text.IndexOfAny(Separators) >= 0 || text.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"'{name}' is a path, not a file name.", nameof(name));
        }

        if (text.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{name}' holds '..', so it is not a name this build writes.", nameof(name));
        }

        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"'{name}' does not start with {Prefix}, so this build did not write it and will not touch it.", nameof(name));
        }

        if (!text.EndsWith(ModPack.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"'{name}' does not end in {ModPack.Extension}, so it is not a file this build put in Content/Paks.", nameof(name));
        }

        return text;
    }

    /// <summary>The game's <c>Content/Paks</c> folder, or a sentence that says why there is none.</summary>
    private static string PaksFolder(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string game = System.IO.Path.GetFullPath(gameFolder);
        GameFolderCheck check = GameInstall.CheckGameFolder(game);

        if (!check.IsGame)
        {
            throw new ArgumentException(check.Why, nameof(gameFolder));
        }

        string folder = System.IO.Path.Combine(game, "Content", "Paks");

        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"{game} holds no Content/Paks folder, so a mod has nowhere to go.");
        }

        return folder;
    }

    /// <summary>A part of a file name: letters, digits, dot, dash and underscore.</summary>
    private static string Slug(string? text)
    {
        var builder = new System.Text.StringBuilder();

        foreach (char character in (text ?? string.Empty).Trim())
        {
            builder.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '-');
        }

        string slug = builder.ToString().Trim('-', '.');

        return slug.Length > 48 ? slug[..48] : slug;
    }
}
