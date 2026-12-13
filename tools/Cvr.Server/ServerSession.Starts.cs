using Cvr.Core.Starts;

namespace Cvr.Server;

/// <summary>
/// The player starts of one room, the door links the logic table names for it, and
/// adding a start in a copy of the package. This is phase 31 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The rooms of the open layout, and the starts of one of them when one is named.</summary>
    public object Starts(string? room)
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
                    : "Pick a room to read its player starts and door links.",
                starts = Array.Empty<object>(),
                doors = Array.Empty<object>(),
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            RoomStartsReport report = RoomStarts.Read(game, room!);

            return new
            {
                game,
                rooms,
                report.Room,
                report.Path,
                report.Bytes,
                report.Starts,
                report.Doors,
                doorNote = report.Note,
                report.Milliseconds,
                note = report.Starts.Count == 0
                    ? $"{room} holds no BP_PlayerStart. The gate checks this for every room of the layout."
                    : string.Empty,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (StartException error)
        {
            throw new SessionException("bad_start", error.Message);
        }
    }

    /// <summary>Copy a start of the room to a new place, in a copy of the package.</summary>
    public object StartAdd(string room, string actor, double x, double y, double z, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actor))
        {
            throw new SessionException("start_edit_missing", "a room and the start to copy are needed.", 400);
        }

        string target = output ?? EditPath(room);

        try
        {
            return RoomStarts.Add(game, room, actor, x, y, z, target, dryRun);
        }
        catch (StartException error)
        {
            throw new SessionException("bad_start_edit", error.Message);
        }
    }
}
