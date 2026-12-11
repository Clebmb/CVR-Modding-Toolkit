using Cvr.Core.Content;
using Cvr.Core.Model;

namespace Cvr.Core.Formats;

/// <summary>A room of a layout that could not be placed in a project, and why.</summary>
/// <param name="RoomName">The name exactly as the layout file spells it.</param>
/// <param name="X">Grid X of the room, so a person can find it.</param>
/// <param name="Z">Grid Z of the room.</param>
/// <param name="Reason">What is wrong with the name.</param>
public sealed record ProjectProblem(string RoomName, int X, int Z, string Reason);

/// <summary>What a conversion produced, and what it could not place.</summary>
public sealed class ConversionReport
{
    public ConversionReport(Project project, IReadOnlyList<ProjectProblem> problems, int roomsWithDetails, IReadOnlyList<string> roomsWithoutDetails)
    {
        Project = project;
        Problems = problems;
        RoomsWithDetails = roomsWithDetails;
        RoomsWithoutDetails = roomsWithoutDetails;
    }

    public Project Project { get; }

    /// <summary>Rooms whose name does not follow the grammar. Empty when the file is placeable.</summary>
    public IReadOnlyList<ProjectProblem> Problems { get; }

    /// <summary>Rooms the base map has an entry for.</summary>
    public int RoomsWithDetails { get; }

    /// <summary>Names the grammar accepts but the base map does not hold.</summary>
    public IReadOnlyList<string> RoomsWithoutDetails { get; }

    /// <summary>True when no room was rejected, so the project can be written.</summary>
    public bool CanWrite => Problems.Count == 0;
}

/// <summary>
/// Moves between the three shapes: a <c>.cvr</c> layout, a project, and the base
/// map. The room name grammar is applied here for both directions, and for the
/// project document, through <see cref="RoomName.TryParse"/>.
/// </summary>
public static class ProjectConverter
{
    /// <summary>
    /// Expands a layout into a project. Positions and save flags come from the
    /// layout; sizes, doors, music and flags come from the base map, by name.
    /// </summary>
    public static ConversionReport FromLayout(Layout layout, AreaRegistry registry, RoomPool? pool)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(registry);

        var rooms = new List<ProjectRoom>(layout.RoomCount);
        var problems = new List<ProjectProblem>();
        var withoutDetails = new List<string>();
        int withDetails = 0;

        foreach (Room room in layout.Rooms)
        {
            if (!RoomName.TryParse(room.Name, registry, out RoomName? name, out string? problem) || name is null)
            {
                problems.Add(new ProjectProblem(room.Name, room.X, room.Z, problem ?? "the name does not follow the room name grammar"));
                continue;
            }

            RoomDetails? details = null;

            if (pool is not null && pool.TryGet(name.Text, out ProjectRoom baseRoom))
            {
                details = baseRoom.Details;
                withDetails++;
            }
            else
            {
                withoutDetails.Add(name.Text);
            }

            rooms.Add(new ProjectRoom(name, room.X, room.Z, room.SaveRoom, details));
        }

        var project = new Project(rooms, Path.GetFileName(layout.SourcePath));
        return new ConversionReport(project, problems, withDetails, withoutDetails);
    }

    /// <summary>
    /// A layout from a project. Only the bytes a <c>.cvr</c> file can hold are
    /// written, so the details are dropped here on purpose; they stay in the
    /// project document.
    /// </summary>
    public static Layout ToLayout(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var rooms = new Room[project.RoomCount];
        int offset = CvrLayoutReader.HeaderLength;

        for (int index = 0; index < rooms.Length; index++)
        {
            ProjectRoom room = project.Rooms[index];
            rooms[index] = new Room(room.Name.Text, room.X, room.Z, room.Save, offset);
            offset += CvrLayoutWriter.RecordLength(room.Name.Text.Length);
        }

        return new Layout(project.SourceLayout ?? "<project>", offset, rooms);
    }
}
