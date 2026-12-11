using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cvr.Core.Model;

namespace Cvr.Core.Content;

/// <summary>One area folder under <c>Content/Level</c> and how many room packages it holds.</summary>
public sealed record AreaIndex(string Code, int Rooms);

/// <summary>One room package: the file a room's level lives in.</summary>
/// <param name="Name">Room name, from the package file name.</param>
/// <param name="Area">Area folder it sits in.</param>
/// <param name="Package">Path from the game folder, with forward slashes.</param>
public sealed record IndexedRoom(string Name, string Area, string Package);

/// <summary>A kind of asset and how many the game folder has of it.</summary>
public sealed record AssetKind(string Kind, int Count);

/// <summary>
/// What the game folder holds, read from file names only: room packages, area
/// counts, data tables, structs and music. A layout room can then be matched to a
/// real package without opening any package. The document is sorted, so two runs
/// on the same folder give the same bytes.
/// </summary>
public sealed class ContentIndex
{
    public const string Format = "cvr-content-index";
    public const int FormatVersion = 1;

    /// <summary>Path of the single package that serves every transition room.</summary>
    public const string TransitionPackage = "Content/Level/Transition/Transition.umap";

    private readonly Dictionary<string, IndexedRoom> _byName;
    private readonly IndexedRoom? _transition;

    public ContentIndex(
        string gameFolder,
        string buildStamp,
        string engineVersion,
        string fingerprint,
        IReadOnlyList<AreaIndex> areas,
        IReadOnlyList<IndexedRoom> rooms,
        IReadOnlyList<string> unusedPackages,
        IReadOnlyList<string> dataTables,
        IReadOnlyList<string> structs,
        IReadOnlyList<string> music,
        IReadOnlyList<AssetKind> assets)
    {
        GameFolder = gameFolder;
        BuildStamp = buildStamp;
        EngineVersion = engineVersion;
        Fingerprint = fingerprint;
        Areas = areas;
        Rooms = rooms;
        UnusedPackages = unusedPackages;
        DataTables = dataTables;
        Structs = structs;
        Music = music;
        Assets = assets;

        _byName = rooms
            .Where(room => !string.Equals(room.Area, AreaRegistry.Transition, StringComparison.Ordinal))
            .ToDictionary(room => room.Name, StringComparer.Ordinal);

        _transition = rooms.FirstOrDefault(room => string.Equals(room.Area, AreaRegistry.Transition, StringComparison.Ordinal));
    }

    public string GameFolder { get; }

    /// <summary><c>ProjectVersion</c> from <c>Config/DefaultGame.ini</c>, or <c>unknown</c>.</summary>
    public string BuildStamp { get; }

    /// <summary><c>EngineAssociation</c> from the <c>.uproject</c>, or <c>unknown</c>.</summary>
    public string EngineVersion { get; }

    /// <summary>Hash of the folder's shape; the cache is thrown away when it changes.</summary>
    public string Fingerprint { get; }

    /// <summary>Area folders with at least one room package, sorted by code.</summary>
    public IReadOnlyList<AreaIndex> Areas { get; }

    /// <summary>Room packages, sorted by name.</summary>
    public IReadOnlyList<IndexedRoom> Rooms { get; }

    /// <summary>Level packages that are not rooms, for example <c>Title</c>.</summary>
    public IReadOnlyList<string> UnusedPackages { get; }

    public IReadOnlyList<string> DataTables { get; }

    public IReadOnlyList<string> Structs { get; }

    /// <summary>Music assets, the names a room's music id can use.</summary>
    public IReadOnlyList<string> Music { get; }

    public IReadOnlyList<AssetKind> Assets { get; }

    /// <summary>Every level package under <c>Content/Level</c>, rooms and other levels together.</summary>
    public int PackageCount => Rooms.Count + UnusedPackages.Count;

    public int AreaRooms(string code) => Areas.FirstOrDefault(area => string.Equals(area.Code, code, StringComparison.Ordinal))?.Rooms ?? 0;

    /// <summary>
    /// True when the game folder has a package for this room. Area rooms need a
    /// package with their own name; every transition room uses the one transition
    /// package the game ships.
    /// </summary>
    public bool HasPackageFor(RoomName room) => FindPackage(room) is not null;

    public IndexedRoom? FindPackage(RoomName room)
    {
        ArgumentNullException.ThrowIfNull(room);

        return room.Kind == RoomNameKind.Area
            ? _byName.GetValueOrDefault(room.Text)
            : _transition;
    }

    /// <summary>Where the package should be, whether it exists or not.</summary>
    public string PackagePathFor(RoomName room)
    {
        ArgumentNullException.ThrowIfNull(room);

        return FindPackage(room)?.Package
            ?? (room.Kind == RoomNameKind.Area ? $"Content/Level/{room.Area}/{room.Text}.umap" : TransitionPackage);
    }

    /// <summary>A short line for reports: build stamp and engine.</summary>
    public string Stamp => EngineVersion.Length > 0 && !string.Equals(EngineVersion, "unknown", StringComparison.Ordinal)
        ? $"{BuildStamp} (UE {EngineVersion})"
        : BuildStamp;

    public string ToJson()
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", Format);
            writer.WriteNumber("formatVersion", FormatVersion);
            writer.WriteString("gameFolder", GameFolder);
            writer.WriteString("buildStamp", BuildStamp);
            writer.WriteString("engineVersion", EngineVersion);
            writer.WriteString("fingerprint", Fingerprint);
            writer.WriteNumber("packageCount", PackageCount);

            writer.WriteStartArray("areas");
            foreach (AreaIndex area in Areas)
            {
                writer.WriteStartObject();
                writer.WriteString("code", area.Code);
                writer.WriteNumber("rooms", area.Rooms);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteStartArray("rooms");
            foreach (IndexedRoom room in Rooms)
            {
                writer.WriteStartObject();
                writer.WriteString("name", room.Name);
                writer.WriteString("area", room.Area);
                writer.WriteString("package", room.Package);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            WriteStrings(writer, "unusedPackages", UnusedPackages);
            WriteStrings(writer, "dataTables", DataTables);
            WriteStrings(writer, "structs", Structs);
            WriteStrings(writer, "music", Music);

            writer.WriteStartArray("assets");
            foreach (AssetKind asset in Assets)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", asset.Kind);
                writer.WriteNumber("count", asset.Count);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal);
        return text.EndsWith('\n') ? text : text + "\n";
    }

    public static ContentIndex Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return ReadText(File.ReadAllText(path), path);
    }

    public static ContentIndex ReadText(string json, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException error)
        {
            throw new FormatException($"'{sourceName}' is not a content index: {error.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"'{sourceName}': the document must be an object.");
            }

            string format = root.TryGetProperty("format", out JsonElement formatElement) ? formatElement.GetString() ?? string.Empty : string.Empty;

            if (!string.Equals(format, Format, StringComparison.Ordinal))
            {
                throw new FormatException($"'{sourceName}': format must be '{Format}', found '{format}'.");
            }

            int version = root.TryGetProperty("formatVersion", out JsonElement versionElement) && versionElement.TryGetInt32(out int number)
                ? number
                : 0;

            if (version != FormatVersion)
            {
                throw new FormatException($"'{sourceName}': formatVersion {version} is not supported; this build reads version {FormatVersion}.");
            }

            var areas = new List<AreaIndex>();
            foreach (JsonElement area in Array(root, "areas", sourceName))
            {
                areas.Add(new AreaIndex(
                    area.GetProperty("code").GetString() ?? string.Empty,
                    area.GetProperty("rooms").GetInt32()));
            }

            var rooms = new List<IndexedRoom>();
            foreach (JsonElement room in Array(root, "rooms", sourceName))
            {
                rooms.Add(new IndexedRoom(
                    room.GetProperty("name").GetString() ?? string.Empty,
                    room.GetProperty("area").GetString() ?? string.Empty,
                    room.GetProperty("package").GetString() ?? string.Empty));
            }

            var assets = new List<AssetKind>();
            foreach (JsonElement asset in Array(root, "assets", sourceName))
            {
                assets.Add(new AssetKind(asset.GetProperty("kind").GetString() ?? string.Empty, asset.GetProperty("count").GetInt32()));
            }

            return new ContentIndex(
                Text(root, "gameFolder"),
                Text(root, "buildStamp"),
                Text(root, "engineVersion"),
                Text(root, "fingerprint"),
                areas,
                rooms,
                Strings(root, "unusedPackages", sourceName),
                Strings(root, "dataTables", sourceName),
                Strings(root, "structs", sourceName),
                Strings(root, "music", sourceName),
                assets);
        }
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values) writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement element) ? element.GetString() ?? string.Empty : string.Empty;

    private static IEnumerable<JsonElement> Array(JsonElement root, string name, string sourceName)
    {
        if (!root.TryGetProperty(name, out JsonElement element) || element.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException($"'{sourceName}': '{name}' must be a list.");
        }

        return element.EnumerateArray();
    }

    private static IReadOnlyList<string> Strings(JsonElement root, string name, string sourceName) =>
        Array(root, name, sourceName)
            .Select(element => element.GetString() ?? string.Empty)
            .ToList();

    /// <summary>Short stable hash of a full path, used to name the cache file.</summary>
    public static string ShortHash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..16];
}
