using Cvr.Core.Model;

namespace Cvr.Core.Authoring;

/// <summary>
/// The size and the doors of a room a person makes up, instead of the size and
/// doors the base map keeps for a room the game ships. A room with a spec gets
/// exactly the doors the spec names, so a new map can hold one door per room and
/// no door has to face nothing.
/// </summary>
/// <param name="Width">Room width in tiles, at least 1.</param>
/// <param name="Height">Room height in tiles, at least 1.</param>
/// <param name="Doors">Doors, in the order they should be written.</param>
public sealed record RoomSpec(int Width, int Height, IReadOnlyList<Door> Doors)
{
    /// <summary>A plain room: normal type, no music, no flags, with the doors given.</summary>
    public static RoomSpec With(int width, int height, params Door[] doors)
    {
        if (width < 1 || height < 1)
        {
            throw new ArgumentException("a room is at least 1 tile wide and 1 tile high.", nameof(width));
        }

        foreach (Door door in doors ?? Array.Empty<Door>())
        {
            if (door.OffsetX < 0 || door.OffsetX >= width || door.OffsetZ < 0 || door.OffsetZ >= height)
            {
                throw new ArgumentException($"a {door.Direction} door at ({door.OffsetX}, {door.OffsetZ}) is outside a {width}x{height} room.", nameof(doors));
            }
        }

        return new RoomSpec(width, height, doors ?? Array.Empty<Door>());
    }

    /// <summary>A room with one door in the middle of the side named.</summary>
    public static RoomSpec OneDoor(int width, int height, Direction side) => With(width, height, DoorOn(width, height, side));

    /// <summary>The door in the middle of one side of a room of this size.</summary>
    public static Door DoorOn(int width, int height, Direction side) => side switch
    {
        Direction.Right => new Door(width - 1, height / 2, Direction.Right),
        Direction.Left => new Door(0, height / 2, Direction.Left),
        Direction.Up => new Door(width / 2, height - 1, Direction.Up),
        _ => new Door(width / 2, 0, Direction.Down),
    };

    /// <summary>The details a project room keeps: the entered size and doors, and quiet defaults.</summary>
    public RoomDetails ToDetails() => new(Width, Height, RoomType.Normal, Doors, "None", 0, false, false);
}
