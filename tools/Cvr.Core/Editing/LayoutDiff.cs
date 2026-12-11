using Cvr.Core.Model;

namespace Cvr.Core.Editing;

/// <summary>What happened to one room between two layouts.</summary>
public enum RoomChangeKind
{
    Added,
    Removed,
    Moved,
    Changed,
}

/// <summary>
/// One difference between two layouts: a room that appeared, went away, moved,
/// or stayed put with a field that changed.
/// </summary>
/// <param name="Kind">Added, Removed, Moved or Changed.</param>
/// <param name="Room">Room name.</param>
/// <param name="FromX">Cell X before, null for an added room.</param>
/// <param name="FromZ">Cell Z before, null for an added room.</param>
/// <param name="ToX">Cell X after, null for a removed room.</param>
/// <param name="ToZ">Cell Z after, null for a removed room.</param>
/// <param name="Fields">Fields that changed, for example <c>save</c>. Empty for added and removed rooms.</param>
public sealed record RoomChange(
    RoomChangeKind Kind,
    string Room,
    int? FromX,
    int? FromZ,
    int? ToX,
    int? ToZ,
    IReadOnlyList<string> Fields)
{
    /// <summary>One line a person can read.</summary>
    public string Describe() => Kind switch
    {
        RoomChangeKind.Added => $"{Room} added at ({ToX}, {ToZ})",
        RoomChangeKind.Removed => $"{Room} removed from ({FromX}, {FromZ})",
        RoomChangeKind.Moved => $"{Room} moved from ({FromX}, {FromZ}) to ({ToX}, {ToZ})",
        _ => $"{Room} changed: {string.Join(", ", Fields)}",
    };
}

/// <summary>Every difference between two layouts, with counts per kind.</summary>
public sealed record LayoutDiffResult(IReadOnlyList<RoomChange> Changes)
{
    public static LayoutDiffResult Empty { get; } = new(Array.Empty<RoomChange>());

    public int Added => Changes.Count(change => change.Kind == RoomChangeKind.Added);

    public int Removed => Changes.Count(change => change.Kind == RoomChangeKind.Removed);

    public int Moved => Changes.Count(change => change.Kind == RoomChangeKind.Moved);

    public int Changed => Changes.Count(change => change.Kind == RoomChangeKind.Changed);

    public bool IsEmpty => Changes.Count == 0;

    public int Total => Changes.Count;
}

/// <summary>
/// Compares two layouts, room by room, and says what changed. The caller decides
/// which side is "before": the page compares what is on disk with what it holds.
/// </summary>
public static class LayoutDiff
{
    public static LayoutDiffResult Compare(Project before, Project after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        return Compare(before.Rooms, after.Rooms);
    }

    /// <summary>Compare two room lists by name. Order is not a difference; a move is.</summary>
    public static LayoutDiffResult Compare(IReadOnlyList<ProjectRoom> before, IReadOnlyList<ProjectRoom> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var previous = before.ToDictionary(room => room.Name.Text, StringComparer.Ordinal);
        var changes = new List<RoomChange>();

        foreach (ProjectRoom room in after)
        {
            if (!previous.TryGetValue(room.Name.Text, out ProjectRoom? was))
            {
                changes.Add(new RoomChange(RoomChangeKind.Added, room.Name.Text, null, null, room.X, room.Z, Array.Empty<string>()));
                continue;
            }

            var fields = new List<string>();

            if (was.Save != room.Save) fields.Add("save");

            if (was.X != room.X || was.Z != room.Z)
            {
                changes.Add(new RoomChange(RoomChangeKind.Moved, room.Name.Text, was.X, was.Z, room.X, room.Z, fields));
            }
            else if (fields.Count > 0)
            {
                changes.Add(new RoomChange(RoomChangeKind.Changed, room.Name.Text, was.X, was.Z, room.X, room.Z, fields));
            }
        }

        var present = after.Select(room => room.Name.Text).ToHashSet(StringComparer.Ordinal);

        foreach (ProjectRoom room in before)
        {
            if (!present.Contains(room.Name.Text))
            {
                changes.Add(new RoomChange(RoomChangeKind.Removed, room.Name.Text, room.X, room.Z, null, null, Array.Empty<string>()));
            }
        }

        return changes.Count == 0 ? LayoutDiffResult.Empty : new LayoutDiffResult(changes);
    }
}
