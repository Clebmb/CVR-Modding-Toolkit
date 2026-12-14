using Cvr.Core.Rooms;

namespace Cvr.Server;

/// <summary>
/// The tile grid of one room: read, and one cell painted or erased in a copy of the
/// layer package. This is phase 70 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The rooms of the open layout, and the tile grid of one of them when one is named.</summary>
    public object Tiles(string? room, string? layer)
    {
        string game = RequireGame();
        Cvr.Core.Model.Project? project;

        lock (_gate)
        {
            project = Project;
        }

        string[] rooms = project?.Rooms.Select(item => item.Name.Text).OrderBy(name => name, StringComparer.Ordinal).ToArray()
            ?? Array.Empty<string>();

        string? picked = string.IsNullOrWhiteSpace(layer) ? null : layer!.ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(room))
        {
            return new
            {
                game,
                rooms,
                report = (string?)null,
                picked,
                path = (string?)null,
                tileSet = string.Empty,
                width = 0,
                height = 0,
                cells = Array.Empty<int>(),
                layers = Array.Empty<object>(),
                note = rooms.Length == 0
                    ? "No layout is open, so there is no room to pick. Open a map first."
                    : "Pick a room to read its tile grid.",
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            List<object> summaries = Summaries(game, room!);

            if (picked is null)
            {
                return new
                {
                    game,
                    rooms,
                    report = room,
                    picked,
                    path = (string?)null,
                    tileSet = string.Empty,
                    width = 0,
                    height = 0,
                    cells = Array.Empty<int>(),
                    layers = summaries,
                    note = summaries.Count == 0
                        ? $"{room} has no FG, BG1 or BG2 tile layer."
                        : "Pick a layer to see its cells.",
                };
            }

            string layerPath = RoomTiles.LayerPath(game, room!, picked);
            RoomTileReport grid = RoomTiles.Read(room!, layerPath);

            return new
            {
                game,
                rooms,
                report = grid.Room,
                picked,
                grid.Path,
                tileSet = grid.Layers.FirstOrDefault()?.TileSet ?? string.Empty,
                width = grid.Layers.FirstOrDefault()?.WidthTiles ?? 0,
                height = grid.Layers.FirstOrDefault()?.HeightTiles ?? 0,
                reports = grid.Layers,
                cells = RoomTiles.Cells(room!, layerPath, 0),
                milliseconds = grid.Milliseconds,
                layers = summaries,
                note = grid.Layers.Count == 0
                    ? $"{picked} holds no tile layer."
                    : string.Empty,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("layer_missing", error.Message, 404);
        }
        catch (RoomTileException error)
        {
            throw new SessionException("bad_tile_grid", error.Message);
        }
    }

    /// <summary>Paint one cell of a room's tile grid, or erase one, in a copy.</summary>
    public object TileWrite(string room, string? layer, int x, int y, int? tile, int flip, bool erase, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room))
        {
            throw new SessionException("tile_edit_missing", "a room is needed.", 400);
        }

        string picked = string.IsNullOrWhiteSpace(layer) ? "FG" : layer!.ToUpperInvariant();
        string target = output ?? EditPath(room + "_" + picked);

        try
        {
            string path = RoomTiles.LayerPath(game, room, picked);

            return erase
                ? RoomTiles.Erase(room, path, 0, x, y, target, dryRun, game)
                : RoomTiles.Paint(room, path, 0, x, y, tile ?? 0, flip, target, dryRun, game);
        }
        catch (RoomTileException error)
        {
            throw new SessionException("bad_tile_edit", error.Message);
        }
    }

    /// <summary>The three layers a room can have, with the size and the used cells of each.</summary>
    private static List<object> Summaries(string game, string room)
    {
        var found = new List<object>();

        foreach (string candidate in new[] { "FG", "BG1", "BG2" })
        {
            string path;

            try
            {
                path = RoomTiles.LayerPath(game, room, candidate);
            }
            catch (RoomTileException)
            {
                continue;
            }

            RoomTileReport report = RoomTiles.Read(room, path);

            found.Add(new
            {
                layer = candidate,
                path = report.Path,
                bytes = report.Bytes,
                tileSet = report.Layers.FirstOrDefault()?.TileSet ?? string.Empty,
                width = report.Layers.FirstOrDefault()?.WidthTiles ?? 0,
                height = report.Layers.FirstOrDefault()?.HeightTiles ?? 0,
                cells = report.Layers.Sum(item => item.Cells),
                used = report.Layers.Sum(item => item.Used),
                layers = report.Layers.Count,
            });
        }

        return found;
    }
}
