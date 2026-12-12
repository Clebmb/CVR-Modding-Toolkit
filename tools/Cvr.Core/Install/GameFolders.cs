namespace Cvr.Core.Install;

/// <summary>
/// One folder the toolkit can open, with the name a person should see. The kind
/// matters: the shipped build is the folder the game reads while it runs, and the
/// source project is the folder the editor saves into.
/// </summary>
public sealed record GameFolderInfo(
    string Path,
    string Name,
    string Kind,
    bool IsGame,
    string Why,
    int Layouts,
    IReadOnlyList<string> LayoutNames)
{
    /// <summary>One line: what this folder is, and what it holds.</summary>
    public string Describe() => IsGame
        ? $"{Name} — {Path} ({Layouts} layout(s))"
        : $"{Name} — {Path} ({Why})";

    /// <summary>True for the folder the game reads at run time, not the editor source.</summary>
    public bool IsShipped => Kind == "shipped";
}

/// <summary>
/// The folders this machine has. A shipped build holds an executable and its own
/// <c>Maps</c> folder; the source project holds <c>CVR.uproject</c>. Both can be
/// opened, but only one is the game a playtest runs.
/// </summary>
public static class GameFolders
{
    /// <summary>The environment variable that adds folders, separated by a semicolon.</summary>
    public const string Variable = "CVR_GAME_FOLDERS";

    /// <summary>Every known folder, in the order the page should list it: shipped first.</summary>
    public static IReadOnlyList<GameFolderInfo> Discover(string? extra = null)
    {
        var candidates = new List<string>();

        foreach (string item in (extra ?? Environment.GetEnvironmentVariable(Variable) ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            candidates.Add(item);
        }

        // The shipped build of this game on this machine, then the source project.
        candidates.Add(System.IO.Path.Combine(@"C:\", "Games", "CVR", "CVR"));
        candidates.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CVR"));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<GameFolderInfo>();

        foreach (string candidate in candidates)
        {
            string path;

            try
            {
                path = System.IO.Path.GetFullPath(candidate);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!seen.Add(path) || !Directory.Exists(path))
            {
                continue;
            }

            folders.Add(Describe(path));
        }

        return folders
            .OrderBy(folder => folder.IsShipped ? 0 : folder.Kind == "source" ? 1 : 2)
            .ThenBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>What one folder is, with its layouts when it has any.</summary>
    public static GameFolderInfo Describe(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        string path = System.IO.Path.GetFullPath(folder);
        string kind = KindOf(path);
        string name = kind switch
        {
            "shipped" => "Shipped build",
            "source" => "Source project",
            _ => "Game folder",
        };

        var check = GameInstall.CheckGameFolder(path);

        if (!check.IsGame)
        {
            return new GameFolderInfo(path, name, kind, false, check.Why, 0, Array.Empty<string>());
        }

        string[] layouts = System.IO.Directory
            .EnumerateFiles(check.MapsFolder, "*.cvr")
            .Select(System.IO.Path.GetFileName)
            .Where(name => name is not null)
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new GameFolderInfo(path, name, kind, true, string.Empty, layouts.Length, layouts);
    }

    /// <summary>
    /// <c>source</c> when the folder holds the Unreal project; <c>shipped</c> when it
    /// holds an executable, which is what a run of the game uses.
    /// </summary>
    public static string KindOf(string folder)
    {
        if (File.Exists(System.IO.Path.Combine(folder, "CVR.uproject")))
        {
            return "source";
        }

        try
        {
            if (Directory.EnumerateFiles(folder, "*.exe", SearchOption.TopDirectoryOnly).Any())
            {
                return "shipped";
            }

            string binaries = System.IO.Path.Combine(folder, "Binaries");

            if (Directory.Exists(binaries) && Directory.EnumerateFiles(binaries, "*.exe", SearchOption.AllDirectories).Any())
            {
                return "shipped";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A folder this build cannot read has no executable it can name.
        }

        return "unknown";
    }
}
