using System.Text.Json;
using Cvr.Core.Model;

namespace Cvr.Core.Content;

/// <summary>
/// The room pool from the Map Builder's <c>base_map.json</c>: every room the game
/// has, with its size, doors, music and flags. A <c>.cvr</c> file only carries
/// name, position and save flag, so these details are looked up here by name.
/// </summary>
public sealed class RoomPool
{
    private readonly Dictionary<string, ProjectRoom> _byName;

    private RoomPool(IReadOnlyList<ProjectRoom> rooms, IReadOnlyList<string> problems)
    {
        Rooms = rooms;
        Problems = problems;
        _byName = rooms.ToDictionary(room => room.Name.Text, StringComparer.Ordinal);
    }

    /// <summary>Pool rooms, in the order the base map lists them.</summary>
    public IReadOnlyList<ProjectRoom> Rooms { get; }

    /// <summary>Names in the base map that do not follow the grammar. Empty for the shipped data.</summary>
    public IReadOnlyList<string> Problems { get; }

    public static RoomPool Load(string baseMapPath, AreaRegistry registry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseMapPath);

        return Create(File.ReadAllText(baseMapPath), registry);
    }

    public static RoomPool Create(string baseMapJson, AreaRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(baseMapJson);
        ArgumentNullException.ThrowIfNull(registry);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(baseMapJson);
        }
        catch (JsonException error)
        {
            throw new FormatException($"base_map.json is not valid JSON: {error.Message}");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("base_map.json must be a list of rooms.");
            }

            var rooms = new List<ProjectRoom>();
            var problems = new List<string>();

            foreach (JsonElement entry in document.RootElement.EnumerateArray())
            {
                string rawName = entry.GetProperty("Name").GetString() ?? string.Empty;

                if (!RoomName.TryParse(rawName, registry, out RoomName? name, out string? problem) || name is null)
                {
                    problems.Add($"'{rawName}': {problem}");
                    continue;
                }

                rooms.Add(new ProjectRoom(
                    name,
                    entry.GetProperty("RoomOffsetX").GetInt32(),
                    entry.GetProperty("RoomOffsetZ").GetInt32(),
                    entry.GetProperty("IsSaveRoom").GetBoolean(),
                    ReadDetails(entry)));
            }

            return new RoomPool(rooms, problems);
        }
    }

    public bool TryGet(string roomName, out ProjectRoom room) => _byName.TryGetValue(roomName, out room!);

    /// <summary>
    /// The first free index for an area, from 0 upward, as the Map Builder does
    /// (<c>get_available_room_index</c>): a gap left by a deleted room is reused
    /// before a new number is handed out. Null when 0 to 999 are all taken.
    /// </summary>
    public int? NextIndex(string area)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(area);

        var taken = new HashSet<int>();

        foreach (ProjectRoom room in Rooms)
        {
            if (string.Equals(room.Name.Area, area, StringComparison.Ordinal))
            {
                taken.Add(room.Name.Index);
            }
        }

        for (int index = 0; index <= RoomName.MaxIndex; index++)
        {
            if (!taken.Contains(index)) return index;
        }

        return null;
    }

    private static RoomDetails ReadDetails(JsonElement entry)
    {
        var doors = new List<Door>();

        if (entry.TryGetProperty("DoorList", out JsonElement doorList) && doorList.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement door in doorList.EnumerateArray())
            {
                doors.Add(new Door(
                    door.GetProperty("OffsetX").GetInt32(),
                    door.GetProperty("OffsetZ").GetInt32(),
                    ParseDirection(door.GetProperty("Direction").GetString())));
            }
        }

        return new RoomDetails(
            entry.GetProperty("RoomWidth").GetInt32(),
            entry.GetProperty("RoomHeight").GetInt32(),
            ParseType(entry.GetProperty("RoomType").GetString()),
            doors,
            entry.GetProperty("MusicId").GetString() ?? "None",
            entry.GetProperty("TimeLimit").GetInt32(),
            entry.GetProperty("NoGimmicks").GetBoolean(),
            entry.GetProperty("IsEndgame").GetBoolean());
    }

    private static RoomType ParseType(string? text) => text switch
    {
        "Normal" => RoomType.Normal,
        "Boss" => RoomType.Boss,
        "Transition" => RoomType.Transition,
        _ => throw new FormatException($"base_map.json: unknown room type '{text}'."),
    };

    private static Direction ParseDirection(string? text) => text switch
    {
        "Left" => Direction.Left,
        "Right" => Direction.Right,
        "Down" => Direction.Down,
        "Up" => Direction.Up,
        _ => throw new FormatException($"base_map.json: unknown door direction '{text}'."),
    };
}
