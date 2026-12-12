using Cvr.Core.Model;

namespace Cvr.Server;

/// <summary>
/// The changes view: an edited room beside the file it came from, and a revert.
/// It reads <see cref="Cvr.Core.Editing.LayoutDiff"/>, the same comparison the
/// writer's diff uses, so the page and the file cannot tell two stories.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The open layout beside the file on disk, room by room, with both sides.</summary>
    public object Changes(string? path)
    {
        (string against, Project before, Project after) = CompareWithFile(path);
        Cvr.Core.Editing.LayoutDiffResult diff = Cvr.Core.Editing.LayoutDiff.Compare(before, after);

        var rooms = new List<object>();

        foreach (Cvr.Core.Editing.RoomChange change in diff.Changes)
        {
            ProjectRoom? was = before.Rooms.FirstOrDefault(room => room.Name.Text == change.Room);
            ProjectRoom? now = after.Rooms.FirstOrDefault(room => room.Name.Text == change.Room);
            (bool canRevert, string why) = CanRevert(change);

            rooms.Add(new
            {
                room = change.Room,
                kind = change.Kind.ToString().ToLowerInvariant(),
                text = change.Describe(),
                fields = change.Fields,
                before = Snapshot(was),
                after = Snapshot(now),
                canRevert,
                why,
            });
        }

        return new
        {
            against,
            total = diff.Total,
            added = diff.Added,
            removed = diff.Removed,
            moved = diff.Moved,
            changed = diff.Changed,
            rooms,
        };
    }

    /// <summary>
    /// Put one room back the way the file has it. A room the edit added is removed;
    /// a moved or save-flagged room is put back. A removed room or a field this build
    /// does not set is refused with the reason, not done half-way.
    /// </summary>
    public object RevertRoom(string? room)
    {
        if (string.IsNullOrWhiteSpace(room))
        {
            throw new SessionException("room_needed", "name the room to put back.", 400);
        }

        Project after;
        Project before;

        lock (_gate)
        {
            after = Project ?? throw new SessionException("no_layout", "open a layout first.");
        }

        (_, before, _) = CompareWithFile(null);

        Cvr.Core.Editing.RoomChange? change = Cvr.Core.Editing.LayoutDiff.Compare(before, after)
            .Changes
            .FirstOrDefault(item => item.Room == room);

        if (change is null)
        {
            throw new SessionException("no_change", $"{room} is the same in the file and in the layout, so there is nothing to put back.");
        }

        (bool canRevert, string why) = CanRevert(change);

        if (!canRevert)
        {
            throw new SessionException("revert_not_here", why, 400);
        }

        object result = change.Kind switch
        {
            Cvr.Core.Editing.RoomChangeKind.Added => Remove(change.Room),
            Cvr.Core.Editing.RoomChangeKind.Moved => Move(change.Room, change.FromX!.Value, change.FromZ!.Value),
            _ => SetSave(change.Room, before.Rooms.First(item => item.Name.Text == change.Room).Save),
        };

        return new
        {
            reverts = change.Room,
            was = change.Describe(),
            changes = Changes(null),
            state = result,
        };
    }

    /// <summary>True when this build can put the room back, with the reason when it cannot.</summary>
    private static (bool CanRevert, string Why) CanRevert(Cvr.Core.Editing.RoomChange change) => change.Kind switch
    {
        Cvr.Core.Editing.RoomChangeKind.Added => (true, string.Empty),
        Cvr.Core.Editing.RoomChangeKind.Moved => (true, string.Empty),
        _ => change.Fields.Contains("save")
            ? (true, string.Empty)
            : (false, $"{change.Room} changed a field this build does not put back; revert the whole layout instead."),
    };

    /// <summary>The file the layout came from, and both sides of the comparison.</summary>
    private (string Against, Project Before, Project After) CompareWithFile(string? path)
    {
        Project after;
        string compared;

        lock (_gate)
        {
            after = Project ?? throw new SessionException("no_layout", "open a layout first.");
            compared = string.IsNullOrWhiteSpace(path) ? LayoutPath ?? string.Empty : System.IO.Path.GetFullPath(path);
        }

        if (string.IsNullOrWhiteSpace(compared))
        {
            throw new SessionException("no_diff_source", "the layout has no file to compare with.");
        }

        try
        {
            return (compared, ReadProject(compared), after);
        }
        catch (FileNotFoundException)
        {
            throw new SessionException("diff_file_missing", $"no file at '{compared}'", 404);
        }
        catch (Cvr.Core.Formats.LayoutFormatException error)
        {
            throw new SessionException("diff_file_unreadable", error.Message);
        }
        catch (Cvr.Core.Formats.ProjectFormatException error)
        {
            throw new SessionException("diff_file_unreadable", error.Message);
        }
    }

    /// <summary>The fields of one room, as the page shows them, or null when the room is not on that side.</summary>
    private static object? Snapshot(ProjectRoom? room) => room is null
        ? null
        : new
        {
            room.Name.Text,
            area = room.Name.Area,
            x = room.X,
            z = room.Z,
            save = room.Save,
            width = room.Details?.Width,
            height = room.Details?.Height,
            type = room.Details?.Type.ToString(),
            music = room.Details?.Music,
        };
}
