using System.Security.Cryptography;

namespace Cvr.Core.Install;

/// <summary>What a folder is, as far as the game goes: its <c>Maps</c> folder, or why it has none.</summary>
public sealed record GameFolderCheck(bool IsGame, string MapsFolder, string Why);

/// <summary>One file the install touched, or kept.</summary>
public sealed record InstallChange(string Path, string Action, long Bytes, string Sha256);

/// <summary>One file in the game's <c>Maps</c> folder, as the game lists it.</summary>
public sealed record MapsFile(string Name, long Bytes, DateTimeOffset WrittenAt);

/// <summary>Everything an install did, so the page can list it and the person can check it.</summary>
public sealed record InstallReport(
    string GameFolder,
    string MapsFolder,
    string FileName,
    string Path,
    long Bytes,
    string Sha256,
    int Rooms,
    bool Unchanged,
    InstallChange? Backup,
    IReadOnlyList<InstallChange> Changes,
    IReadOnlyList<MapsFile> Maps)
{
    /// <summary>One line for the page: what went into the game folder.</summary>
    public string Summary()
    {
        if (Unchanged)
        {
            return $"{FileName} is already in the game folder, byte for byte. Nothing was written.";
        }

        string backup = Backup is null ? "there was no file to keep" : $"the file that was there is kept as {System.IO.Path.GetFileName(Backup.Path)}";
        return $"{FileName} is in the game folder with {Rooms} rooms; {backup}.";
    }
}

/// <summary>
/// Put a layout into the game's <c>Maps</c> folder, keeping what was there. Nothing
/// here runs on its own: a caller names the file, and the page only calls this
/// when the person presses the install button.
/// </summary>
public static class GameInstall
{
    private static readonly char[] Separators = { '/', '\\' };

    /// <summary>A game folder holds <c>Maps</c>, and one of <c>Content</c>, <c>CVR.uproject</c> or an executable.</summary>
    public static GameFolderCheck CheckGameFolder(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string folder = System.IO.Path.GetFullPath(gameFolder);

        if (!Directory.Exists(folder))
        {
            return new GameFolderCheck(false, string.Empty, $"there is no folder at {folder}.");
        }

        string maps = System.IO.Path.Combine(folder, "Maps");

        if (!Directory.Exists(maps))
        {
            return new GameFolderCheck(false, maps, $"{folder} has no Maps folder, so it is not a game folder.");
        }

        bool content = Directory.Exists(System.IO.Path.Combine(folder, "Content"));
        bool project = File.Exists(System.IO.Path.Combine(folder, "CVR.uproject"));
        bool executable = Directory.EnumerateFiles(folder, "*.exe").Any();

        if (!content && !project && !executable)
        {
            return new GameFolderCheck(false, maps, $"{folder} has a Maps folder but no Content folder, CVR.uproject or .exe, so it is not a game folder.");
        }

        return new GameFolderCheck(true, maps, string.Empty);
    }

    /// <summary>
    /// Write <paramref name="bytes"/> into the game's <c>Maps</c> folder under
    /// <paramref name="fileName"/>, keeping the file that was there as <c>.bak</c>.
    /// A folder the caller names is used instead of the game's own, so a person can
    /// try an install somewhere else first.
    /// </summary>
    public static InstallReport Install(string gameFolder, byte[] bytes, string fileName, int rooms, string? mapsFolder = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        GameFolderCheck game = CheckGameFolder(gameFolder);

        if (!game.IsGame)
        {
            throw new ArgumentException(game.Why, nameof(gameFolder));
        }

        string name = CheckName(fileName);
        string target = System.IO.Path.Combine(
            string.IsNullOrWhiteSpace(mapsFolder) ? game.MapsFolder : System.IO.Path.GetFullPath(mapsFolder),
            name);

        string sha = Hash(bytes);
        bool existed = File.Exists(target);
        string? previousSha = existed ? FileBackupHash(target) : null;

        if (existed && previousSha == sha)
        {
            return new InstallReport(
                System.IO.Path.GetFullPath(gameFolder),
                System.IO.Path.GetDirectoryName(target)!,
                name,
                target,
                bytes.Length,
                sha,
                rooms,
                true,
                null,
                Array.Empty<InstallChange>(),
                List(target));
        }

        InstallChange? backup = null;

        if (existed)
        {
            string backupPath = target + ".bak";
            File.Copy(target, backupPath, overwrite: true);
            backup = new InstallChange(backupPath, "kept", new FileInfo(backupPath).Length, FileBackupHash(backupPath));
        }

        // Write beside the target first, then move it into place in one step.
        string temporary = target + ".installing";

        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        byte[] written = File.ReadAllBytes(target);
        string writtenSha = Hash(written);

        if (writtenSha != sha)
        {
            throw new IOException($"the install wrote {written.Length} bytes with sha256 {writtenSha}, not the {bytes.Length} bytes it meant to write.");
        }

        var changes = new List<InstallChange>
        {
            new(target, existed ? "replaced" : "added", written.Length, writtenSha),
        };

        if (backup is not null)
        {
            changes.Add(backup);
        }

        return new InstallReport(
            System.IO.Path.GetFullPath(gameFolder),
            System.IO.Path.GetDirectoryName(target)!,
            name,
            target,
            written.Length,
            writtenSha,
            rooms,
            false,
            backup,
            changes,
            List(System.IO.Path.GetDirectoryName(target)!));
    }

    /// <summary>The <c>.cvr</c> files the game can see, in the order the folder gives them.</summary>
    public static IReadOnlyList<MapsFile> List(string mapsFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapsFolder);

        if (!Directory.Exists(mapsFolder))
        {
            return Array.Empty<MapsFile>();
        }

        return Directory
            .EnumerateFiles(mapsFolder, "*.cvr")
            .Select(path => new FileInfo(path))
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Select(file => new MapsFile(file.Name, file.Length, file.LastWriteTime))
            .ToArray();
    }

    /// <summary>A name is a file name, not a path, and it ends in <c>.cvr</c>.</summary>
    public static string CheckName(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        string name = fileName.Trim();

        if (name.IndexOfAny(Separators) >= 0 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"'{fileName}' is a path, not a file name. Name the file alone, for example MAP_000.cvr.", nameof(fileName));
        }

        if (!name.EndsWith(".cvr", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{fileName}' does not end in .cvr, so the game will not read it.", nameof(fileName));
        }

        if (name.Length <= 4 || name[..^4].Trim().Length == 0)
        {
            throw new ArgumentException("the file name needs a name before .cvr.", nameof(fileName));
        }

        return name;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string FileBackupHash(string path) => Hash(File.ReadAllBytes(path));
}
