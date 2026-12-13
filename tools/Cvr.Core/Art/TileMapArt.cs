using SkiaSharp;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Art;

/// <summary>One composed layer: the tiles of a room put together, and the sheet they came from.</summary>
public sealed record TileArt(byte[] Png, int Width, int Height, int Tiles, int SheetWidth, int SheetHeight, string TileSet);

/// <summary>
/// The size of a room layer, in tiles, pixels and world units. The world size is
/// what the actors are placed in: the tile map's pixels are drawn at four world
/// units each, which is what the actors of DAC_000 and DAC_001 agree with.
/// </summary>
public sealed record TileMapSize(int WidthTiles, int HeightTiles, int TileWidth, int TileHeight)
{
    public const int UnitsPerPixel = 4;

    public int PixelWidth => WidthTiles * TileWidth;

    public int PixelHeight => HeightTiles * TileHeight;

    public int WorldWidth => PixelWidth * UnitsPerPixel;

    public int WorldHeight => PixelHeight * UnitsPerPixel;
}

/// <summary>
/// A room's background and foreground are Paper2D tile maps: a grid of cell
/// indices into a tile set, and a tile set that points at one sheet image. The
/// sheet is a PNG inside the editor's texture package, so the layer is composed
/// from that sheet. No pixel is invented: an empty cell stays empty and a tile
/// that is not on the sheet is counted and skipped.
/// </summary>
public static class TileMapArt
{
    /// <summary>A cell index of -1, or all bits set, means no tile.</summary>
    private const int Empty = -1;

    /// <summary>The top two bits of a cell are the flip flags, not the index.</summary>
    private const int IndexMask = 0x3FFFFFFF;

    /// <summary>The size of a layer, read from its tile map and its first tile layer.</summary>
    public static TileMapSize Measure(string tileMapPath)
    {
        UAsset map = new(tileMapPath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

        NormalExport? mapExport = map.Exports.OfType<NormalExport>().FirstOrDefault(export => export.GetExportClassType().ToString() == "PaperTileMap");
        NormalExport? layer = map.Exports.OfType<NormalExport>().FirstOrDefault(export => export.GetExportClassType().ToString() == "PaperTileLayer");

        if (mapExport?.Data is null || layer?.Data is null)
        {
            throw new InvalidOperationException("the layer has no tile map data");
        }

        int tileWidth = Int(mapExport, "TileWidth");
        int tileHeight = Int(mapExport, "TileHeight");
        int width = Int(layer, "LayerWidth");
        int height = Int(layer, "LayerHeight");

        if (tileWidth <= 0 || tileHeight <= 0 || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("the tile map has no size");
        }

        return new TileMapSize(width, height, tileWidth, tileHeight);
    }

    /// <summary>Compose every tile layer of one tile map into one PNG.</summary>
    public static TileArt Compose(string tileMapPath, string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tileMapPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        UAsset map = new(tileMapPath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

        NormalExport? mapExport = map.Exports.OfType<NormalExport>().FirstOrDefault(export => export.GetExportClassType().ToString() == "PaperTileMap");

        if (mapExport?.Data is null)
        {
            throw new InvalidOperationException("the layer has no tile map data");
        }

        int tileWidth = Int(mapExport, "TileWidth");
        int tileHeight = Int(mapExport, "TileHeight");

        if (tileWidth <= 0 || tileHeight <= 0)
        {
            throw new InvalidOperationException("the tile map has no tile size");
        }

        List<(int Width, int Height, int[] Cells)> layers = new();
        string? tileSetPath = null;

        foreach (NormalExport export in map.Exports.OfType<NormalExport>().Where(export => export.GetExportClassType().ToString() == "PaperTileLayer"))
        {
            if (export.Data is null)
            {
                continue;
            }

            int width = Int(export, "LayerWidth");
            int height = Int(export, "LayerHeight");
            int[] cells = Cells(export);

            if (cells.Length == 0)
            {
                continue;
            }

            layers.Add((width, height, cells));

            tileSetPath ??= TileSetOf(map);
        }

        if (layers.Count == 0)
        {
            throw new InvalidOperationException("the tile map has no tile cells");
        }

        if (tileSetPath is null)
        {
            throw new InvalidOperationException("the tile map points at no tile set");
        }

        string tileSetAsset = AssetPath(tileSetPath, gameFolder);
        UAsset tileSet = new(tileSetAsset, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

        NormalExport? setExport = tileSet.Exports.OfType<NormalExport>().FirstOrDefault(export => export.GetExportClassType().ToString() == "PaperTileSet");

        if (setExport?.Data is null)
        {
            throw new InvalidOperationException($"the tile set {tileSetPath} has no data");
        }

        int across = Int(setExport, "WidthInTiles");
        int down = Int(setExport, "HeightInTiles");

        if (across <= 0 || down <= 0)
        {
            throw new InvalidOperationException("the tile set has no tile grid");
        }

        (string sheetPath, PngImage sheet) = SheetOf(tileSet, gameFolder, tileSetPath);

        using SKBitmap sheetBitmap = SKBitmap.Decode(sheet.Bytes)
            ?? throw new InvalidOperationException($"the tile sheet {sheetPath} is not a PNG this build can decode");

        int cellWidth = sheetBitmap.Width / across;
        int cellHeight = sheetBitmap.Height / down;

        if (cellWidth <= 0 || cellHeight <= 0)
        {
            throw new InvalidOperationException("the tile sheet is smaller than its tile grid");
        }

        int columns = layers.Max(layer => layer.Width);
        int rows = layers.Max(layer => layer.Height);
        int widthPixels = columns * tileWidth;
        int heightPixels = rows * tileHeight;

        using var composed = new SKBitmap(widthPixels, heightPixels, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(composed))
        {
            canvas.Clear(SKColors.Transparent);

            foreach ((int width, int height, int[] cells) in layers)
            {
                for (int row = 0; row < height; row++)
                {
                    for (int column = 0; column < width; column++)
                    {
                        int cell = cells[row * width + column] & IndexMask;

                        if (cell == Empty || cell == IndexMask)
                        {
                            continue;
                        }

                        int sourceColumn = cell % across;
                        int sourceRow = cell / across;

                        if (sourceRow >= down)
                        {
                            continue;
                        }

                        var source = new SKRect(sourceColumn * cellWidth, sourceRow * cellHeight, (sourceColumn + 1) * cellWidth, (sourceRow + 1) * cellHeight);
                        var target = new SKRect(column * tileWidth, row * tileHeight, (column + 1) * tileWidth, (row + 1) * tileHeight);

                        canvas.DrawBitmap(sheetBitmap, source, target, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
                    }
                }
            }
        }

        using SKImage image = SKImage.FromBitmap(composed);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);

        return new TileArt(data.ToArray(), widthPixels, heightPixels, layers.Sum(layer => layer.Cells.Length), sheetBitmap.Width, sheetBitmap.Height, tileSetPath);
    }

    /// <summary>Every property of the first tile map export as a value, for callers that only read.</summary>
    private static int Int(NormalExport export, string name) =>
        export.Data!.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == name)?.Value ?? 0;

    private static int[] Cells(NormalExport layer)
    {
        ArrayPropertyData? array = layer.Data!.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "AllocatedCells");

        if (array is null)
        {
            return Array.Empty<int>();
        }

        var cells = new List<int>(array.Value.Length);

        foreach (PropertyData item in array.Value)
        {
            if (item is not StructPropertyData cell || cell.Value is null)
            {
                cells.Add(Empty);
                continue;
            }

            IntPropertyData? index = cell.Value.OfType<IntPropertyData>().FirstOrDefault(property => property.Name.ToString() == "PackedTileIndex");
            cells.Add(index?.Value ?? Empty);
        }

        return cells.ToArray();
    }

    /// <summary>The tile set the map uses: the one <c>PaperTileSet</c> it imports.</summary>
    private static string? TileSetOf(UAsset map)
    {
        foreach (Import import in map.Imports)
        {
            if (import.ClassName?.ToString() != "PaperTileSet")
            {
                continue;
            }

            string? package = PackageOf(map, import);

            if (package is not null)
            {
                return package;
            }
        }

        return null;
    }

    /// <summary>The package an import lives in, by walking its outer chain to the package import.</summary>
    private static string? PackageOf(UAsset asset, Import import)
    {
        FPackageIndex? outer = import.OuterIndex;
        int guard = 0;

        while (outer is not null && guard++ < 16)
        {
            int index = outer.Index;

            if (index >= 0)
            {
                return null;
            }

            int position = -index - 1;

            if (position < 0 || position >= asset.Imports.Count)
            {
                return null;
            }

            Import parent = asset.Imports[position];
            string? name = parent.ObjectName?.ToString();

            if (parent.ClassName?.ToString() == "Package" && name is not null)
            {
                return name;
            }

            outer = parent.OuterIndex;
        }

        return null;
    }

    /// <summary>The sheet PNG of a tile set: the first texture it imports that is not the emissive one.</summary>
    private static (string Path, PngImage Image) SheetOf(UAsset tileSet, string gameFolder, string tileSetPath)
    {
        // The sheet is the texture the tile set imports; the emissive texture is a second one.
        var textures = tileSet.Imports
            .Where(import => import.ClassName?.ToString() == "Texture2D")
            .Select(import => PackageOf(tileSet, import))
            .Where(name => name is not null && name.StartsWith("/Game/", StringComparison.Ordinal))
            .Select(name => name!)
            .Where(name => !name.Contains("Emissive", StringComparison.OrdinalIgnoreCase))
            .ToList();

        string? tried = null;

        foreach (string package in textures)
        {
            string asset = AssetPath(package, gameFolder);
            tried = package;

            if (!File.Exists(asset))
            {
                continue;
            }

            PngImage? image = PngSource.Find(asset);

            if (image is not null)
            {
                return (asset, image);
            }
        }

        // The pixels are cooked: the editor kept no PNG in the package, and the
        // engine's own texture data is compressed with Oodle, so this build
        // decodes nothing, and says what would let it.
        throw new InvalidOperationException(tried is null
            ? $"the tile set {tileSetPath} names no sheet texture"
            : $"the sheet {tried} keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture. The game keeps that decoder inside its own executable and exports none of it, so this build decodes no image from it and no decoder can be added.");
    }

    /// <summary><c>/Game/Level/DAC/Tileset/TS_DAC</c> is <c>&lt;game&gt;/Content/Level/DAC/Tileset/TS_DAC.uasset</c>.</summary>
    private static string AssetPath(string package, string gameFolder)
    {
        if (!package.StartsWith("/Game/", StringComparison.Ordinal) || package.Length <= "/Game/".Length)
        {
            throw new InvalidOperationException($"'{package}' is not a game asset path");
        }

        string relative = package["/Game/".Length..];
        return System.IO.Path.Combine(gameFolder, "Content", relative.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".uasset");
    }
}
