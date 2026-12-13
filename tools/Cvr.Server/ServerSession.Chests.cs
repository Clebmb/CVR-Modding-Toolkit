using Cvr.Core.Chests;

namespace Cvr.Server;

/// <summary>
/// The chest sheet: the chests of one room, their event flags, and one value written
/// to a copy of the room package. This is phase 41 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The rooms of the open layout, and the chests of one of them when one is named.</summary>
    public object Chests(string? room)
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
                    : "Pick a room to read its chests.",
                chests = Array.Empty<object>(),
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            ChestReport report = ChestSheet.Read(game, room!);

            return new
            {
                game,
                rooms,
                report.Room,
                report.Path,
                report.Bytes,
                report.Chests,
                report.Milliseconds,
                note = report.Chests.Count == 0
                    ? $"{room} holds no chest actor. A chest is BP_ItemChest in the room package."
                    : string.Empty,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (ChestException error)
        {
            throw new SessionException("bad_chest", error.Message);
        }
    }

    /// <summary>Set one chest value in a copy of the room package.</summary>
    public object ChestSet(string room, string actor, string field, string value, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actor) || string.IsNullOrWhiteSpace(field))
        {
            throw new SessionException("chest_edit_missing", "a room, a chest and a value name are needed.", 400);
        }

        string target = output ?? EditPath(room);

        try
        {
            return ChestSheet.Set(game, room, actor, field, value ?? string.Empty, target, dryRun);
        }
        catch (ChestException error)
        {
            throw new SessionException("bad_chest_edit", error.Message);
        }
    }
}
