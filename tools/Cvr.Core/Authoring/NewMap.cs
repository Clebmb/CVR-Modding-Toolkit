using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Model;
using Cvr.Core.Validation;

namespace Cvr.Core.Authoring;

/// <summary>
/// Build a layout from nothing: one empty file, then rooms one at a time. The name
/// rules, the next free name and the nearest free cell are the editor's own rules,
/// so a map made here is the same shape as a map made by hand in the page.
/// </summary>
public static class NewMap
{
    /// <summary>The extension every layout file uses.</summary>
    public const string Extension = ".cvr";

    /// <summary>A layout with no rooms at all, ready for the first one.</summary>
    public static Project Create(string fileName)
    {
        string name = CheckFileName(fileName);

        return new Project(Array.Empty<ProjectRoom>(), name);
    }

    /// <summary>
    /// A layout file name: one name, ending in <c>.cvr</c>, with no folder in it.
    /// Returns the cleaned name so a caller can use it.
    /// </summary>
    public static string CheckFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new LayoutEditException("name the new map, for example NEW_000.cvr.");
        }

        string name = fileName.Trim();

        if (name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
        {
            throw new LayoutEditException($"'{name}' is a path, not a file name. Use a name like NEW_000.cvr.");
        }

        if (!name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new LayoutEditException($"'{name}' is not a layout file name; it ends in {Extension}.");
        }

        if (name.Length <= Extension.Length)
        {
            throw new LayoutEditException($"'{name}' has no name before {Extension}.");
        }

        return name;
    }

    /// <summary>
    /// Refuse a name whose file is already in the Maps folder, so a shipped layout
    /// is never replaced by a new empty one.
    /// </summary>
    public static void RefuseExisting(string fileName, string mapsFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapsFolder);

        string name = CheckFileName(fileName);

        if (File.Exists(System.IO.Path.Combine(mapsFolder, name)))
        {
            throw new LayoutEditException($"'{name}' is already in {mapsFolder}; pick another name, so the file that is there is kept.");
        }
    }

    /// <summary>
    /// Add a room to an area on a cell. The name is the area code and the first
    /// free number, as the editor does it. A spec gives the size and the doors; with
    /// no spec the base map fills them in when it knows the name.
    /// </summary>
    public static Project Add(Project project, string area, int x, int z, RoomSpec? spec, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(pool);

        if (registry.Find(area) is null)
        {
            throw new LayoutEditException($"'{area}' is not an area code; cvr areas lists the 14 codes.");
        }

        int index = LayoutEditor.NextFreeIndex(project, area)
            ?? throw new LayoutEditException($"area {area} has no free index left: 0 to {RoomName.MaxIndex} are all used.");

        RoomName name = RoomName.ForArea(area, index);
        RoomDetails? details = spec is not null
            ? spec.ToDetails()
            : pool.TryGet(name.Text, out ProjectRoom baseRoom) ? baseRoom.Details : null;

        if (LayoutEditor.OccupantAt(project, x, z, details?.Width ?? 1, details?.Height ?? 1) is { } blocking)
        {
            throw new LayoutEditException($"the room would cover cells {blocking.Name.Text} already owns at ({blocking.X}, {blocking.Z}); pick another cell.");
        }

        return LayoutEditor.Place(project, name, x, z, false, details);
    }

    /// <summary>
    /// Add a room on the nearest free cell to the cell given. The cell rule is the
    /// one a copy uses, so a person can drop rooms without reading the map first.
    /// </summary>
    public static Project AddNearest(Project project, string area, int x, int z, RoomSpec? spec, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);

        (int width, int height) = SizeFor(project, area, spec, pool);
        (int freeX, int freeZ) = LayoutEditor.NearestFreeCell(project, x, z, width, height);

        return Add(project, area, freeX, freeZ, spec, registry, pool);
    }

    /// <summary>
    /// Put a new room next to an existing one and pair their doors in one step, so
    /// the new door never faces nothing. The room is placed so that one door of the
    /// room named and one door of the new room meet on the same cell.
    /// </summary>
    public static Project Pair(Project project, string fromRoom, Direction side, string area, RoomSpec? spec, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(pool);

        ProjectRoom source = LayoutEditor.Find(project, fromRoom);
        RoomDetails sourceDetails = source.Details
            ?? throw new LayoutEditException($"{source.Name.Text} has no base map data, so it has no doors to pair. Give it doors when you add it.");

        Door[] outward = sourceDetails.Doors.Where(door => door.Direction == side).ToArray();

        if (outward.Length == 0)
        {
            throw new LayoutEditException(
                $"{source.Name.Text} has no door on its {Name(side)} side, so a room there would face a wall and the door would open into cell where no room is. Add a door on that side first.");
        }

        int index = LayoutEditor.NextFreeIndex(project, area)
            ?? throw new LayoutEditException($"area {area} has no free index left: 0 to {RoomName.MaxIndex} are all used.");

        RoomName name = RoomName.ForArea(area, index);
        RoomDetails details = spec is not null
            ? spec.ToDetails()
            : pool.TryGet(name.Text, out ProjectRoom baseRoom) ? baseRoom.Details!
            // A name the base map does not know gets one door facing the room it joins.
            : RoomSpec.OneDoor(1, 1, Opposite(side)).ToDetails();

        Door[] inward = details.Doors.Where(door => door.Direction == Opposite(side)).ToArray();

        if (inward.Length == 0)
        {
            throw new LayoutEditException(
                $"{name.Text} has no {Name(Opposite(side))} door, so its {Name(side)} side would have nothing to meet {source.Name.Text}. Give the new room a door on that side.");
        }

        ProjectRoom? blocked = null;

        foreach (Door mine in outward)
        {
            foreach (Door theirs in inward)
            {
                (int x, int z) = OriginFor(source, sourceDetails, mine, side, theirs, details);

                if (LayoutEditor.OccupantAt(project, x, z, details.Width, details.Height) is { } occupant)
                {
                    blocked ??= occupant;
                    continue;
                }

                Project paired = LayoutEditor.Place(project, name, x, z, false, details);

                // The pair is made by arithmetic, so this check is the proof: the two
                // doors must land on the same cell as the validator reads them.
                if (!DoorsMeet(x, z, theirs, source, mine))
                {
                    throw new LayoutEditException(
                        $"the {Name(side)} door of {source.Name.Text} could not be paired with a door of {name.Text}; give the new room a door on the {Name(Opposite(side))} side.");
                }

                return paired;
            }
        }

        throw new LayoutEditException(
            blocked is null
                ? $"there is no cell beside {source.Name.Text} on its {Name(side)} side that a {details.Width}x{details.Height} room fits in."
                : $"the room would cover cell ({blocked.X}, {blocked.Z}), which {blocked.Name.Text} already owns. Move that room, or pair on another side.");
    }

    /// <summary>Every finding for a project, with the same rules the page and the validator use.</summary>
    public static ValidationReport Check(Project project, AreaRegistry registry, RoomPool pool)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);

        return LayoutValidator.Validate(ValidationInput.FromProject(project), registry, pool);
    }

    /// <summary>
    /// Refuse the map when the validator finds anything, and say the first thing it
    /// found. A new map that misses its start room, or leaves a door facing nothing,
    /// stops here.
    /// </summary>
    public static void RequireClean(Project project, AreaRegistry registry, RoomPool pool)
    {
        ValidationReport report = Check(project, registry, pool);

        if (report.IsClean) return;

        Finding first = report.Findings[0];

        throw new LayoutEditException($"{first.Code}: {first.Message}");
    }

    private static (int Width, int Height) SizeFor(Project project, string area, RoomSpec? spec, RoomPool pool)
    {
        if (spec is not null) return (spec.Width, spec.Height);

        int? index = LayoutEditor.NextFreeIndex(project, area);

        if (index is not null && pool.TryGet(RoomName.ForArea(area, index.Value).Text, out ProjectRoom baseRoom) && baseRoom.Details is not null)
        {
            return (baseRoom.Details.Width, baseRoom.Details.Height);
        }

        return (1, 1);
    }

    private static (int X, int Z) OriginFor(ProjectRoom source, RoomDetails sourceDetails, Door mine, Direction side, Door theirs, RoomDetails details)
    {
        int sourceWidth = Math.Max(1, sourceDetails.Width);
        int sourceHeight = Math.Max(1, sourceDetails.Height);

        return side switch
        {
            Direction.Right => (source.X + sourceWidth, source.Z + mine.OffsetZ - theirs.OffsetZ),
            Direction.Left => (source.X - details.Width, source.Z + mine.OffsetZ - theirs.OffsetZ),
            Direction.Up => (source.X + mine.OffsetX - theirs.OffsetX, source.Z + sourceHeight),
            _ => (source.X + mine.OffsetX - theirs.OffsetX, source.Z - details.Height),
        };
    }

    /// <summary>
    /// True when the door of the room named and the door of the room across from it
    /// both sit on the shared cell, which is the rule the validator reads.
    /// </summary>
    private static bool DoorsMeet(int x, int z, Door theirs, ProjectRoom source, Door mine)
    {
        int mineX = x + theirs.OffsetX;
        int mineZ = z + theirs.OffsetZ;
        bool sideBySide = sideBySideOf(theirs.Direction);

        int otherX = source.X + mine.OffsetX;
        int otherZ = source.Z + mine.OffsetZ;

        return sideBySide
            ? mineZ == otherZ && mine.Direction == Opposite(theirs.Direction)
            : mineX == otherX && mine.Direction == Opposite(theirs.Direction);

        static bool sideBySideOf(Direction direction) => direction is Direction.Left or Direction.Right;
    }

    private static Direction Opposite(Direction direction) => direction switch
    {
        Direction.Left => Direction.Right,
        Direction.Right => Direction.Left,
        Direction.Up => Direction.Down,
        _ => Direction.Up,
    };

    private static string Name(Direction side) => side switch
    {
        Direction.Left => "left",
        Direction.Right => "right",
        Direction.Up => "up",
        _ => "down",
    };
}
