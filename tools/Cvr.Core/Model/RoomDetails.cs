namespace Cvr.Core.Model;

/// <summary>Kind of room, as the Map Builder stores it.</summary>
public enum RoomType
{
    Normal,
    Boss,
    Transition,
}

/// <summary>Door side, as the Map Builder stores it.</summary>
public enum Direction
{
    Left,
    Right,
    Down,
    Up,
}

/// <summary>One door of a room: where it sits inside the room, and which side.</summary>
/// <param name="OffsetX">Door X inside the room, in tiles.</param>
/// <param name="OffsetZ">Door Z inside the room, in tiles.</param>
/// <param name="Direction">The side the door is on.</param>
public sealed record Door(int OffsetX, int OffsetZ, Direction Direction);

/// <summary>
/// Everything the Map Builder knows about a room that a <c>.cvr</c> file does not
/// hold: its size, its type, its doors, its music, its time limit and its flags.
/// A layout record carries only name, grid position and the save flag, so these
/// details come from the base map by room name.
/// </summary>
/// <param name="Width">Room width in tiles.</param>
/// <param name="Height">Room height in tiles.</param>
/// <param name="Type">Normal, boss or transition.</param>
/// <param name="Doors">Doors, in the order the base map lists them.</param>
/// <param name="Music">Music id, for example <c>BGM_13thStreet</c>, or <c>None</c>.</param>
/// <param name="TimeLimit">Time limit in minutes.</param>
/// <param name="NoGimmicks">True when the room never gets a random gimmick.</param>
/// <param name="Endgame">True for a room that ends the run.</param>
public sealed record RoomDetails(
    int Width,
    int Height,
    RoomType Type,
    IReadOnlyList<Door> Doors,
    string Music,
    int TimeLimit,
    bool NoGimmicks,
    bool Endgame);
