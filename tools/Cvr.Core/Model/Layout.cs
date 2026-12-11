namespace Cvr.Core.Model;

/// <summary>A run layout as read from a <c>.cvr</c> file.</summary>
public sealed class Layout
{
    public Layout(string sourcePath, int byteLength, IReadOnlyList<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(rooms);

        SourcePath = sourcePath;
        ByteLength = byteLength;
        Rooms = rooms;

        Areas = rooms
            .GroupBy(room => room.Area)
            .Select(group => new AreaCount(group.Key, group.Count()))
            .OrderByDescending(area => area.Rooms)
            .ThenBy(area => area.Area, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Path or label this layout was read from.</summary>
    public string SourcePath { get; }

    /// <summary>Size of the source file in bytes.</summary>
    public int ByteLength { get; }

    /// <summary>Rooms in file order. The file order is the order the game sees.</summary>
    public IReadOnlyList<Room> Rooms { get; }

    /// <summary>Rooms per area, largest area first, then by area code.</summary>
    public IReadOnlyList<AreaCount> Areas { get; }

    public int RoomCount => Rooms.Count;

    public int SaveRoomCount => Rooms.Count(room => room.SaveRoom);

    public Room? FirstRoom => Rooms.Count == 0 ? null : Rooms[0];

    public Room? LastRoom => Rooms.Count == 0 ? null : Rooms[^1];
}

/// <summary>How many rooms a layout holds for one area code.</summary>
public sealed record AreaCount(string Area, int Rooms);
