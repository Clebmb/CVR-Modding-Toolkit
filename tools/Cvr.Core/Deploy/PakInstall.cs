namespace Cvr.Core.Deploy;

using System.Security.Cryptography;

/// <summary>What one install into the installed game's pak folder did.</summary>
public sealed record PakInstallReport(
    string GameFolder,
    string PaksFolder,
    string Name,
    string Path,
    string Source,
    string MountPoint,
    int Version,
    long Bytes,
    string Sha256,
    bool Unchanged,
    IReadOnlyList<PakEntry> Entries)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() => Unchanged
        ? $"{Name} is in Content/Paks with the bytes it already had (sha256 {Sha256}). Nothing was written."
        : $"{Name} is in Content/Paks: a pak of version {Version}, {Entries.Count} file(s), {Bytes} bytes, sha256 {Sha256}. " +
          "No file of the game's own was touched.";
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
/// Choice B of the install: a real pak goes into the game's <c>Content/Paks</c> beside
/// <c>CVR-Windows.pak</c>, so the engine can mount it. The name is
/// <c>ZZZ_toolkit_&lt;name&gt;_P.pak</c>: it sorts after the game's own pak, and the
/// <c>_P</c> marks a patch pak, which the engine mounts after the pak it patches. A file
/// that already holds other bytes is refused, so nothing the game shipped is written
/// over, and an undo removes that one file and nothing else.
/// </summary>
public static class PakInstall
{
    /// <summary>The folder in the game that holds the game's own packages.</summary>
    public const string Paks = "Content/Paks";

    /// <summary>Every file this build adds there starts with this.</summary>
    public const string Prefix = "ZZZ_toolkit_";

    /// <summary>The marker that sorts a pack after the game's own, used on its own in a name.</summary>
    public const string Leading = "ZZZ_";

    /// <summary>And ends with this: a patch pak, mounted later, so its files win.</summary>
    public const string Marker = "_P";

    /// <summary>The suffix a name gets: the patch marker and the extension.</summary>
    public const string Suffix = Marker + PakFile.Extension;

    private static readonly char[] Separators = { '/', '\\', ':' };

    /// <summary>The one file name a pak gets in <c>Content/Paks</c>.</summary>
    public static string TargetName(string pakFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pakFile);

        string stem = System.IO.Path.GetFileNameWithoutExtension(pakFile);

        // A name that already carries this build's marks keeps each of them once, so
        // ZZZ_cvr_text_P.pak and ZZZ_toolkit_cvr_text_P.pak both land as one name, and a
        // name that was doubled by an older build comes out single.
        string before;

        do
        {
            before = stem;

            if (stem.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                stem = stem[Prefix.Length..];
            }

            if (stem.StartsWith(Leading, StringComparison.OrdinalIgnoreCase))
            {
                stem = stem[Leading.Length..];
            }

            if (stem.EndsWith(Marker, StringComparison.OrdinalIgnoreCase) && stem.Length > Marker.Length)
            {
                stem = stem[..^Marker.Length];
            }
        }
        while (!string.Equals(before, stem, StringComparison.Ordinal));

        return CheckName(Prefix + Slug(stem) + Suffix);
    }

    /// <summary>
    /// Write the pak into <c>Content/Paks</c> as one file, then read it back: the bytes
    /// must hash the same, and every file inside it must read back as the pak held it.
    /// A file that already holds these bytes is left alone; one that holds others is
    /// refused, so nothing of the game's own is written over.
    /// </summary>
    public static PakInstallReport Install(string pakPath, string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pakPath);

        string source = System.IO.Path.GetFullPath(pakPath);

        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"there is no pak at '{source}', so nothing was installed.", source);
        }

        if (!source.EndsWith(PakFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"'{System.IO.Path.GetFileName(source)}' does not end in {PakFile.Extension}, so the game will not mount it.");
        }

        // Read the pak before the write: the footer, the three hashes, and every entry.
        PakReport pak = PakFile.Read(source);
        string folder = PaksFolder(gameFolder);
        string name = TargetName(source);
        string target = System.IO.Path.Combine(folder, name);
        byte[] bytes = File.ReadAllBytes(source);
        string sha = Hash(bytes);

        if (File.Exists(target))
        {
            if (Hash(File.ReadAllBytes(target)) == sha)
            {
                return new PakInstallReport(
                    System.IO.Path.GetFullPath(gameFolder), folder, name, target, source, pak.MountPoint, pak.Version,
                    bytes.Length, sha, true, pak.Entries);
            }

            throw new InvalidOperationException(
                $"Content/Paks already holds '{name}', and its bytes are not this pak's, so it was not written over. Nothing was written.");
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

        string read = Hash(File.ReadAllBytes(target));

        if (read != sha)
        {
            File.Delete(target);

            throw new IOException(
                $"'{name}' was written with sha256 {read}, and not the {sha} it holds, so it was removed. The folder holds what it held before.");
        }

        // Read the written file again as a pak, so the entry list is checked too.
        PakReport back = PakFile.Read(target);

        if (back.Version != pak.Version || back.MountPoint != pak.MountPoint ||
            back.Entries.Count != pak.Entries.Count ||
            !back.Entries.Select(entry => entry.Path).SequenceEqual(pak.Entries.Select(entry => entry.Path), StringComparer.Ordinal) ||
            !back.Entries.Select(entry => entry.Sha256).SequenceEqual(pak.Entries.Select(entry => entry.Sha256), StringComparer.Ordinal))
        {
            File.Delete(target);

            throw new IOException(
                $"'{name}' was written, and it does not read back with the {pak.Entries.Count} file(s) and the mount point it was made with, " +
                "so it was removed. The folder holds what it held before.");
        }

        return new PakInstallReport(
            System.IO.Path.GetFullPath(gameFolder), folder, name, target, source, back.MountPoint, back.Version,
            bytes.Length, read, false, back.Entries);
    }

    /// <summary>
    /// Take away the one file an install added, and nothing else. A name this build did
    /// not write is refused, so a file of the game's own cannot be removed here.
    /// </summary>
    public static PakUndoReport Undo(string gameFolder, string name)
    {
        string pak = CheckName(name);
        string folder = PaksFolder(gameFolder);
        string target = System.IO.Path.Combine(folder, pak);

        if (!File.Exists(target))
        {
            throw new FileNotFoundException($"'{pak}' is not in Content/Paks, so there is nothing to remove.");
        }

        int before = Directory.EnumerateFiles(folder).Count();
        long bytes = new FileInfo(target).Length;

        File.Delete(target);

        int after = Directory.EnumerateFiles(folder).Count();

        return new PakUndoReport(System.IO.Path.GetFullPath(gameFolder), folder, pak, target, bytes, before, after);
    }

    /// <summary>
    /// A name this build writes: no path, the toolkit prefix, the patch-pak suffix. A name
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

        if (!text.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"'{name}' does not end in {Suffix}, so it is not a patch pak this build put in Content/Paks.", nameof(name));
        }

        return text;
    }

    /// <summary>The game's <c>Content/Paks</c> folder, or a sentence that says why there is none.</summary>
    private static string PaksFolder(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string game = System.IO.Path.GetFullPath(gameFolder);
        Cvr.Core.Install.GameFolderCheck check = Cvr.Core.Install.GameInstall.CheckGameFolder(game);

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

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
