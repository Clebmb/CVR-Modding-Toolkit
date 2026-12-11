using System.Text;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Core.Model;

namespace Cvr.Core.Formats;

/// <summary>
/// Reads and writes the project document: one readable JSON file that holds a
/// layout's rooms, their positions and save flags, and the base map details of
/// each room where the base map has them.
/// </summary>
public static class ProjectJson
{
    private static readonly string[] RootProperties = { "format", "formatVersion", "sourceLayout", "seed", "rooms" };
    private static readonly string[] RoomProperties = { "name", "x", "z", "save", "details" };
    private static readonly string[] DetailProperties = { "width", "height", "type", "doors", "music", "timeLimit", "noGimmicks", "endgame" };
    private static readonly string[] DoorProperties = { "x", "z", "direction" };

    public static Project Read(string path, AreaRegistry registry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return ReadText(File.ReadAllText(path), registry, path);
    }

    public static Project ReadText(string json, AreaRegistry registry, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(registry);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException error)
        {
            throw new ProjectFormatException($"'{sourceName}' is not valid JSON: {error.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ProjectFormatException($"'{sourceName}': the document must be an object.");
            }

            string format = RequiredString(root, "format", sourceName, "the document");
            if (!string.Equals(format, Project.Format, StringComparison.Ordinal))
            {
                throw new ProjectFormatException($"'{sourceName}': format must be '{Project.Format}', found '{format}'.");
            }

            int version = RequiredInt(root, "formatVersion", sourceName, "the document");
            if (version != Project.FormatVersion)
            {
                throw new ProjectFormatException($"'{sourceName}': formatVersion {version} is not supported; this build reads version {Project.FormatVersion}.");
            }

            string? sourceLayout = OptionalString(root, "sourceLayout", sourceName, "the document");
            string? seed = OptionalString(root, "seed", sourceName, "the document");

            if (!root.TryGetProperty("rooms", out JsonElement roomsElement) || roomsElement.ValueKind != JsonValueKind.Array)
            {
                throw new ProjectFormatException($"'{sourceName}': 'rooms' must be a list of rooms.");
            }

            var rooms = new List<ProjectRoom>();
            int index = 0;

            foreach (JsonElement room in roomsElement.EnumerateArray())
            {
                rooms.Add(ReadRoom(room, index, registry, sourceName));
                index++;
            }

            RejectUnknown(root, sourceName, "the document", RootProperties);

            return new Project(rooms, sourceLayout, seed);
        }
    }

    /// <summary>The document as text, with two space indents and one trailing newline.</summary>
    public static string Write(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", Project.Format);
            writer.WriteNumber("formatVersion", Project.FormatVersion);

            if (project.SourceLayout is not null)
            {
                writer.WriteString("sourceLayout", project.SourceLayout);
            }

            if (project.Seed is not null)
            {
                writer.WriteString("seed", project.Seed);
            }

            writer.WriteStartArray("rooms");

            foreach (ProjectRoom room in project.Rooms)
            {
                writer.WriteStartObject();
                writer.WriteString("name", room.Name.Text);
                writer.WriteNumber("x", room.X);
                writer.WriteNumber("z", room.Z);
                writer.WriteBoolean("save", room.Save);

                if (room.Details is { } details)
                {
                    writer.WriteStartObject("details");
                    writer.WriteNumber("width", details.Width);
                    writer.WriteNumber("height", details.Height);
                    writer.WriteString("type", details.Type.ToString());

                    writer.WriteStartArray("doors");
                    foreach (Door door in details.Doors)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("x", door.OffsetX);
                        writer.WriteNumber("z", door.OffsetZ);
                        writer.WriteString("direction", door.Direction.ToString());
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();

                    writer.WriteString("music", details.Music);
                    writer.WriteNumber("timeLimit", details.TimeLimit);
                    writer.WriteBoolean("noGimmicks", details.NoGimmicks);
                    writer.WriteBoolean("endgame", details.Endgame);
                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal);
        return text.EndsWith('\n') ? text : text + "\n";
    }

    public static void Write(Project project, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        File.WriteAllText(path, Write(project), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static ProjectRoom ReadRoom(JsonElement room, int index, AreaRegistry registry, string sourceName)
    {
        string path = $"rooms[{index}]";

        if (room.ValueKind != JsonValueKind.Object)
        {
            throw new ProjectFormatException($"'{sourceName}': {path} must be an object.");
        }

        string rawName = RequiredString(room, "name", sourceName, path);

        if (!RoomName.TryParse(rawName, registry, out RoomName? name, out string? problem) || name is null)
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.name '{rawName}': {problem}.");
        }

        int x = RequiredInt(room, "x", sourceName, path);
        int z = RequiredInt(room, "z", sourceName, path);
        bool save = OptionalBool(room, "save", false, sourceName, path);
        RoomDetails? details = ReadDetails(room, path, sourceName);

        RejectUnknown(room, sourceName, path, RoomProperties);

        return new ProjectRoom(name, x, z, save, details);
    }

    private static RoomDetails? ReadDetails(JsonElement room, string roomPath, string sourceName)
    {
        if (!room.TryGetProperty("details", out JsonElement details))
        {
            return null;
        }

        string path = $"{roomPath}.details";

        if (details.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (details.ValueKind != JsonValueKind.Object)
        {
            throw new ProjectFormatException($"'{sourceName}': {path} must be an object or null.");
        }

        int width = OptionalInt(details, "width", 1, sourceName, path);
        int height = OptionalInt(details, "height", 1, sourceName, path);
        RoomType type = ReadEnum<RoomType>(details, "type", RoomType.Normal, sourceName, path);
        var doors = new List<Door>();

        if (details.TryGetProperty("doors", out JsonElement doorsElement))
        {
            if (doorsElement.ValueKind != JsonValueKind.Array)
            {
                throw new ProjectFormatException($"'{sourceName}': {path}.doors must be a list.");
            }

            int doorIndex = 0;
            foreach (JsonElement door in doorsElement.EnumerateArray())
            {
                string doorPath = $"{path}.doors[{doorIndex}]";

                if (door.ValueKind != JsonValueKind.Object)
                {
                    throw new ProjectFormatException($"'{sourceName}': {doorPath} must be an object.");
                }

                int doorX = RequiredInt(door, "x", sourceName, doorPath);
                int doorZ = RequiredInt(door, "z", sourceName, doorPath);
                Direction direction = ReadEnum<Direction>(door, "direction", null, sourceName, doorPath);

                RejectUnknown(door, sourceName, doorPath, DoorProperties);

                doors.Add(new Door(doorX, doorZ, direction));
                doorIndex++;
            }
        }

        string music = OptionalString(details, "music", sourceName, path) ?? "None";
        int timeLimit = OptionalInt(details, "timeLimit", 0, sourceName, path);
        bool noGimmicks = OptionalBool(details, "noGimmicks", false, sourceName, path);
        bool endgame = OptionalBool(details, "endgame", false, sourceName, path);

        RejectUnknown(details, sourceName, path, DetailProperties);

        return new RoomDetails(width, height, type, doors, music, timeLimit, noGimmicks, endgame);
    }

    private static T ReadEnum<T>(JsonElement parent, string name, T? fallback, string sourceName, string path)
        where T : struct, Enum
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
        {
            if (fallback is { } fallbackValue) return fallbackValue;

            throw new ProjectFormatException($"'{sourceName}': {path}.{name} is missing.");
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} must be one of {string.Join(", ", Enum.GetNames<T>())}.");
        }

        string text = value.GetString() ?? string.Empty;

        foreach (string candidate in Enum.GetNames<T>())
        {
            if (string.Equals(candidate, text, StringComparison.Ordinal)) return Enum.Parse<T>(candidate);
        }

        throw new ProjectFormatException($"'{sourceName}': {path}.{name} '{text}' is not one of {string.Join(", ", Enum.GetNames<T>())}.");
    }

    private static void RejectUnknown(JsonElement element, string sourceName, string path, string[] known)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (Array.IndexOf(known, property.Name) < 0)
            {
                throw new ProjectFormatException($"'{sourceName}': {path} has an unknown property '{property.Name}'.");
            }
        }
    }

    private static string RequiredString(JsonElement parent, string name, string sourceName, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} is missing.");
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} must be text.");
        }

        return value.GetString() ?? string.Empty;
    }

    private static string? OptionalString(JsonElement parent, string name, string sourceName, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} must be text.");
        }

        return value.GetString();
    }

    private static int RequiredInt(JsonElement parent, string name, string sourceName, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} is missing.");
        }

        return ReadInt(value, sourceName, path, name);
    }

    private static int OptionalInt(JsonElement parent, string name, int fallback, string sourceName, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return fallback;
        }

        return ReadInt(value, sourceName, path, name);
    }

    private static int ReadInt(JsonElement value, string sourceName, string path, string name)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number))
        {
            throw new ProjectFormatException($"'{sourceName}': {path}.{name} must be a whole number.");
        }

        return number;
    }

    private static bool OptionalBool(JsonElement parent, string name, bool fallback, string sourceName, string path)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return fallback;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ProjectFormatException($"'{sourceName}': {path}.{name} must be true or false."),
        };
    }
}
