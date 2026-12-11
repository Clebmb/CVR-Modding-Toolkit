using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cvr.Core.Content;

/// <summary>
/// Reads a game folder and produces a <see cref="ContentIndex"/>. It uses file
/// names only and never opens a package, so a folder with ten thousand packages
/// is a few directory listings, not ten thousand package reads.
///
/// A room package is <c>Content/Level/&lt;ARE&gt;/&lt;ARE&gt;_&lt;nnn&gt;.umap</c>. The
/// one <c>Transition.umap</c> serves every transition room. Any other level
/// package is listed as one that no room uses.
/// </summary>
public static class ContentIndexBuilder
{
    private static readonly string[] IndexedFolders =
    {
        "Content/Level",
        "Content/DataTable",
        "Content/System/Struct",
        "Content/Sound",
    };

    public static ContentIndex Build(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = Path.GetFullPath(gameFolder);
        string level = Path.Combine(root, "Content", "Level");

        if (!Directory.Exists(level))
        {
            throw new DirectoryNotFoundException($"'{root}' is not a game folder: it has no Content/Level folder.");
        }

        var rooms = new List<IndexedRoom>();
        var unused = new List<string>();
        var areas = new List<AreaIndex>();

        foreach (string folder in System.IO.Directory.EnumerateDirectories(level).OrderBy(path => path, StringComparer.Ordinal))
        {
            string code = Path.GetFileName(folder);
            var packages = MapsIn(folder).OrderBy(path => path, StringComparer.Ordinal).ToList();
            int count = 0;

            foreach (string package in packages)
            {
                string name = Path.GetFileNameWithoutExtension(package);

                if (!IsRoomPackage(code, name))
                {
                    unused.Add(Relative(root, package));
                    continue;
                }

                rooms.Add(new IndexedRoom(name, code, Relative(root, package)));
                count++;
            }

            if (count > 0) areas.Add(new AreaIndex(code, count));
        }

        // Level packages that sit right in Content/Level, not in an area folder.
        foreach (string package in MapsAtRoot(level).OrderBy(path => path, StringComparer.Ordinal))
        {
            unused.Add(Relative(root, package));
        }

        rooms.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        areas.Sort((left, right) => string.CompareOrdinal(left.Code, right.Code));
        unused.Sort(StringComparer.Ordinal);

        var dataTables = NamesIn(Path.Combine(root, "Content", "DataTable"), ".uasset");
        var structs = NamesIn(Path.Combine(root, "Content", "System", "Struct"), ".uasset");
        var music = NamesIn(Path.Combine(root, "Content", "Sound", "Music"), ".uasset");
        int sounds = CountIn(Path.Combine(root, "Content", "Sound"), ".uasset");

        var assets = new List<AssetKind>
        {
            new("map", rooms.Count + unused.Count),
            new("dataTable", dataTables.Count),
            new("struct", structs.Count),
            new("sound", sounds),
        };

        return new ContentIndex(
            root,
            ReadBuildStamp(root),
            ReadEngineVersion(root),
            Fingerprint(root),
            areas,
            rooms,
            unused,
            dataTables,
            structs,
            music,
            assets);
    }

    /// <summary>
    /// A hash of what the folder holds: file counts, total bytes and the newest
    /// write time in each indexed folder, plus the build stamp file. Any added,
    /// removed or replaced package changes it, so the cache is rebuilt.
    /// </summary>
    public static string Fingerprint(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = Path.GetFullPath(gameFolder);
        var text = new StringBuilder();
        text.Append(root).Append('|');

        foreach (string folder in IndexedFolders)
        {
            string path = Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar));
            long count = 0, bytes = 0, newest = 0;

            if (Directory.Exists(path))
            {
                foreach (FileInfo file in new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    count++;
                    bytes += file.Length;
                    long ticks = file.LastWriteTimeUtc.Ticks;
                    if (ticks > newest) newest = ticks;
                }
            }

            text.Append(folder).Append(':').Append(count).Append(':').Append(bytes).Append(':').Append(newest).Append('|');
        }

        string config = Path.Combine(root, "Config", "DefaultGame.ini");
        text.Append("Config:DefaultGame.ini:").Append(File.Exists(config) ? File.GetLastWriteTimeUtc(config).Ticks : 0);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }

    /// <summary><c>ProjectVersion</c> from <c>Config/DefaultGame.ini</c>.</summary>
    public static string ReadBuildStamp(string gameFolder)
    {
        string config = Path.Combine(Path.GetFullPath(gameFolder), "Config", "DefaultGame.ini");
        if (!File.Exists(config)) return "unknown";

        foreach (string line in File.ReadLines(config))
        {
            string trimmed = line.Trim();
            const string prefix = "ProjectVersion=";

            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string value = trimmed[prefix.Length..].Trim();
                if (value.Length > 0) return value;
            }
        }

        return "unknown";
    }

    private static string ReadEngineVersion(string gameFolder)
    {
        string root = Path.GetFullPath(gameFolder);

        foreach (string project in Directory.EnumerateFiles(root, "*.uproject", SearchOption.TopDirectoryOnly))
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(project));

                if (document.RootElement.TryGetProperty("EngineAssociation", out JsonElement engine) && engine.ValueKind == JsonValueKind.String)
                {
                    return engine.GetString() ?? "unknown";
                }
            }
            catch (JsonException)
            {
                return "unknown";
            }
        }

        return "unknown";
    }

    /// <summary>A room package is the area code, an underscore, and three digits.</summary>
    private static bool IsRoomPackage(string area, string name)
    {
        if (string.Equals(area, AreaRegistry.Transition, StringComparison.Ordinal))
        {
            return string.Equals(name, AreaRegistry.Transition, StringComparison.Ordinal);
        }

        if (name.Length != area.Length + 4) return false;
        if (!name.StartsWith(area + "_", StringComparison.Ordinal)) return false;

        for (int index = area.Length + 1; index < name.Length; index++)
        {
            if (!char.IsAsciiDigit(name[index])) return false;
        }

        return true;
    }

    private static IEnumerable<string> MapsAtRoot(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.umap", SearchOption.TopDirectoryOnly)
            : Array.Empty<string>();

    private static IEnumerable<string> MapsIn(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.umap", SearchOption.AllDirectories)
            : Array.Empty<string>();

    private static List<string> NamesIn(string folder, string extension) =>
        Counted(folder, extension).Select(path => Path.GetFileNameWithoutExtension(path)).OrderBy(name => name, StringComparer.Ordinal).ToList();

    private static int CountIn(string folder, string extension) => Counted(folder, extension).Count();

    private static IEnumerable<string> Counted(string folder, string extension) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + extension, SearchOption.AllDirectories) : Array.Empty<string>();

    private static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');
}
