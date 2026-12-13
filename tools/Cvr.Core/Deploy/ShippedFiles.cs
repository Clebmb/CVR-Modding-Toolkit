namespace Cvr.Core.Deploy;

/// <summary>One file the game ships, and whether it is a cooked package or a stored file.</summary>
public sealed record ShippedFile(string Path, string Kind, bool Cooked)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Describe() => $"{Path} ({Kind}, {(Cooked ? "cooked" : "stored")})";
}

/// <summary>What a shipped build holds, split by what a pak can override.</summary>
public sealed record ShippedInventory(
    string InstallFolder,
    IReadOnlyList<ShippedFile> Files,
    IReadOnlyDictionary<string, int> ByKind)
{
    /// <summary>The stored files: the only ones a pak can override.</summary>
    public IReadOnlyList<ShippedFile> Stored => Files.Where(file => !file.Cooked).ToArray();

    /// <summary>The cooked packages, which a pak cannot supply without a cook.</summary>
    public IReadOnlyList<ShippedFile> Cooked => Files.Where(file => file.Cooked).ToArray();

    /// <summary>How many stored files have one extension, for example <c>png</c>.</summary>
    public int StoredWith(string extension) => Stored.Count(file => file.Kind == extension);

    /// <summary>One sentence that says what can be overridden and what cannot.</summary>
    public string Summary()
    {
        int stored = Stored.Count;
        string kinds = string.Join(", ", ByKind.Where(pair => pair.Value > 0).OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}"));

        return $"{Files.Count} files are listed: {stored} stored and {Cooked.Count} cooked packages. " +
            $"The stored ones are {kinds}. A pak can override a stored file and nothing else.";
    }
}

/// <summary>
/// The shipped build's own file lists. The game ships <c>Manifest_UFSFiles_Win64.txt</c> beside
/// its folder, and every line names one file it loads. A package extension is cooked; every
/// other extension is a file the game stores as it is, which is the only kind a pak can replace.
/// </summary>
public static class ShippedFiles
{
    /// <summary>The manifest's name, beside the game folder.</summary>
    public const string ManifestName = "Manifest_UFSFiles_Win64.txt";

    private static readonly HashSet<string> PackageKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "uasset", "uexp", "umap", "ubulk",
    };

    /// <summary>Read the manifest of one install folder.</summary>
    public static ShippedInventory Scan(string installFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);

        string root = System.IO.Path.GetFullPath(installFolder);
        string manifest = System.IO.Path.Combine(root, ManifestName);

        if (!File.Exists(manifest))
        {
            throw new FileNotFoundException(
                $"there is no {ManifestName} at '{root}', so nothing was read. Give the folder that holds the game's own folder, for example C:\\Games\\CVR.",
                manifest);
        }

        var files = new List<ShippedFile>();
        var kinds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in File.ReadLines(manifest))
        {
            int tab = line.IndexOf('\t');
            string path = (tab < 0 ? line : line[..tab]).Trim();

            if (path.Length == 0)
            {
                continue;
            }

            string kind = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            bool cooked = PackageKinds.Contains(kind);

            files.Add(new ShippedFile(path, kind, cooked));

            kinds[kind] = kinds.TryGetValue(kind, out int count) ? count + 1 : 1;
        }

        return new ShippedInventory(root, files, kinds);
    }
}
