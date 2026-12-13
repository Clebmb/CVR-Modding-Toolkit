namespace Cvr.Core.Deploy;

using System.Security.Cryptography;

/// <summary>One pack this build put in the game's <c>Content/Paks</c> folder.</summary>
public sealed record InstalledPak(
    string Name,
    string Path,
    long Bytes,
    DateTime ModifiedUtc,
    string Sha256,
    bool Readable,
    int Version,
    int Entries,
    string MountPoint)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() => Readable
        ? $"{Name}: a pak of version {Version}, {Entries} file(s), {Bytes} bytes, changed {ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm}."
        : $"{Name}: {Bytes} bytes, changed {ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm}. The file does not read as a pak this build can open.";
}

/// <summary>One list of the packs this build wrote into the game's <c>Content/Paks</c> folder.</summary>
public sealed record InstalledPaksReport(
    string GameFolder,
    string PaksFolder,
    int Files,
    long Bytes,
    IReadOnlyList<InstalledPak> Packs)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() => Packs.Count == 0
        ? $"Content/Paks holds {Files} file(s), and none of them is a pack this toolkit wrote. There is nothing here to remove."
        : $"Content/Paks holds {Files} file(s), and {Packs.Count} of them came from this toolkit: {Bytes} bytes in all. " +
          $"The other {Files - Packs.Count} file(s) are the game's own, and a remove never touches them.";
}

/// <summary>
/// The one list of what this build installed, and the one remove. A list is a read of
/// <c>Content/Paks</c>: it names only the files that carry this build's name, so a file of
/// the game's own is shown as a count and never as a mod. A remove calls the same undo the
/// install already has, so a name this build did not write is refused there too.
/// </summary>
public static class InstalledPaks
{
    /// <summary>Every pack this build wrote into <c>Content/Paks</c>, newest name first.</summary>
    public static InstalledPaksReport List(string gameFolder)
    {
        string folder = PakInstall.PaksFolder(gameFolder);
        string[] files = Directory.GetFiles(folder);
        var packs = new List<InstalledPak>();

        foreach (string file in files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            string name = System.IO.Path.GetFileName(file);

            if (!name.StartsWith(PakInstall.Prefix, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(PakInstall.Suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            byte[] bytes = File.ReadAllBytes(file);
            var info = new FileInfo(file);
            int version = 0;
            int entries = 0;
            string mount = string.Empty;
            bool readable = true;

            try
            {
                PakReport pak = PakFile.Read(file);
                version = pak.Version;
                entries = pak.Entries.Count;
                mount = pak.MountPoint;
            }
            catch (Exception error) when (error is InvalidDataException or IOException or NotSupportedException)
            {
                readable = false;
            }

            packs.Add(new InstalledPak(
                name, file, bytes.Length, info.LastWriteTimeUtc, Hash(bytes), readable, version, entries, mount));
        }

        return new InstalledPaksReport(
            System.IO.Path.GetFullPath(gameFolder),
            folder,
            files.Length,
            packs.Sum(pack => pack.Bytes),
            packs);
    }

    /// <summary>Take away one pack this build wrote, and nothing else.</summary>
    public static PakUndoReport Remove(string gameFolder, string name) => PakInstall.Undo(gameFolder, name);

    /// <summary>The one command that puts a removed pack back.</summary>
    public static string Undo(string gameFolder) =>
        $"To put a pack back, install that same .pak again: cvr paks install <its .pak> --game {System.IO.Path.GetFullPath(gameFolder)}";

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
