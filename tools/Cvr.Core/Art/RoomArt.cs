using System.Diagnostics;
using Cvr.Core.Rooms;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Art;

/// <summary>One art layer of a room: a tile map asset, and whether its image could be read.</summary>
public sealed record RoomArtLayer(
    string Name,
    string Source,
    string Path,
    string Status,
    string Reason,
    int Width,
    int Height,
    int Bytes,
    string? Image,
    int WorldWidth = 0,
    int WorldHeight = 0)
{
    /// <summary>Ready, or missing, or no source PNG in the package.</summary>
    public bool Ready => Status == "ready";

    /// <summary>One line for the page.</summary>
    public string Describe() => Ready
        ? $"{Name}: {Width} × {Height}, {Bytes} bytes"
        : $"{Name}: cannot show — {Reason}";
}

/// <summary>Everything the view needs about one room: its art layers and its actors.</summary>
public sealed record RoomArtReport(
    string Room,
    string Path,
    IReadOnlyList<RoomArtLayer> Layers,
    IReadOnlyList<RoomActor> Actors,
    IReadOnlyList<ActorSprite> Sprites,
    int Milliseconds)
{
    /// <summary>True when at least one layer has an image.</summary>
    public bool HasArt => Layers.Any(layer => layer.Ready);

    /// <summary>True when at least one actor class has a real image.</summary>
    public bool HasSprites => Sprites.Any(sprite => sprite.Ready);
}

/// <summary>
/// The art a room uses. A room level imports its background and foreground tile
/// maps by package path, <c>/Game/Level/DAC/DAC_000_BG1</c>. The editor kept the
/// artist's PNG inside each texture package, so the layer image is cut out of
/// the package, not decoded from cooked pixels.
/// </summary>
public static class RoomArt
{
    /// <summary>Read the art layers and the actors of one room. The game folder is only read.</summary>
    public static RoomArtReport Read(string room, string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string path = RoomPackage.PathOf(gameFolder, room);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"no room package at {path}", path);
        }

        var watch = Stopwatch.StartNew();
        // The package reader keeps the map file open, and the actor reader opens
        // the same file a moment later. A copy in the temp folder keeps the two
        // apart and leaves the game's file untouched.
        string copy = CopyOf(path);

        UAsset asset = new(copy, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        var layers = new List<RoomArtLayer>();
        string prefix = RoomOf(path) + "_";

        foreach (Import import in asset.Imports)
        {
            string? package = import.ObjectName?.ToString();

            if (package is null || import.ClassName?.ToString() != "Package" || !package.StartsWith("/Game/Level/", StringComparison.Ordinal))
            {
                continue;
            }

            int slash = package.LastIndexOf('/');
            string name = package[(slash + 1)..];

            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            layers.Add(ReadLayer(name[prefix.Length..], package, gameFolder));
        }

        RoomActorReport actors = RoomPackage.Read(room, path);

        // One image per class, found through the class package and its sprite.
        var sprites = new List<ActorSprite>();

        foreach (string actorClass in actors.Actors.Select(actor => actor.Class).Distinct(StringComparer.Ordinal))
        {
            sprites.Add(SpriteArt.Resolve(copy, actorClass, gameFolder));
        }

        watch.Stop();

        return new RoomArtReport(
            room,
            path,
            layers.OrderBy(layer => layer.Name, StringComparer.Ordinal).ToArray(),
            actors.Actors,
            sprites.OrderBy(sprite => sprite.Class, StringComparer.Ordinal).ToArray(),
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Cut the PNG out of one layer package and say what it is.</summary>
    private static RoomArtLayer ReadLayer(string name, string package, string gameFolder)
    {
        string relative = package["/Game/".Length..];
        string asset = System.IO.Path.Combine(gameFolder, "Content", relative.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".uasset");

        if (!File.Exists(asset))
        {
            return new RoomArtLayer(name, package, asset, "missing", $"the game has no asset at Content/{relative}.uasset", 0, 0, 0, null);
        }

        TileMapSize size;

        try
        {
            // Measured from a copy, so the compose step below opens the layer once.
            size = TileMapArt.Measure(CopyOf(asset));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            return new RoomArtLayer(name, package, asset, "unreadable", error.Message, 0, 0, 0, null);
        }

        try
        {
            // A layer is a tile map: its tiles come from one sheet, and that sheet is
            // the PNG the editor kept in the texture package.
            TileArt art = TileMapArt.Compose(asset, gameFolder);

            return new RoomArtLayer(
                name,
                package,
                asset,
                "ready",
                $"tiles from {art.TileSet}, sheet {art.SheetWidth} × {art.SheetHeight}",
                art.Width,
                art.Height,
                art.Png.Length,
                Convert.ToBase64String(art.Png),
                size.WorldWidth,
                size.WorldHeight);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            return new RoomArtLayer(name, package, asset, "no-image", error.Message, 0, 0, 0, null, size.WorldWidth, size.WorldHeight);
        }
    }

    /// <summary>A copy of one package in the temp folder, for a reader that keeps its file open.</summary>
    private static string CopyOf(string path)
    {
        string copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-room-art", Guid.NewGuid().ToString("n") + System.IO.Path.GetExtension(path));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(copy)!);
        File.Copy(path, copy, overwrite: true);

        return copy;
    }

    /// <summary>The room name from the package file name, so <c>DAC_000.umap</c> gives <c>DAC_000</c>.</summary>
    private static string RoomOf(string path) => System.IO.Path.GetFileNameWithoutExtension(path);
}
