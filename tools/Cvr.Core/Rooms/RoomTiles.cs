using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Rooms;

/// <summary>A tile cell that cannot be read or painted. The message is shown as it is.</summary>
public sealed class RoomTileException : Exception
{
    public RoomTileException(string message) : base(message) { }
}

/// <summary>One tile layer of one room: its size, its cells, and how many hold a tile.</summary>
/// <param name="Room">Room name, such as <c>DAC_000</c>.</param>
/// <param name="Layer">The index of the layer in the package, from 0.</param>
/// <param name="Name">The layer's own name in the package.</param>
/// <param name="WidthTiles">Cells across.</param>
/// <param name="HeightTiles">Cells down.</param>
/// <param name="Cells">Every cell of the grid.</param>
/// <param name="Used">How many cells hold a tile.</param>
/// <param name="TileSet">The tile set the layer's pictures come from.</param>
public sealed record RoomTileGrid(
    string Room,
    int Layer,
    string Name,
    int WidthTiles,
    int HeightTiles,
    int Cells,
    int Used,
    string TileSet);

/// <summary>Every tile layer of one room package.</summary>
public sealed record RoomTileReport(string Room, string Path, long Bytes, IReadOnlyList<RoomTileGrid> Layers, int Milliseconds);

/// <summary>
/// What one paint or erase did: the file, the cell, the tile before and after, and
/// the checks the written copy passed.
/// </summary>
public sealed record RoomTileWriteResult(
    string Room,
    string Layer,
    string Kind,
    int X,
    int Y,
    int Before,
    int After,
    string Output,
    string? Backup,
    bool DryRun,
    bool Proved,
    int CellsBefore,
    int CellsAfter,
    int CellsChanged,
    long BytesBefore,
    long BytesAfter,
    string Summary);

/// <summary>
/// Paints one cell of a room's tile grid, or erases one, in a copy of the layer
/// package. A room's background and foreground are Paper2D tile maps: a grid of
/// cell indices into one tile sheet. The grid is the room's floor, walls and
/// ledges, so a cell is the cheapest part of a room to change.
/// </summary>
/// <remarks>
/// The write goes to a copy that the caller names, never into the project's own
/// <c>Content/Level</c> folder. The copy is read back before it is kept: the cell
/// must hold the tile that was asked for, and every other cell must hold what it
/// held before. A cell outside the grid, a layer that is not there, and a tile
/// number the sheet does not have are each refused with one sentence.
/// </remarks>
public static class RoomTiles
{
    /// <summary>A cell of -1, or all bits set, means no tile.</summary>
    public const int Empty = -1;

    /// <summary>The top two bits of a cell are the flip flags, not the tile number.</summary>
    public const int IndexMask = 0x3FFFFFFF;

    /// <summary>The class of a tile layer export.</summary>
    private const string LayerClass = "PaperTileLayer";

    /// <summary>The package of one layer: <c>Content/Level/DAC/DAC_000_FG.uasset</c>.</summary>
    public static string LayerPath(string gameFolder, string room, string layer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        ArgumentException.ThrowIfNullOrWhiteSpace(layer);

        string path = System.IO.Path.Combine(gameFolder, "Content", "Level", AreaOf(room), room + "_" + layer + ".uasset");

        if (!File.Exists(path))
        {
            throw new RoomTileException($"no tile layer at '{path}', so nothing was read. Use one of FG, BG1 or BG2.");
        }

        return path;
    }

    /// <summary>Read every tile layer of one layer package.</summary>
    public static RoomTileReport Read(string room, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new RoomTileException($"no tile layer at '{path}', so nothing was read.");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        UAsset asset = RoomPackage.Load(path);
        string tileSet = TileSetOf(asset);
        var layers = new List<RoomTileGrid>();

        int index = 0;

        foreach (NormalExport export in Exports(asset, LayerClass))
        {
            int width = Int(export, "LayerWidth");
            int height = Int(export, "LayerHeight");
            int[] cells = Cells(export);

            layers.Add(new RoomTileGrid(room, index, export.ObjectName.ToString(), width, height, cells.Length, cells.Count(cell => (cell & IndexMask) != IndexMask && cell != Empty), tileSet));
            index++;
        }

        watch.Stop();

        return new RoomTileReport(room, path, new FileInfo(path).Length, layers, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Every cell of one layer, as the package holds it.</summary>
    public static int[] Cells(string room, string path, int layer) => Cells(LayerOf(RoomPackage.Load(path), layer));

    /// <summary>Paint one cell with one tile of the sheet.</summary>
    /// <param name="flip">0, 1, 2 or 3: the two flip flags the cell carries.</param>
    public static RoomTileWriteResult Paint(
        string room,
        string path,
        int layer,
        int x,
        int y,
        int tile,
        int flip,
        string output,
        bool dryRun = false,
        string? gameFolder = null)
    {
        if (tile < 0)
        {
            throw new RoomTileException($"tile {tile} is not a tile of the sheet. A tile number starts at 0; use erase to take a cell away.");
        }

        if (flip is < 0 or > 3)
        {
            throw new RoomTileException($"flip {flip} is not a flip: it is 0, 1, 2 or 3.");
        }

        return Write(room, path, layer, x, y, tile | (flip << 30), output, "paint", dryRun, gameFolder);
    }

    /// <summary>Take the tile away from one cell.</summary>
    public static RoomTileWriteResult Erase(
        string room,
        string path,
        int layer,
        int x,
        int y,
        string output,
        bool dryRun = false,
        string? gameFolder = null) =>
        Write(room, path, layer, x, y, Empty, output, "erase", dryRun, gameFolder);

    private static RoomTileWriteResult Write(
        string room,
        string path,
        int layer,
        int x,
        int y,
        int packed,
        string output,
        string kind,
        bool dryRun,
        string? gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        if (!File.Exists(path))
        {
            throw new RoomTileException($"no tile layer at '{path}', so nothing was written.");
        }

        string target = System.IO.Path.GetFullPath(output);

        if (gameFolder is not null)
        {
            try
            {
                RoomEditor.RefuseGameWrite(gameFolder, target);
            }
            catch (RoomEditException error)
            {
                throw new RoomTileException(error.Message);
            }
        }

        if (string.Equals(target, System.IO.Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            throw new RoomTileException("this writes a copy, so the output must be another path; nothing was written.");
        }

        string? folder = System.IO.Path.GetDirectoryName(target);

        if (folder is null)
        {
            throw new RoomTileException($"'{target}' is not a file path.");
        }

        Directory.CreateDirectory(folder);

        UAsset asset = RoomPackage.Load(path);
        NormalExport source = LayerOf(asset, layer);
        int width = Int(source, "LayerWidth");
        int height = Int(source, "LayerHeight");
        int[] before = Cells(source);

        if (width <= 0 || height <= 0 || before.Length != width * height)
        {
            throw new RoomTileException($"layer {layer} holds {before.Length} cells and says it is {width} × {height}, so nothing was written.");
        }

        if (x < 0 || x >= width || y < 0 || y >= height)
        {
            throw new RoomTileException($"cell ({x}, {y}) is outside the {width} × {height} grid of layer {layer}, so nothing was written.");
        }

        int at = y * width + x;
        int was = before[at];
        IntPropertyData cell = CellOf(source, at)
            ?? throw new RoomTileException($"cell ({x}, {y}) of layer {layer} holds no tile index, so nothing was written.");

        cell.Value = packed;

        string temp = System.IO.Path.Combine(folder, "." + System.IO.Path.GetFileName(target) + ".tile-" + Guid.NewGuid().ToString("n")[..8]);

        try
        {
            asset.Write(temp);

            UAsset written = RoomPackage.Load(temp);
            NormalExport copy = LayerOf(written, layer);
            int[] after = Cells(copy);

            if (after.Length != before.Length)
            {
                throw new RoomTileException($"the copy holds {after.Length} cells where the layer holds {before.Length}, so nothing was written.");
            }

            if (after[at] != packed)
            {
                throw new RoomTileException($"cell ({x}, {y}) read back as {TileOf(after[at])} instead of {TileOf(packed)}, so nothing was written.");
            }

            int changed = 0;

            for (int index = 0; index < before.Length; index++)
            {
                if (index == at) continue;

                if (after[index] != before[index])
                {
                    changed++;
                }
            }

            if (changed > 0)
            {
                throw new RoomTileException($"{changed} other cell(s) of layer {layer} changed on write, so nothing was written.");
            }

            long bytesAfter = new FileInfo(temp).Length;
            string summary = dryRun
                ? $"dry run: cell ({x}, {y}) of {room} layer {layer} would be {TileOf(packed)}; nothing was written"
                : $"cell ({x}, {y}) of {room} layer {layer} is {TileOf(packed)}; the other {before.Length - 1} cell(s) did not change";

            if (dryRun)
            {
                return new RoomTileWriteResult(room, source.ObjectName.ToString(), kind, x, y, was, packed, target, null, true, true, before.Length, after.Length, 1, new FileInfo(path).Length, bytesAfter, summary);
            }

            string? backup = null;

            if (File.Exists(target))
            {
                backup = target + ".bak";
                File.Copy(target, backup, overwrite: true);
            }

            File.Move(temp, target, overwrite: true);

            return new RoomTileWriteResult(room, source.ObjectName.ToString(), kind, x, y, was, packed, target, backup, false, true, before.Length, after.Length, 1, new FileInfo(path).Length, new FileInfo(target).Length, summary);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>The tile number and flip of one cell, for a report.</summary>
    public static string TileOf(int packed) =>
        packed == Empty || (packed & IndexMask) == IndexMask
            ? "no tile"
            : $"tile {packed & IndexMask} with flip {packed >> 30}";

    private static NormalExport LayerOf(UAsset asset, int layer)
    {
        List<NormalExport> layers = Exports(asset, LayerClass).ToList();

        if (layer < 0 || layer >= layers.Count)
        {
            throw new RoomTileException($"this package holds {layers.Count} tile layer(s), and layer {layer} is not one of them, so nothing was written.");
        }

        return layers[layer];
    }

    private static List<NormalExport> Exports(UAsset asset, string type) =>
        asset.Exports.OfType<NormalExport>()
            .Where(export => export.Data is not null && export.GetExportClassType().ToString() == type)
            .ToList();

    private static int Int(NormalExport export, string name) =>
        export.Data!.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? 0;

    /// <summary>Every cell of a layer, in row order.</summary>
    private static int[] Cells(NormalExport layer)
    {
        ArrayPropertyData? array = layer.Data?.OfType<ArrayPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "AllocatedCells");

        if (array?.Value is null) return Array.Empty<int>();

        var cells = new List<int>(array.Value.Length);

        foreach (PropertyData item in array.Value)
        {
            IntPropertyData? index = item is StructPropertyData cell
                ? cell.Value?.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == "PackedTileIndex")
                : null;

            cells.Add(index?.Value ?? Empty);
        }

        return cells.ToArray();
    }

    /// <summary>The tile index value of one cell, which is the field this build writes.</summary>
    private static IntPropertyData? CellOf(NormalExport layer, int at)
    {
        ArrayPropertyData? array = layer.Data?.OfType<ArrayPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "AllocatedCells");

        if (array?.Value is null || at < 0 || at >= array.Value.Length) return null;

        return array.Value[at] is StructPropertyData cell
            ? cell.Value?.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == "PackedTileIndex")
            : null;
    }

    /// <summary>
    /// Every tile set the package names, in import order. A room layer can hold
    /// cells from more than one sheet, so this names all of them and never picks one.
    /// </summary>
    private static string TileSetOf(UAsset asset) =>
        string.Join(", ", asset.Imports
            .Where(import => import.ClassName?.ToString() == "PaperTileSet")
            .Select(import => import.ObjectName?.ToString() ?? string.Empty)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal));

    /// <summary>The area of a room name: <c>DAC_000</c> is <c>DAC</c>.</summary>
    private static string AreaOf(string room)
    {
        int mark = room.IndexOf('_', StringComparison.Ordinal);

        if (mark <= 0)
        {
            throw new RoomTileException($"'{room}' is not a room name; it needs an area code and an index, like DAC_000.");
        }

        return room[..mark];
    }
}
