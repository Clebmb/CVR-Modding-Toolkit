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

    /// <summary>
    /// Copy a room: same area and save flag, the next free name in that area, and
    /// the nearest free cell to the room it copies. The base map fills in the size
    /// and doors of the new room when it knows that name.
    /// </summary>
    public static Project Duplicate(Project project, string roomName, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom source = Find(project, roomName);

        int index = FirstFreeIndex(project, source.Name.Area)
            ?? throw new LayoutEditException($"area {source.Name.Area} has no free index left: 0 to {RoomName.MaxIndex} are all used.");

        RoomName name = RoomName.ForArea(source.Name.Area, index);
        RoomDetails? details = pool.TryGet(name.Text, out ProjectRoom baseRoom) ? baseRoom.Details : null;
        var (x, z) = FreeCellNear(project, source, details);
        var rooms = new List<ProjectRoom>(project.Rooms)
        {
            new(name, x, z, source.Save, details),
        };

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

    /// <summary>
    /// The room that already covers the cell this room would take, or null when
    /// the cell is free. A room keeps its own footprint, so a 2 by 2 room needs
    /// all four cells free.
    /// </summary>
    public static ProjectRoom? Occupant(Project project, string roomName, int x, int z)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom mover = Find(project, roomName);
        int width = mover.Details?.Width ?? 1;
        int height = mover.Details?.Height ?? 1;

        foreach (ProjectRoom room in project.Rooms)
        {
            if (ReferenceEquals(room, mover) || string.Equals(room.Name.Text, mover.Name.Text, StringComparison.Ordinal)) continue;

            int otherWidth = room.Details?.Width ?? 1;
            int otherHeight = room.Details?.Height ?? 1;

            if (x < room.X + otherWidth && room.X < x + width && z < room.Z + otherHeight && room.Z < z + height) return room;
        }

        return null;
    }

    public static ProjectRoom Find(Project project, string roomName)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(roomName);

        ProjectRoom? room = project.Rooms.FirstOrDefault(candidate => string.Equals(candidate.Name.Text, roomName, StringComparison.Ordinal));

        return room ?? throw new LayoutEditException($"the layout has no room named '{roomName}'.");
    }

    /// <summary>
    /// The first cell with room for the copy, looking outward from the room it
    /// copies: one cell out, then two, and so on. A room keeps its own footprint,
    /// so a 4 by 3 room needs 12 free cells.
    /// </summary>
    private static (int X, int Z) FreeCellNear(Project project, ProjectRoom source, RoomDetails? details)
    {
        var taken = new HashSet<(int X, int Z)>();

        foreach (ProjectRoom room in project.Rooms)
        {
            int width = room.Details?.Width ?? 1;
            int height = room.Details?.Height ?? 1;

            for (int x = room.X; x < room.X + width; x++)
            {
                for (int z = room.Z; z < room.Z + height; z++)
                {
                    taken.Add((x, z));
                }
            }
        }

        int ownWidth = details?.Width ?? 1;
        int ownHeight = details?.Height ?? 1;

        for (int radius = 1; radius <= 256; radius++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius) continue;

                    int x = source.X + dx;
                    int z = source.Z + dz;
                    bool free = true;

                    for (int cx = x; cx < x + ownWidth && free; cx++)
                    {
                        for (int cz = z; cz < z + ownHeight; cz++)
                        {
                            if (taken.Contains((cx, cz)))
                            {
                                free = false;
                                break;
                            }
                        }
                    }

                    if (free) return (x, z);
                }
            }
        }

        throw new LayoutEditException("the layout is full: there is no free cell next to this room.");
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
