using Cvr.Core.Content;
using Cvr.Core.Model;

namespace Cvr.Core.Validation;

/// <summary>
/// Reads a layout and reports what is wrong with it. It never changes the layout,
/// the file or the base map. Rules follow the Map Builder's own checks where it
/// has one, so a layout the builder accepts does not get a false error here.
/// </summary>
public static class LayoutValidator
{
    /// <summary>
    /// Room size and doors only make sense with base map data, so those checks skip
    /// rooms without it. Package checks run only when a content index is given, that
    /// is when a game folder was named.
    /// </summary>
    public static ValidationReport Validate(ValidationInput input, AreaRegistry registry, RoomPool? pool = null, ContentIndex? content = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(registry);

        IReadOnlyList<ValidationRoom> rooms = input.Rooms;
        var findings = new List<Finding>();
        var names = new RoomName?[rooms.Count];

        for (int index = 0; index < rooms.Count; index++)
        {
            ValidationRoom room = rooms[index];

            if (RoomName.TryParse(room.Name, registry, out RoomName? name, out string? problem))
            {
                names[index] = name;
                continue;
            }

            findings.Add(new Finding(FindingCodes.NameInvalid, FindingLevel.Error, room.Name, room.Offset,
                $"the name does not follow the room name grammar: {problem}"));
        }

        CheckDuplicateNames(rooms, names, findings);
        Dictionary<(int X, int Z), int> cells = MapCells(rooms, findings);
        CheckDoors(rooms, cells, findings);
        CheckTransitions(rooms, names, cells, findings);
        CheckSaveFlags(rooms, names, findings);
        CheckAreas(rooms, names, registry, findings);
        CheckBaseData(rooms, pool, findings);
        CheckPackages(rooms, names, content, findings);
        CheckStartRoom(rooms, names, findings);

        findings.Sort(Compare);
        return new ValidationReport(findings);
    }

    private static void CheckDuplicateNames(IReadOnlyList<ValidationRoom> rooms, RoomName?[] names, List<Finding> findings)
    {
        var firstByName = new Dictionary<string, int>(StringComparer.Ordinal);

        for (int index = 0; index < rooms.Count; index++)
        {
            RoomName? name = names[index];
            if (name is null) continue;

            if (firstByName.TryGetValue(name.Text, out int first))
            {
                findings.Add(new Finding(FindingCodes.DuplicateName, FindingLevel.Error, rooms[index].Name, rooms[index].Offset,
                    $"the name is used twice; the first record is {Locate(rooms, first)}"));
                continue;
            }

            firstByName[name.Text] = index;
        }
    }

    /// <summary>Every footprint cell, mapped to the room that owns it.</summary>
    private static Dictionary<(int X, int Z), int> MapCells(IReadOnlyList<ValidationRoom> rooms, List<Finding> findings)
    {
        var cells = new Dictionary<(int X, int Z), int>();
        var reported = new HashSet<(int First, int Second)>();

        for (int index = 0; index < rooms.Count; index++)
        {
            ValidationRoom room = rooms[index];
            (int Width, int Height) size = SizeOf(room);

            for (int dx = 0; dx < size.Width; dx++)
            {
                for (int dz = 0; dz < size.Height; dz++)
                {
                    var cell = (room.X + dx, room.Z + dz);

                    if (!cells.TryGetValue(cell, out int owner))
                    {
                        cells[cell] = index;
                        continue;
                    }

                    (int First, int Second) pair = (Math.Min(index, owner), Math.Max(index, owner));
                    if (!reported.Add(pair)) continue;

                    ValidationRoom other = rooms[owner];
                    bool sameOrigin = room.X == other.X && room.Z == other.Z;

                    findings.Add(sameOrigin
                        ? new Finding(FindingCodes.DuplicateCell, FindingLevel.Error, room.Name, room.Offset,
                            $"the room starts on the same cell ({room.X}, {room.Z}) as {Locate(rooms, owner)}")
                        : new Finding(FindingCodes.RoomOverlap, FindingLevel.Error, room.Name, room.Offset,
                            $"the room covers cell ({cell.Item1}, {cell.Item2}), which {Locate(rooms, owner)} already owns"));
                }
            }
        }

        return cells;
    }

    private static void CheckDoors(IReadOnlyList<ValidationRoom> rooms, Dictionary<(int X, int Z), int> cells, List<Finding> findings)
    {
        for (int index = 0; index < rooms.Count; index++)
        {
            ValidationRoom room = rooms[index];
            RoomDetails? details = room.Details;
            if (details is null) continue;

            (int Width, int Height) size = SizeOf(room);
            int capacity = (size.Width + size.Height) * 2;

            if (details.Doors.Count > capacity)
            {
                findings.Add(new Finding(FindingCodes.TooManyDoors, FindingLevel.Error, room.Name, room.Offset,
                    $"the room has {details.Doors.Count} doors and a {size.Width}x{size.Height} room fits {capacity}"));
            }

            foreach (Door door in details.Doors)
            {
                if (door.OffsetX < 0 || door.OffsetX >= size.Width || door.OffsetZ < 0 || door.OffsetZ >= size.Height)
                {
                    findings.Add(new Finding(FindingCodes.DoorOutsideRoom, FindingLevel.Warning, room.Name, room.Offset,
                        $"the {door.Direction} door at ({door.OffsetX}, {door.OffsetZ}) sits outside a {size.Width}x{size.Height} room"));
                    continue;
                }

                (int X, int Z) target = door.Direction switch
                {
                    Direction.Right => (room.X + size.Width, room.Z + door.OffsetZ),
                    Direction.Left => (room.X - 1, room.Z + door.OffsetZ),
                    Direction.Up => (room.X + door.OffsetX, room.Z + size.Height),
                    _ => (room.X + door.OffsetX, room.Z - 1),
                };

                if (!cells.TryGetValue(target, out int otherIndex))
                {
                    findings.Add(new Finding(FindingCodes.DoorNoRoom, FindingLevel.Error, room.Name, room.Offset,
                        $"the {door.Direction} door at ({door.OffsetX}, {door.OffsetZ}) opens into cell ({target.X}, {target.Z}), where no room is"));
                    continue;
                }

                ValidationRoom other = rooms[otherIndex];

                if (other.Details is null)
                {
                    findings.Add(new Finding(FindingCodes.DoorUnmatched, FindingLevel.Warning, room.Name, room.Offset,
                        $"the {door.Direction} door faces {Locate(rooms, otherIndex)}, which has no base map data, so a door back cannot be checked"));
                    continue;
                }

                bool paired = other.Details.Doors.Any(candidate =>
                    candidate.Direction == Opposite(door.Direction)
                    && (door.Direction is Direction.Left or Direction.Right
                        ? other.Z + candidate.OffsetZ == room.Z + door.OffsetZ
                        : other.X + candidate.OffsetX == room.X + door.OffsetX));

                if (!paired)
                {
                    findings.Add(new Finding(FindingCodes.DoorUnmatched, FindingLevel.Warning, room.Name, room.Offset,
                        $"the {door.Direction} door faces {other.Name}, which has no door back at the same place"));
                }
            }
        }
    }

    private static void CheckTransitions(
        IReadOnlyList<ValidationRoom> rooms,
        RoomName?[] names,
        Dictionary<(int X, int Z), int> cells,
        List<Finding> findings)
    {
        for (int index = 0; index < rooms.Count; index++)
        {
            RoomName? name = names[index];
            if (name is null || name.Kind == RoomNameKind.Area) continue;

            ValidationRoom room = rooms[index];
            (int Width, int Height) size = SizeOf(room);
            var neighbours = new HashSet<int>();

            for (int dx = 0; dx < size.Width; dx++)
            {
                for (int dz = 0; dz < size.Height; dz++)
                {
                    AddNeighbour(dx - 1, dz);
                    AddNeighbour(dx + 1, dz);
                    AddNeighbour(dx, dz - 1);
                    AddNeighbour(dx, dz + 1);
                }
            }

            if (neighbours.Count < 2)
            {
                string others = neighbours.Count == 0
                    ? "no room"
                    : "only " + string.Join(", ", neighbours.Select(neighbour => rooms[neighbour].Name));

                findings.Add(new Finding(FindingCodes.TransitionNeighbours, FindingLevel.Warning, room.Name, room.Offset,
                    $"the transition room touches {others}; a transition should join two rooms"));
            }

            void AddNeighbour(int dx, int dz)
            {
                if (cells.TryGetValue((room.X + dx, room.Z + dz), out int owner) && owner != index)
                {
                    neighbours.Add(owner);
                }
            }
        }
    }

    private static void CheckSaveFlags(IReadOnlyList<ValidationRoom> rooms, RoomName?[] names, List<Finding> findings)
    {
        for (int index = 0; index < rooms.Count; index++)
        {
            ValidationRoom room = rooms[index];
            if (!room.Save) continue;

            bool odd = room.Details is not null
                ? room.Details.Type != RoomType.Normal
                : names[index]?.Kind is RoomNameKind.Transition or RoomNameKind.BareTransition;

            if (!odd) continue;

            string kind = room.Details is not null
                ? room.Details.Type.ToString()
                : "Transition";

            findings.Add(new Finding(FindingCodes.SaveRoomNotNormal, FindingLevel.Warning, room.Name, room.Offset,
                $"the save flag is set on a {kind} room; the game marks save rooms on normal rooms"));
        }
    }

    private static void CheckAreas(IReadOnlyList<ValidationRoom> rooms, RoomName?[] names, AreaRegistry registry, List<Finding> findings)
    {
        var groups = new List<(string Area, int First, int Count)>();

        for (int index = 0; index < names.Length; index++)
        {
            RoomName? name = names[index];
            if (name is null) continue;

            int existing = groups.FindIndex(group => string.Equals(group.Area, name.Area, StringComparison.Ordinal));
            if (existing < 0) groups.Add((name.Area, index, 1));
            else groups[existing] = (groups[existing].Area, groups[existing].First, groups[existing].Count + 1);
        }

        // The shipped counts only describe the castle the game ships. A map made
        // from nothing is a smaller castle on purpose, so the counts are compared
        // only when the layout has rooms in every area the game ships. A layout that
        // is missing a whole area still gets the per-area findings it deserves.
        bool complete = registry.Shipped.All(shipped => groups.Any(group => string.Equals(group.Area, shipped.Code, StringComparison.Ordinal)));

        foreach ((string area, int first, int count) in groups)
        {
            AreaDefinition? definition = registry.Find(area);
            if (definition is null) continue;

            if (!definition.InShippedGame)
            {
                findings.Add(new Finding(FindingCodes.AreaReserved, FindingLevel.Warning, rooms[first].Name, rooms[first].Offset,
                    $"{count} room(s) use the reserved area code '{area}'; the game ships no {area} rooms yet"));
                continue;
            }

            if (complete && count != definition.ShippedRooms)
            {
                findings.Add(new Finding(FindingCodes.AreaRoomCount, FindingLevel.Warning, rooms[first].Name, rooms[first].Offset,
                    $"the layout has {count} {area} room(s) and the game ships {definition.ShippedRooms}"));
            }
        }
    }

    private static void CheckBaseData(IReadOnlyList<ValidationRoom> rooms, RoomPool? pool, List<Finding> findings)
    {
        if (pool is null) return;

        foreach (ValidationRoom room in rooms)
        {
            if (room.Details is not null) continue;

            findings.Add(new Finding(FindingCodes.NoBaseData, FindingLevel.Warning, room.Name, room.Offset,
                "the room has no base map data, so its size, doors and music are unknown"));
        }
    }

    /// <summary>The room a layout uses must have a level package in the game folder.</summary>
    private static void CheckPackages(IReadOnlyList<ValidationRoom> rooms, RoomName?[] names, ContentIndex? content, List<Finding> findings)
    {
        if (content is null) return;

        for (int index = 0; index < rooms.Count; index++)
        {
            RoomName? name = names[index];
            if (name is null || content.HasPackageFor(name)) continue;

            findings.Add(new Finding(FindingCodes.RoomPackageMissing, FindingLevel.Error, rooms[index].Name, rooms[index].Offset,
                $"the game folder has no package for this room; expected {content.PackagePathFor(name)}"));
        }
    }

    private static void CheckStartRoom(IReadOnlyList<ValidationRoom> rooms, RoomName?[] names, List<Finding> findings)
    {
        if (rooms.Count == 0)
        {
            findings.Add(new Finding(FindingCodes.EmptyLayout, FindingLevel.Warning, string.Empty, null,
                "the layout has no rooms"));
            return;
        }

        bool hasStart = names.Any(name => name is not null && string.Equals(name.Text, "STR_000", StringComparison.Ordinal));

        if (!hasStart)
        {
            findings.Add(new Finding(FindingCodes.StartRoomMissing, FindingLevel.Error, rooms[0].Name, rooms[0].Offset,
                "the layout has no STR_000 start room"));
        }
    }

    private static (int Width, int Height) SizeOf(ValidationRoom room) =>
        (Math.Max(1, room.Details?.Width ?? 1), Math.Max(1, room.Details?.Height ?? 1));

    private static Direction Opposite(Direction direction) => direction switch
    {
        Direction.Left => Direction.Right,
        Direction.Right => Direction.Left,
        Direction.Up => Direction.Down,
        _ => Direction.Up,
    };

    private static string Locate(IReadOnlyList<ValidationRoom> rooms, int index) =>
        rooms[index].Offset is { } offset ? $"{rooms[index].Name} at offset {offset}" : $"{rooms[index].Name} (rooms[{index}])";

    private static int Compare(Finding left, Finding right)
    {
        int byLevel = left.Level.CompareTo(right.Level);
        if (byLevel != 0) return byLevel;

        int byOffset = (left.Offset ?? int.MaxValue).CompareTo(right.Offset ?? int.MaxValue);
        if (byOffset != 0) return byOffset;

        int byCode = string.CompareOrdinal(left.Code, right.Code);
        return byCode != 0 ? byCode : string.CompareOrdinal(left.RoomName, right.RoomName);
    }
}
