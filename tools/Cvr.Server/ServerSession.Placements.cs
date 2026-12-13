using Cvr.Core.Placements;

namespace Cvr.Server;

/// <summary>
/// The enemy placeholders of one room, the palette of enemy names, and one more
/// enemy placed in a copy of the package. This is phase 35 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The rooms of the open layout, and the placeholders of one of them when one is named.</summary>
    public object Placements(string? room)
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
                    : "Pick a room to read its enemy placeholders.",
                placements = Array.Empty<object>(),
                enemies = Array.Empty<string>(),
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            RoomPlacementsReport report = EnemyPlacements.Read(game, room!);

            return new
            {
                game,
                rooms,
                report.Room,
                report.Path,
                report.Bytes,
                report.Placements,
                report.Enemies,
                tableNote = report.Note,
                report.Milliseconds,
                note = report.Placements.Count == 0
                    ? $"{room} holds no BP_EnemyPlaceholder, so there is nothing to copy. A placement needs a placeholder in the room."
                    : string.Empty,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (PlacementException error)
        {
            throw new SessionException("bad_placement", error.Message);
        }
    }

    /// <summary>Place one more enemy in a copy of the room package.</summary>
    public object PlacementAdd(string room, string actor, string spawn, int weight, double x, double y, double z, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actor) || string.IsNullOrWhiteSpace(spawn))
        {
            throw new SessionException("placement_missing", "a room, a placeholder to copy and an enemy are needed.", 400);
        }

        string target = output ?? EditPath(room);

        try
        {
            return EnemyPlacements.Add(game, room, actor, spawn, weight, x, y, z, target, dryRun);
        }
        catch (PlacementException error)
        {
            throw new SessionException("bad_placement_edit", error.Message);
        }
    }
}
