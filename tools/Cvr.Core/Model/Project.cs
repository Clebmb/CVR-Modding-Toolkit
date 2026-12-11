namespace Cvr.Core.Model;

/// <summary>One room of a project: its name, where it sits, and what it holds.</summary>
/// <param name="Name">Parsed name. The name grammar is checked before a room can exist here.</param>
/// <param name="X">Grid X of the room origin.</param>
/// <param name="Z">Grid Z of the room origin.</param>
/// <param name="Save">True for a save room.</param>
/// <param name="Details">Base map data for this room, or null when the base map has no such room.</param>
public sealed record ProjectRoom(RoomName Name, int X, int Z, bool Save, RoomDetails? Details);

/// <summary>
/// A layout as a project: the same rooms and positions a <c>.cvr</c> file holds,
/// plus the room details the base map supplies. This is the document the JSON
/// format stores and the thing every later phase edits.
/// </summary>
public sealed class Project
{
    public const string Format = "cvr-project";

    public const int FormatVersion = 1;

    public Project(IReadOnlyList<ProjectRoom> rooms, string? sourceLayout = null, string? seed = null)
    {
        ArgumentNullException.ThrowIfNull(rooms);

        Rooms = rooms;
        SourceLayout = sourceLayout;
        Seed = seed;
        Areas = rooms
            .GroupBy(room => room.Name.Area)
            .Select(group => new AreaCount(group.Key, group.Count()))
            .OrderByDescending(area => area.Rooms)
            .ThenBy(area => area.Area, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Rooms in file order.</summary>
    public IReadOnlyList<ProjectRoom> Rooms { get; }

    /// <summary>Name of the layout file this project came from, when it came from one.</summary>
    public string? SourceLayout { get; }

    /// <summary>
    /// The seed text the game would start this layout from: the layout file name
    /// it stores in the save. Null when the project has no seed, which means the
    /// toolkit made no claim about how the game would build it.
    /// </summary>
    public string? Seed { get; }

    /// <summary>Rooms per area, largest first, then by area code.</summary>
    public IReadOnlyList<AreaCount> Areas { get; }

    public int RoomCount => Rooms.Count;

    public int SaveRoomCount => Rooms.Count(room => room.Save);

    /// <summary>Rooms the base map knows nothing about.</summary>
    public int RoomsWithoutDetails => Rooms.Count(room => room.Details is null);
}
