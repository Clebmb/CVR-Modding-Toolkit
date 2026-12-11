using Cvr.Core.Content;
using Cvr.Core.Model;

namespace Cvr.Core.Validation;

/// <summary>One room as the validator sees it.</summary>
/// <param name="Name">Name as written, not parsed.</param>
/// <param name="X">Grid X.</param>
/// <param name="Z">Grid Z.</param>
/// <param name="Save">Save room flag.</param>
/// <param name="Details">Base map data, or null when none is known.</param>
/// <param name="Offset">Byte offset of the record in a layout file, or null.</param>
public sealed record ValidationRoom(string Name, int X, int Z, bool Save, RoomDetails? Details, int? Offset);

/// <summary>
/// What gets validated: a layout file, a project document, or anything else that
/// can describe rooms. The validator reads this and never touches the source.
/// </summary>
public sealed class ValidationInput
{
    public ValidationInput(string source, IReadOnlyList<ValidationRoom> rooms)
    {
        Source = source;
        Rooms = rooms;
    }

    public string Source { get; }

    public IReadOnlyList<ValidationRoom> Rooms { get; }

    /// <summary>A layout as read from a file, with the base map filling in room details.</summary>
    public static ValidationInput FromLayout(Layout layout, RoomPool? pool)
    {
        ArgumentNullException.ThrowIfNull(layout);

        var rooms = new ValidationRoom[layout.RoomCount];

        for (int index = 0; index < rooms.Length; index++)
        {
            Room room = layout.Rooms[index];
            RoomDetails? details = pool is not null && pool.TryGet(room.Name, out ProjectRoom baseRoom) ? baseRoom.Details : null;

            rooms[index] = new ValidationRoom(room.Name, room.X, room.Z, room.SaveRoom, details, room.OffsetInFile);
        }

        return new ValidationInput(layout.SourcePath, rooms);
    }

    /// <summary>A project document. It has no byte offsets.</summary>
    public static ValidationInput FromProject(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var rooms = new ValidationRoom[project.RoomCount];

        for (int index = 0; index < rooms.Length; index++)
        {
            ProjectRoom room = project.Rooms[index];
            rooms[index] = new ValidationRoom(room.Name.Text, room.X, room.Z, room.Save, room.Details, null);
        }

        return new ValidationInput(project.SourceLayout ?? "<project>", rooms);
    }
}
