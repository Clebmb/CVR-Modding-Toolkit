namespace Cvr.Core.Collision;

using Cvr.Core.Rooms;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

/// <summary>A collision file that cannot be read or written. The message is shown as it is.</summary>
public sealed class CollisionException : Exception
{
    public CollisionException(string message) : base(message) { }
}

/// <summary>One tile set a room's foreground points at, with the shapes it holds.</summary>
public sealed record CollisionSet(string Name, string Package, int WidthInTiles, int HeightInTiles, int TilesWithShapes, int Shapes);

/// <summary>One tile layer of a foreground tile map.</summary>
public sealed record CollisionLayer(string Name, bool Collides, int Cells, int Used, int CollisionCells, IReadOnlyList<string> Sets);

/// <summary>The collision of one room, read from its foreground tile map.</summary>
public sealed record CollisionReport(
    string Room,
    string Path,
    long Bytes,
    int MapWidth,
    int MapHeight,
    int TileWidth,
    int TileHeight,
    double Thickness,
    int CollisionCells,
    int Shapes,
    IReadOnlyList<CollisionSet> Sets,
    IReadOnlyList<CollisionLayer> Layers,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>What one written collision copy did.</summary>
public sealed record CollisionWriteResult(
    string Room,
    string Output,
    bool DryRun,
    bool Proved,
    double Thickness,
    long BytesBefore,
    long BytesAfter,
    string Summary);

/// <summary>
/// Reads the tile collision of a room and writes the thickness of its foreground
/// tile map in a copy.
/// </summary>
/// <remarks>
/// A room's foreground is a Paper2D tile map in a package beside the room, named
/// <c>&lt;room&gt;_FG</c>. The map holds its size, its thickness and one or more tile
/// layers; each cell names a tile set and a tile index. The collision is the tile
/// set's own per-tile data: a tile with shapes collides, and a cell that uses such a
/// tile is a colliding cell. The map's thickness scales those shapes.
/// </remarks>
public static class RoomCollision
{
    /// <summary>The package suffix of a room's foreground.</summary>
    public const string Suffix = "_FG";

    /// <summary>No tile: an index of -1, or every bit set.</summary>
    private const int Empty = -1;

    /// <summary>The sheet index of a cell is the low 30 bits; the top two are flip flags.</summary>
    private const int IndexMask = 0x3FFFFFFF;

    /// <summary>The lowest thickness this build writes.</summary>
    public const double MinThickness = 0.01;

    /// <summary>The highest thickness this build writes.</summary>
    public const double MaxThickness = 4096;

    /// <summary>The path of a room's foreground package.</summary>
    public static string PathOf(string gameFolder, string room)
    {
        string maps = System.IO.Path.GetDirectoryName(RoomPackage.PathOf(gameFolder, room)) ?? gameFolder;

        return System.IO.Path.Combine(maps, room + Suffix + ".uasset");
    }

    /// <summary>Read the collision of one room.</summary>
    public static CollisionReport Read(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        string path = PathOf(gameFolder, room);

        if (!File.Exists(path))
        {
            throw new CollisionException($"{room} has no foreground tile map: there is no file at '{path}', so nothing was read.");
        }

        return ReadAt(path, gameFolder, room);
    }

    /// <summary>Read a foreground copy by its own path, with the tile sets of the game folder.</summary>
    public static CollisionReport ReadFile(string path, string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new CollisionException($"there is no file at '{path}', so nothing was read.");
        }

        return ReadAt(path, gameFolder, room);
    }

    /// <summary>
    /// Set the thickness of a room's foreground tile map in a copy, then read the copy
    /// back: the thickness is the value asked for and every layer keeps its cells and
    /// its collision count. With <paramref name="dryRun"/> the copy is deleted.
    /// </summary>
    public static CollisionWriteResult SetThickness(string gameFolder, string room, double thickness, string output, bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        if (!double.IsFinite(thickness) || thickness < MinThickness || thickness > MaxThickness)
        {
            throw new CollisionException($"{thickness} is not a thickness this build writes; it writes {MinThickness} to {MaxThickness}.");
        }

        string path = PathOf(gameFolder, room);

        if (!File.Exists(path))
        {
            throw new CollisionException($"{room} has no foreground tile map: there is no file at '{path}', so nothing was written.");
        }

        if (string.Equals(System.IO.Path.GetFullPath(output), System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            throw new CollisionException("a copy is written beside the project, never over the game's own file.");
        }

        CollisionReport before = Read(gameFolder, room);
        UAsset map = Load(path);
        NormalExport mapExport = MapExport(map, path);
        FloatPropertyData property = mapExport.Data!.OfType<FloatPropertyData>()
            .FirstOrDefault(item => item.Name.ToString() == "CollisionThickness")
            ?? throw new CollisionException($"{room} states no CollisionThickness on its foreground tile map, so nothing was written.");

        property.Value = (float)thickness;

        string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output)) ?? throw new CollisionException($"'{output}' is not a file path");
        Directory.CreateDirectory(folder);

        try
        {
            map.Write(output);
        }
        catch (Exception error) when (error is not CollisionException)
        {
            throw new CollisionException($"{room}'s foreground tile map could not be written: {error.Message}");
        }

        try
        {
            CollisionReport after = ReadAt(output, gameFolder, room);

            if (Math.Abs(after.Thickness - thickness) > 0.001)
            {
                throw new CollisionException($"{room} reads back a thickness of {after.Thickness} instead of {thickness}, so nothing was written");
            }

            if (!SameLayers(before.Layers, after.Layers) || after.MapWidth != before.MapWidth || after.MapHeight != before.MapHeight
                || after.TileWidth != before.TileWidth || after.TileHeight != before.TileHeight || after.CollisionCells != before.CollisionCells)
            {
                throw new CollisionException($"{room} read back a different tile map, so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {room}'s foreground would take a thickness of {thickness:0.##} instead of {before.Thickness:0.##}; nothing was written"
                : $"{room}'s foreground now takes a thickness of {thickness:0.##} instead of {before.Thickness:0.##}";

            return new CollisionWriteResult(room, output, dryRun, true, thickness, before.Bytes, new FileInfo(output).Length, summary);
        }
        finally
        {
            if (dryRun && File.Exists(output)) File.Delete(output);
        }
    }

    /// <summary>Two layer lists hold the same names, flags, cells and tile sets, in the same order.</summary>
    private static bool SameLayers(IReadOnlyList<CollisionLayer> left, IReadOnlyList<CollisionLayer> right)
    {
        if (left.Count != right.Count) return false;

        for (int at = 0; at < left.Count; at++)
        {
            CollisionLayer one = left[at];
            CollisionLayer other = right[at];

            if (one.Name != other.Name || one.Collides != other.Collides || one.Cells != other.Cells
                || one.Used != other.Used || one.CollisionCells != other.CollisionCells
                || !one.Sets.SequenceEqual(other.Sets, StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The thickness of a room's foreground, or null when it has none this build reads.</summary>
    public static double? ThicknessOf(string gameFolder, string room)
    {
        string path = PathOf(gameFolder, room);

        if (!File.Exists(path)) return null;

        try
        {
            UAsset map = Load(path);

            return Number(MapExport(map, path), "CollisionThickness");
        }
        catch (Exception error) when (error is CollisionException or InvalidOperationException or IOException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static CollisionReport ReadAt(string path, string gameFolder, string room)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        UAsset map = Load(path);
        NormalExport mapExport = MapExport(map, path);

        int mapWidth = Int(mapExport, "MapWidth");
        int mapHeight = Int(mapExport, "MapHeight");
        int tileWidth = Int(mapExport, "TileWidth");
        int tileHeight = Int(mapExport, "TileHeight");
        double thickness = Number(mapExport, "CollisionThickness");

        var layers = new List<NormalExport>(Layers(map));

        // The tile sets come first: a cell collides only if its tile set gives that tile a shape.
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        var known = new Dictionary<string, (int Across, int Down, int WithShapes, int Shapes, HashSet<int> Collides)>(StringComparer.Ordinal);

        foreach (NormalExport layer in layers)
        {
            (int _, List<(string Set, int Tile)> layerCells) = Cells(map, layer);

            foreach ((string set, int _) in layerCells)
            {
                if (packages.ContainsKey(set)) continue;

                string? package = PackageOf(map, set);

                if (package is null) continue;

                packages[set] = package;
            }
        }

        foreach ((string set, string package) in packages)
        {
            string asset = AssetPath(package, gameFolder);

            if (!File.Exists(asset))
            {
                throw new CollisionException($"{room} uses the tile set {set}, and there is no file at '{asset}', so its collision was not read.");
            }

            known[set] = TileSetShapes(asset, set);
        }

        var sets = new List<CollisionSet>();
        var rebuilt = new List<CollisionLayer>();
        int collisionCells = 0;

        foreach ((string set, string package) in packages)
        {
            (int across, int down, int withShapes, int shapes, _) = known[set];
            sets.Add(new CollisionSet(set, package, across, down, withShapes, shapes));
        }

        foreach (NormalExport layer in layers)
        {
            (int used, List<(string Set, int Tile)> cells) = Cells(map, layer);
            int colliding = 0;
            var names = new List<string>();

            foreach ((string set, int tile) in cells)
            {
                if (!names.Contains(set)) names.Add(set);
                if (!known.TryGetValue(set, out (int Across, int Down, int WithShapes, int Shapes, HashSet<int> Collides) shape)) continue;
                if (!shape.Collides.Contains(tile)) continue;

                colliding++;
            }

            collisionCells += colliding;
            rebuilt.Add(new CollisionLayer(layer.ObjectName.ToString(), Bool(layer, "bLayerCollides"), Used(layer), used, colliding, names));
        }

        var notes = new List<string>
        {
            "A cell collides when its tile set gives that tile a collision shape. This build reads those shapes and writes the map's thickness only.",
            "The layer collision flags and the per-tile collision shapes are read, not written.",
        };

        NormalExport? body = map.Exports.OfType<NormalExport>().FirstOrDefault(export => export.GetExportClassType().ToString() == "BodySetup");

        if (body?.Data is not null)
        {
            StructPropertyData? geometry = body.Data.OfType<StructPropertyData>().FirstOrDefault(property => property.Name.ToString() == "AggGeom");
            int box = geometry?.Value?.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "BoxElems")?.Value.Length ?? 0;
            int convex = geometry?.Value?.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "ConvexElems")?.Value.Length ?? 0;
            notes.Add($"The map's body setup holds {box} box element(s) and {convex} convex element(s), with a trace flag of {Byte(body, "CollisionTraceFlag")}; this build reads them and writes nothing there.");
        }

        watch.Stop();

        return new CollisionReport(
            room,
            path,
            new FileInfo(path).Length,
            mapWidth,
            mapHeight,
            tileWidth,
            tileHeight,
            thickness,
            collisionCells,
            known.Values.Sum(item => item.Shapes),
            sets,
            rebuilt,
            notes,
            (int)watch.ElapsedMilliseconds);
    }

    private static UAsset Load(string path)
    {
        try
        {
            return new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error)
        {
            throw new CollisionException($"'{System.IO.Path.GetFileName(path)}' is not a package this build can open: {error.Message}");
        }
    }

    private static NormalExport MapExport(UAsset map, string path)
    {
        NormalExport? export = map.Exports.OfType<NormalExport>().FirstOrDefault(item => item.GetExportClassType().ToString() == "PaperTileMap");

        if (export?.Data is null)
        {
            throw new CollisionException($"'{System.IO.Path.GetFileName(path)}' holds no tile map, so nothing was read.");
        }

        return export;
    }

    private static IEnumerable<NormalExport> Layers(UAsset map) =>
        map.Exports.OfType<NormalExport>().Where(export => export.GetExportClassType().ToString() == "PaperTileLayer" && export.Data is not null);

    /// <summary>Every used cell of one layer, with the tile set name its value gives.</summary>
    private static (int Used, List<(string Set, int Tile)> Cells) Cells(UAsset map, NormalExport layer)
    {
        ArrayPropertyData? array = layer.Data!.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "AllocatedCells");
        var cells = new List<(string Set, int Tile)>();
        int used = 0;

        if (array is null) return (0, cells);

        foreach (PropertyData item in array.Value)
        {
            if (item is not StructPropertyData cell || cell.Value is null) continue;

            int packed = cell.Value.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == "PackedTileIndex")?.Value ?? Empty;
            int tile = packed & IndexMask;

            if (tile == Empty || tile == IndexMask) continue;

            used++;

            ObjectPropertyData? reference = cell.Value.OfType<ObjectPropertyData>().FirstOrDefault(property => property.Name.ToString() == "TileSet");
            string set = reference is null ? string.Empty : NameOf(map, reference.Value);

            if (set.Length == 0) continue;

            cells.Add((set, tile));
        }

        return (used, cells);
    }

    /// <summary>The name of an import or export a value points at.</summary>
    private static string NameOf(UAsset map, FPackageIndex index)
    {
        int at = index.Index;

        if (at < 0 && -at <= map.Imports.Count) return map.Imports[-at - 1].ObjectName.ToString();
        if (at > 0 && at <= map.Exports.Count) return map.Exports[at - 1].ObjectName.ToString();

        return string.Empty;
    }

    /// <summary>The package of the import with this name, as <c>/Game/...</c>.</summary>
    private static string? PackageOf(UAsset map, string name)
    {
        foreach (Import import in map.Imports)
        {
            if (import.ObjectName.ToString() != name) continue;

            FPackageIndex? outer = import.OuterIndex;
            int guard = 0;

            while (outer is not null && guard++ < 16)
            {
                int index = outer.Index;

                if (index >= 0) return null;

                int position = -index - 1;

                if (position < 0 || position >= map.Imports.Count) return null;

                Import parent = map.Imports[position];

                if (parent.ClassName?.ToString() == "Package") return parent.ObjectName.ToString();

                outer = parent.OuterIndex;
            }
        }

        return null;
    }

    /// <summary>The shapes of every tile of one tile set: its grid, how many tiles collide, how many shapes.</summary>
    private static (int Across, int Down, int WithShapes, int Shapes, HashSet<int> Collides) TileSetShapes(string asset, string name)
    {
        UAsset tileSet = Load(asset);
        NormalExport? export = tileSet.Exports.OfType<NormalExport>().FirstOrDefault(item => item.GetExportClassType().ToString() == "PaperTileSet");

        if (export?.Data is null)
        {
            throw new CollisionException($"the tile set {name} holds no PaperTileSet data, so its collision was not read.");
        }

        ArrayPropertyData? tiles = export.Data.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "PerTileData");
        var collides = new HashSet<int>();
        int shapes = 0;

        if (tiles is not null)
        {
            for (int at = 0; at < tiles.Value.Length; at++)
            {
                if (tiles.Value[at] is not StructPropertyData tile || tile.Value is null) continue;

                int count = ShapesOf(tile);

                if (count <= 0) continue;

                collides.Add(at);
                shapes += count;
            }
        }

        return (Int(export, "WidthInTiles"), Int(export, "HeightInTiles"), collides.Count, shapes, collides);
    }

    /// <summary>How many collision shapes one tile of a tile set holds.</summary>
    private static int ShapesOf(StructPropertyData tile)
    {
        StructPropertyData? data = tile.Value!.OfType<StructPropertyData>().FirstOrDefault(property => property.Name.ToString() == "CollisionData");

        return data?.Value?.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "Shapes")?.Value.Length ?? 0;
    }

    private static int Int(NormalExport export, string name) =>
        export.Data!.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? 0;

    private static double Number(NormalExport export, string name) =>
        export.Data!.OfType<FloatPropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? 0;

    private static bool Bool(NormalExport export, string name) =>
        export.Data!.OfType<BoolPropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? false;

    private static byte Byte(NormalExport export, string name) =>
        export.Data!.OfType<BytePropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? 0;

    private static int Used(NormalExport layer) =>
        layer.Data!.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "AllocatedCells")?.Value.Length ?? 0;

    /// <summary><c>/Game/Level/DAC/Tileset/TS_DAC</c> is <c>&lt;game&gt;/Content/Level/DAC/Tileset/TS_DAC.uasset</c>.</summary>
    private static string AssetPath(string package, string gameFolder)
    {
        if (!package.StartsWith("/Game/", StringComparison.Ordinal) || package.Length <= "/Game/".Length)
        {
            throw new CollisionException($"'{package}' is not a game asset path");
        }

        string relative = package["/Game/".Length..];

        return System.IO.Path.Combine(gameFolder, "Content", relative.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".uasset");
    }
}
