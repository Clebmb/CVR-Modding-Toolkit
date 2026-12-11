using System.Text;
using System.Text.Json;

namespace Cvr.Server;

/// <summary>
/// What the toolkit keeps between runs: the game folder, the open layout, the
/// edits in progress, the seed text and when it was written. It is small text,
/// written whole, and never inside the game folder.
/// </summary>
/// <param name="Version">Format of this file.</param>
/// <param name="GameFolder">The connected game folder, or null.</param>
/// <param name="LayoutName">The open layout file name, or null.</param>
/// <param name="Dirty">True when the edits differ from the file on disk.</param>
/// <param name="Seed">The seed text of the open layout, or null.</param>
/// <param name="Project">The open layout as a project document, or null.</param>
/// <param name="SavedAt">When this file was last written, ISO 8601.</param>
public sealed record WorkspaceFile(int Version, string? GameFolder, string? LayoutName, bool Dirty, string? Seed, string? Project, string? SavedAt);

/// <summary>What the page is told about the workspace file: where it is, how big, and any problem.</summary>
public sealed record WorkspaceInfo(string Path, long Bytes, string? SavedAt, string? Error, bool Restored);

/// <summary>Reads and writes the workspace file atomically, and never throws at the caller.</summary>
public sealed class WorkspaceStore
{
    public const int FormatVersion = 1;

    public WorkspaceStore(string path) => Path = path;

    public string Path { get; }

    public long Bytes
    {
        get
        {
            try
            {
                return File.Exists(Path) ? new FileInfo(Path).Length : 0;
            }
            catch (IOException)
            {
                return 0;
            }
        }
    }

    /// <summary>Read the file, or null when there is none or it is not readable.</summary>
    public WorkspaceFile? Load()
    {
        if (!File.Exists(Path))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path));
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out JsonElement version)
                || version.GetInt32() != FormatVersion)
            {
                return null;
            }

            return new WorkspaceFile(
                FormatVersion,
                Text(root, "gameFolder"),
                Text(root, "layoutName"),
                root.TryGetProperty("dirty", out JsonElement dirty) && dirty.ValueKind == JsonValueKind.True,
                Text(root, "seed"),
                Text(root, "project"),
                Text(root, "savedAt"));
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Write the file whole, through a temporary file, so a crash cannot leave half of it.</summary>
    public void Save(WorkspaceFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        string? folder = System.IO.Path.GetDirectoryName(Path);

        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        using var buffer = new MemoryStream();

        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", FormatVersion);
            WriteText(writer, "gameFolder", file.GameFolder);
            WriteText(writer, "layoutName", file.LayoutName);
            writer.WriteBoolean("dirty", file.Dirty);
            WriteText(writer, "seed", file.Seed);
            WriteText(writer, "project", file.Project);
            WriteText(writer, "savedAt", file.SavedAt);
            writer.WriteEndObject();
        }

        string temporary = Path + ".tmp";
        File.WriteAllText(temporary, Encoding.UTF8.GetString(buffer.ToArray()), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, Path, overwrite: true);
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void WriteText(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }
}
