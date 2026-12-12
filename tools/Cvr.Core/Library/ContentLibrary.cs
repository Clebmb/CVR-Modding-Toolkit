using System.Text;
using System.Text.Json;

namespace Cvr.Core.Library;

/// <summary>The three shelves a person keeps their own work on.</summary>
public enum LibraryKind
{
    /// <summary>Content packs: a folder with a <c>mod.json</c>, or a packed <c>.cvrmod</c>.</summary>
    Packs,

    /// <summary>Textures and art: one image file each.</summary>
    Textures,

    /// <summary>Scripts: hook mod sources, a <c>.cs</c> file, or any script file.</summary>
    Scripts,
}

/// <summary>One file inside a library item.</summary>
public sealed record LibraryFile(string Name, long Bytes);

/// <summary>One thing on a shelf.</summary>
public sealed record LibraryItem(string Name, string Path, long Bytes, int Files, DateTimeOffset Modified, string Note)
{
    /// <summary>One line for the terminal.</summary>
    public string Describe() => $"{Name,-28} {Files,3} file(s) {Bytes,9} bytes  {Note}";
}

/// <summary>One shelf, with every item on it.</summary>
public sealed record LibraryList(LibraryKind Kind, string Root, IReadOnlyList<LibraryItem> Items, long Bytes, int Files);

/// <summary>One thing on a shelf, opened: its files and, when it has one, its <c>mod.json</c>.</summary>
public sealed record LibraryItemReport(LibraryKind Kind, LibraryItem Item, IReadOnlyList<LibraryFile> Files, string? Text, string TextName);

/// <summary>What an add did.</summary>
public sealed record LibraryAddResult(LibraryItem Item, string From, string Summary);

/// <summary>What a remove did, and where the copy went.</summary>
public sealed record LibraryRemoveResult(string Name, string KeptAt, string Summary);

/// <summary>A shelf cannot do what was asked, for a reason a person can act on.</summary>
public sealed class LibraryException(string message) : Exception(message);

/// <summary>
/// The person's own content, kept apart from the map editor: content packs, textures
/// and art, and scripts. Each shelf is a folder the toolkit owns. Add copies a file or
/// a folder in, remove moves it to a <c>.removed</c> folder so it can come back, and
/// neither touches the game folder.
/// </summary>
public static class ContentLibrary
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private static readonly string[] Textures = [".png", ".bmp", ".jpg", ".jpeg", ".gif", ".webp"];
    private static readonly string[] Scripts = [".cs", ".js", ".lua", ".luau", ".json", ".dll", ".md", ".txt", ".shader"];
    private static readonly string[] Packs = [".cvrmod", ".zip"];

    /// <summary>The folder the three shelves live in, given the toolkit's state folder.</summary>
    public static string RootOf(string stateFolder) => Path.Combine(Path.GetFullPath(stateFolder), "content");

    /// <summary>The word for a kind, as the page and the terminal show it.</summary>
    public static string Word(LibraryKind kind) => kind switch
    {
        LibraryKind.Packs => "packs",
        LibraryKind.Textures => "textures",
        _ => "scripts",
    };

    /// <summary>Read the word back. A word this build does not know is refused by name.</summary>
    public static LibraryKind Parse(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "packs" or "pack" => LibraryKind.Packs,
        "textures" or "texture" or "art" => LibraryKind.Textures,
        "scripts" or "script" => LibraryKind.Scripts,
        null or "" => throw new LibraryException("name a shelf: packs, textures or scripts."),
        _ => throw new LibraryException($"'{word}' is not a shelf. This build has packs, textures and scripts."),
    };

    /// <summary>Every item on one shelf.</summary>
    public static LibraryList List(string root, LibraryKind kind)
    {
        string folder = FolderOf(root, kind);
        var items = new List<LibraryItem>();

        if (Directory.Exists(folder))
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(path);

                if (name.StartsWith('.') || !IsKind(kind, path)) continue;

                items.Add(Read(kind, path));
            }
        }

        return new LibraryList(kind, folder, items, items.Sum(item => item.Bytes), items.Sum(item => item.Files));
    }

    /// <summary>Open one item: its files, and its <c>mod.json</c> when it has one.</summary>
    public static LibraryItemReport Inspect(string root, LibraryKind kind, string name)
    {
        string path = Find(root, kind, name);
        var files = new List<LibraryFile>();
        string? text = null;
        string textName = string.Empty;

        if (File.Exists(path))
        {
            files.Add(new LibraryFile(Path.GetFileName(path), new FileInfo(path).Length));
        }
        else
        {
            foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                files.Add(new LibraryFile(Path.GetRelativePath(path, file).Replace('\\', '/'), new FileInfo(file).Length));
            }

            foreach (string candidate in new[] { "mod.json", "pack.json" })
            {
                string record = Path.Combine(path, candidate);

                if (!File.Exists(record)) continue;

                text = File.ReadAllText(record);
                textName = candidate;
                break;
            }
        }

        return new LibraryItemReport(kind, Read(kind, path), files, text, textName);
    }

    /// <summary>Copy a file or a folder onto a shelf. A name already there is refused.</summary>
    public static LibraryAddResult Add(string root, LibraryKind kind, string source)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new LibraryException("a path is needed.");

        string from = Path.GetFullPath(source);
        string folder = FolderOf(root, kind);
        bool isFolder = Directory.Exists(from);

        if (!isFolder && !File.Exists(from))
        {
            throw new LibraryException($"there is nothing at '{from}'.");
        }

        string name = Path.GetFileName(from.TrimEnd('\\', '/'));

        if (isFolder && kind == LibraryKind.Packs && !File.Exists(Path.Combine(from, "mod.json")))
        {
            throw new LibraryException($"'{name}' has no mod.json, so it is not a content pack. A pack needs a mod.json at its top.");
        }

        if (!isFolder && !Matches(kind, name))
        {
            throw new LibraryException($"'{name}' is not a {Word(kind)} item. This shelf takes {string.Join(", ", Wanted(kind))}.");
        }

        if (kind == LibraryKind.Packs && !isFolder && name.StartsWith("mod.json", StringComparison.OrdinalIgnoreCase))
        {
            throw new LibraryException("a mod.json on its own is not a pack. Add the folder that holds it.");
        }

        string target = Path.Combine(folder, name);

        if (Directory.Exists(target) || File.Exists(target))
        {
            throw new LibraryException($"{Word(kind)} already holds '{name}'. Remove it first, or add the copy under another name.");
        }

        Directory.CreateDirectory(folder);

        if (isFolder)
        {
            CopyFolder(from, target);
        }
        else
        {
            File.Copy(from, target);
        }

        LibraryItem item = Read(kind, target);

        return new LibraryAddResult(item, from, $"added {name} to {Word(kind)}: {item.Files} file(s), {item.Bytes} bytes.");
    }

    /// <summary>Take one item off a shelf. The copy is kept in <c>.removed</c>, so nothing is lost.</summary>
    public static LibraryRemoveResult Remove(string root, LibraryKind kind, string name)
    {
        string path = Find(root, kind, name);
        string gone = Path.Combine(FolderOf(root, kind), ".removed");
        Directory.CreateDirectory(gone);

        string kept = Path.Combine(gone, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Path.GetFileName(path)}");

        if (File.Exists(path))
        {
            File.Move(path, kept);
        }
        else
        {
            Directory.Move(path, kept);
        }

        return new LibraryRemoveResult(Path.GetFileName(path), kept, $"removed {Path.GetFileName(path)} from {Word(kind)}; the copy is in {kept}.");
    }

    /// <summary>The folder of one shelf, made when it is not there.</summary>
    private static string FolderOf(string root, LibraryKind kind)
    {
        if (string.IsNullOrWhiteSpace(root)) throw new LibraryException("a shelf has no home yet.");

        return Path.Combine(Path.GetFullPath(root), Word(kind));
    }

    /// <summary>The one thing on a shelf with this name, or a plain reason why it is not there.</summary>
    private static string Find(string root, LibraryKind kind, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new LibraryException("name the thing to open.");

        string clean = name.Trim();
        string folder = FolderOf(root, kind);

        if (clean.Contains('/') || clean.Contains('\\') || clean.Contains("..", StringComparison.Ordinal))
        {
            throw new LibraryException($"'{name}' is not a name on this shelf.");
        }

        string path = Path.Combine(folder, clean);

        if (Directory.Exists(path) || File.Exists(path)) return path;

        throw new LibraryException($"{Word(kind)} holds no '{clean}'.");
    }

    /// <summary>One item, measured.</summary>
    private static LibraryItem Read(LibraryKind kind, string path)
    {
        if (File.Exists(path))
        {
            var info = new FileInfo(path);

            return new LibraryItem(info.Name, path, info.Length, 1, info.LastWriteTime, Note(kind, path, info.Length));
        }

        string[] files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
        long bytes = files.Sum(file => new FileInfo(file).Length);

        return new LibraryItem(Path.GetFileName(path), path, bytes, files.Length, Directory.GetLastWriteTime(path), Note(kind, path, bytes));
    }

    /// <summary>A short note: what a thing is, in a few words.</summary>
    private static string Note(LibraryKind kind, string path, long bytes)
    {
        if (File.Exists(path))
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();

            if (kind == LibraryKind.Textures && extension == ".png")
            {
                try
                {
                    (int width, int height) = PngSize(path);

                    return $"{width}×{height} png";
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    // A file that will not read is still listed; its note says what it is by name only.
                }
            }

            return kind switch
            {
                LibraryKind.Textures => $"{extension.TrimStart('.')} image",
                LibraryKind.Packs => $"packed {extension.TrimStart('.')}",
                _ => $"{extension.TrimStart('.')} script",
            };
        }

        string record = Path.Combine(path, "mod.json");

        if (File.Exists(record))
        {
            try
            {
                using FileStream stream = File.OpenRead(record);
                JsonElement json = JsonDocument.Parse(stream).RootElement;
                string name = json.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? string.Empty : string.Empty;
                string version = json.TryGetProperty("version", out JsonElement v) ? v.GetString() ?? string.Empty : string.Empty;

                return string.IsNullOrWhiteSpace(version) ? $"pack {name}".Trim() : $"pack {name} {version}";
            }
            catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
            {
                return "pack, mod.json will not read";
            }
        }

        return kind == LibraryKind.Scripts ? "script folder" : "folder";
    }

    /// <summary>True when the name fits the shelf.</summary>
    private static bool IsKind(LibraryKind kind, string path)
    {
        if (Directory.Exists(path)) return true;
        if (kind == LibraryKind.Packs && Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)) return false;

        return Matches(kind, Path.GetFileName(path));
    }

    private static bool Matches(LibraryKind kind, string name) => kind switch
    {
        LibraryKind.Packs => Packs.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase),
        LibraryKind.Textures => Textures.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase),
        _ => Scripts.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase),
    };

    private static string[] Wanted(LibraryKind kind) => kind switch
    {
        LibraryKind.Packs => Packs,
        LibraryKind.Textures => Textures,
        _ => Scripts,
    };

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>The width and height of a png, from its own header. There is no image library here.</summary>
    private static (int Width, int Height) PngSize(string path)
    {
        byte[] header = new byte[24];

        using (FileStream stream = File.OpenRead(path))
        {
            if (stream.Read(header, 0, header.Length) != header.Length)
            {
                throw new InvalidDataException("the file is too short to be a png.");
            }
        }

        byte[] signature = [137, 80, 78, 71, 13, 10, 26, 10];

        if (!header.Take(8).SequenceEqual(signature))
        {
            throw new InvalidDataException("the file is not a png.");
        }

        int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];

        return (width, height);
    }
}
