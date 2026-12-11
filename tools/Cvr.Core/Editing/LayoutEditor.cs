using Cvr.Core.Content;
using Cvr.Core.Model;

namespace Cvr.Core.Editing;

/// <summary>
/// Edits a project document: move a room, add a room, remove a room, set or clear
/// a save room flag. Each call returns a new project and leaves the one it was
/// given alone, so a caller can compare the two or throw the edit away.
/// </summary>
public static class LayoutEditor
{
    /// <summary>Put a room's origin on a cell. A move to the same cell changes nothing.</summary>
    public static Project Move(Project project, string roomName, int x, int z)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom room = Find(project, roomName);
        var rooms = new List<ProjectRoom>(project.Rooms);

        rooms[rooms.IndexOf(room)] = room with { X = x, Z = z };

        return new Project(rooms, project.SourceLayout);
    }

    /// <summary>
    /// Add a room for an area on a cell. The name is the area code and the first
    /// free index from 0 up, the same rule as the Map Builder. The base map fills
    /// in the room's size and doors when it knows the room.
    /// </summary>
    public static Project Add(Project project, string area, int x, int z, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentException.ThrowIfNullOrWhiteSpace(area);

        if (registry.Find(area) is null)
        {
            throw new LayoutEditException($"'{area}' is not an area code; cvr areas lists the 14 codes.");
        }

        int index = FirstFreeIndex(project, area)
            ?? throw new LayoutEditException($"area {area} has no free index left: 0 to {RoomName.MaxIndex} are all used.");

        RoomName name = RoomName.ForArea(area, index);
        RoomDetails? details = pool.TryGet(name.Text, out ProjectRoom baseRoom) ? baseRoom.Details : null;

        var rooms = new List<ProjectRoom>(project.Rooms)
        {
            new(name, x, z, false, details),
        };

        return new Project(rooms, project.SourceLayout);
    }

    /// <summary>Remove a room by name.</summary>
    public static Project Remove(Project project, string roomName)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom room = Find(project, roomName);
        var rooms = new List<ProjectRoom>(project.Rooms);

        rooms.Remove(room);

        return new Project(rooms, project.SourceLayout);
    }

    /// <summary>Set or clear the save room flag.</summary>
    public static Project SetSave(Project project, string roomName, bool save)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom room = Find(project, roomName);
        var rooms = new List<ProjectRoom>(project.Rooms);

        rooms[rooms.IndexOf(room)] = room with { Save = save };

        return new Project(rooms, project.SourceLayout);
    }

    public static ProjectRoom Find(Project project, string roomName)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom? room = project.Rooms.FirstOrDefault(candidate => string.Equals(candidate.Name.Text, roomName, StringComparison.Ordinal));

        return room ?? throw new LayoutEditException($"the layout has no room named '{roomName}'.");
    }

    private static int? FirstFreeIndex(Project project, string area)
    {
        var taken = new HashSet<int>();

        foreach (ProjectRoom room in project.Rooms)
        {
            if (string.Equals(room.Name.Area, area, StringComparison.Ordinal)) taken.Add(room.Name.Index);
        }

        for (int index = 0; index <= RoomName.MaxIndex; index++)
        {
            if (!taken.Contains(index)) return index;
        }

        return null;
    }
}
