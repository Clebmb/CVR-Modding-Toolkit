namespace Cvr.Core.Layers;

using Cvr.Core.Rooms;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;

/// <summary>A layer that cannot be read or moved. The message is shown as it is.</summary>
public sealed class LayerException : Exception
{
    public LayerException(string message) : base(message) { }
}

/// <summary>One layer of one room: its actor, tile map name and the place of the tile map part.</summary>
public sealed record LayerPlace(string Actor, string TileMap, double X, double Y, double Z, double Yaw);

/// <summary>Every layer of one room, as the package holds it.</summary>
public sealed record RoomLayersReport(
    string Room,
    string Path,
    long Bytes,
    IReadOnlyList<LayerPlace> Layers,
    int Milliseconds);

/// <summary>What one written layer copy did.</summary>
public sealed record LayerMoveResult(
    string Room,
    string Actor,
    string Output,
    bool DryRun,
    bool Proved,
    double X,
    double Y,
    double Z,
    string Summary);

/// <summary>
/// Reads the layer actors of a room and moves one in a copy of the package. A
/// layer is how the game stacks the background and foreground pieces of a room:
/// a BP_RoomLayer actor with a PaperTileMap part. The actor itself has no place,
/// the part does, so the panel shows and moves the part. The copy and the check
/// are the room editor's; this is the layer view of them.
/// </summary>
public static class RoomLayers
{
    /// <summary>The class a layer actor has in a room package.</summary>
    public const string ClassHint = "RoomLayer";

    /// <summary>The part of a layer that holds the place.</summary>
    public const string Part = "PaperTileMap";

    /// <summary>Read the layers of one room.</summary>
    public static RoomLayersReport Read(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        string path = RoomPackage.PathOf(gameFolder, room);
        List<LayerPlace> layers = ReadLayers(room, path);
        watch.Stop();

        return new RoomLayersReport(room, path, new FileInfo(path).Length, layers, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Read the layers of a package that is named by its path.</summary>
    public static List<LayerPlace> ReadLayers(string room, string path)
    {
        UAsset asset = RoomPackage.Load(path);
        var layers = new List<LayerPlace>();

        foreach (Export export in asset.Exports)
        {
            if (export is not NormalExport normal || normal.Data is null) continue;
            if (!normal.GetExportClassType().ToString().Contains(ClassHint, StringComparison.OrdinalIgnoreCase)) continue;

            ObjectPropertyData? part = normal.Data.OfType<ObjectPropertyData>()
                .FirstOrDefault(property => property.Name.ToString() == Part);

            if (part is null || part.Value.Index <= 0 || part.Value.Index > asset.Exports.Count) continue;

            if (asset.Exports[part.Value.Index - 1] is not NormalExport component || component.Data is null) continue;

            (double x, double y, double z) = (0, 0, 0);
            double yaw = 0;

            StructPropertyData? location = component.Data.OfType<StructPropertyData>()
                .FirstOrDefault(property => property.Name.ToString() == "RelativeLocation");

            if (location?.Value?.FirstOrDefault() is VectorPropertyData vector)
            {
                (x, y, z) = (vector.Value.X, vector.Value.Y, vector.Value.Z);
            }

            StructPropertyData? rotation = component.Data.OfType<StructPropertyData>()
                .FirstOrDefault(property => property.Name.ToString() == "RelativeRotation");

            if (rotation?.Value?.FirstOrDefault() is RotatorPropertyData rotator)
            {
                yaw = rotator.Value.Yaw;
            }

            ObjectPropertyData? tile = normal.Data.OfType<ObjectPropertyData>()
                .FirstOrDefault(property => property.Name.ToString() == "TileMap");

            string tileMap = tile is not null && tile.Value.Index < 0 && -tile.Value.Index <= asset.Imports.Count
                ? asset.Imports[-tile.Value.Index - 1].ObjectName.ToString()
                : string.Empty;

            layers.Add(new LayerPlace(normal.ObjectName.ToString(), tileMap, x, y, z, yaw));
        }

        return layers;
    }

    /// <summary>
    /// Move one layer to a place in a copy of the room package, then read the copy
    /// and compare the layer with what was asked and the other layers with what was
    /// there. A dry run deletes the copy after the check.
    /// </summary>
    public static LayerMoveResult Move(
        string gameFolder,
        string room,
        string actor,
        double x,
        double y,
        double z,
        string output,
        bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string path = RoomPackage.PathOf(gameFolder, room);
        List<LayerPlace> before = ReadLayers(room, path);
        LayerPlace? layer = before.FirstOrDefault(item => string.Equals(item.Actor, actor, StringComparison.Ordinal));

        if (layer is null)
        {
            throw new LayerException($"{room} has no layer named '{actor}', so nothing was moved.");
        }

        var place = new ActorPlace(x, y, z, 0, layer.Yaw, 0);
        RoomEditResult result;

        try
        {
            result = RoomEditor.MovePart(room, path, actor, Part, place, output);
        }
        catch (RoomEditException error)
        {
            throw new LayerException(error.Message);
        }

        try
        {
            List<LayerPlace> copy = ReadLayers(room, result.Output);
            LayerPlace? moved = copy.FirstOrDefault(item => item.Actor == actor);

            if (moved is null || Math.Abs(moved.X - x) > 0.01 || Math.Abs(moved.Y - y) > 0.01 || Math.Abs(moved.Z - z) > 0.01)
            {
                throw new LayerException($"{room} {actor} read back at ({moved?.X}, {moved?.Y}, {moved?.Z}) instead of ({x}, {y}, {z}), so nothing was written");
            }

            foreach (LayerPlace other in before.Where(item => item.Actor != actor))
            {
                LayerPlace same = copy.FirstOrDefault(item => item.Actor == other.Actor)
                    ?? throw new LayerException($"{room} {other.Actor} is not in the copy, so nothing was written");

                if (Math.Abs(same.X - other.X) > 0.01 || Math.Abs(same.Y - other.Y) > 0.01 || Math.Abs(same.Z - other.Z) > 0.01)
                {
                    throw new LayerException($"{room} {other.Actor} moved from ({other.X}, {other.Y}, {other.Z}) to ({same.X}, {same.Y}, {same.Z}); nothing was written");
                }
            }

            string summary = dryRun
                ? $"dry run: {room} {actor} would move to ({x:0.##}, {y:0.##}, {z:0.##}); nothing was written"
                : $"{room} {actor} moved to ({x:0.##}, {y:0.##}, {z:0.##}); the other {before.Count - 1} layer(s) did not move";

            return new LayerMoveResult(room, actor, result.Output, dryRun, true, x, y, z, summary);
        }
        finally
        {
            if (dryRun && File.Exists(result.Output)) File.Delete(result.Output);
        }
    }
}
