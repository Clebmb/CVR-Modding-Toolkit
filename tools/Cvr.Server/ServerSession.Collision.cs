using Cvr.Core.Collision;

namespace Cvr.Server;

/// <summary>
/// The tile collision of one room, and the thickness of its foreground tile map set
/// in a copy. This is phase 32 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The collision of one room, with the rooms of the open layout to pick from.</summary>
    public object Collision(string? room)
    {
        string game = RequireGame();
        Cvr.Core.Model.Project? project;

        lock (_gate)
        {
            project = Project;
        }

        string[] rooms = project?.Rooms.Select(item => item.Name.Text).OrderBy(name => name, StringComparer.Ordinal).ToArray()
            ?? Array.Empty<string>();

        if (string.IsNullOrWhiteSpace(room))
        {
            return new
            {
                game,
                rooms,
                room = (string?)null,
                note = rooms.Length == 0
                    ? "No layout is open, so there is no room to pick. Open a map first."
                    : "Pick a room to read its collision.",
                layers = Array.Empty<object>(),
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            CollisionReport report = RoomCollision.Read(game, room!);

            return new
            {
                game,
                rooms,
                report.Room,
                report.Path,
                report.Bytes,
                report.MapWidth,
                report.MapHeight,
                report.TileWidth,
                report.TileHeight,
                report.Thickness,
                report.CollisionCells,
                report.Shapes,
                report.Sets,
                report.Layers,
                report.Notes,
                report.Milliseconds,
                note = report.CollisionCells == 0
                    ? $"{room} has no colliding cell: no tile of its foreground gives a collision shape."
                    : string.Empty,
            };
        }
        catch (CollisionException error)
        {
            throw new SessionException("collision_unreadable", error.Message);
        }
    }

    /// <summary>Set one room's foreground thickness in a copy of the layer package.</summary>
    public object CollisionSet(string room, double thickness, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room))
        {
            throw new SessionException("collision_missing", "a room is needed.", 400);
        }

        try
        {
            return RoomCollision.SetThickness(game, room, thickness, output ?? EditPath(room + "_FG"), dryRun);
        }
        catch (CollisionException error)
        {
            throw new SessionException("bad_collision_edit", error.Message);
        }
    }
}
