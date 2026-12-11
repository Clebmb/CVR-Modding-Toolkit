namespace Cvr.Core.Model;

/// <summary>
/// One record of a run layout file: a room, where its grid origin sits on the
/// castle map, and whether it is a save room.
/// </summary>
public sealed class Room
{
    public Room(string name, int x, int z, bool saveRoom, int offsetInFile)
    {
        Name = name;
        X = x;
        Z = z;
        SaveRoom = saveRoom;
        OffsetInFile = offsetInFile;
    }

    /// <summary>Room name as written in the file, for example <c>DAC_007</c> or <c>Transition.3</c>.</summary>
    public string Name { get; }

    /// <summary>Grid X of the room origin.</summary>
    public int X { get; }

    /// <summary>Grid Z of the room origin.</summary>
    public int Z { get; }

    /// <summary>True when the game marks this room as a save room.</summary>
    public bool SaveRoom { get; }

    /// <summary>Byte offset of this record in the file, for error messages.</summary>
    public int OffsetInFile { get; }

    /// <summary>Area code, or <c>Transition</c> for transition rooms.</summary>
    public string Area => RoomNames.AreaOf(Name);

    public override string ToString() => $"{Name} ({X}, {Z}){(SaveRoom ? " save" : string.Empty)}";
}
