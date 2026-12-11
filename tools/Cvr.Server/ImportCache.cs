using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cvr.Core.Formats;

namespace Cvr.Server;

/// <summary>
/// The stamp on one import: where the source was, what it held, which build read
/// it. A cached copy is trusted only while all of these still match.
/// </summary>
public sealed record ImportRecord(string SourcePath, long SourceBytes, string SourceSha256, string ToolkitVersion, string ImportedAt, int Milliseconds);

/// <summary>How the open layout got here, and whether the copy can still be trusted.</summary>
public sealed record ImportState(bool FromCache, bool Stale, string? StaleReason, ImportRecord? Record, string CachePath, long CacheBytes, int Milliseconds);

/// <summary>One cached import: the stamp and the project document it produced.</summary>
public sealed record CachedImport(ImportRecord Record, string ProjectJson, string Path, long Bytes);

/// <summary>
/// One saved import per layout, under the toolkit's own folder and never inside
/// the game. The page reads a saved copy instead of converting the layout again,
/// and the fold shows the stamp so a stale copy cannot pass for a fresh one.
/// </summary>
public sealed class ImportCache
{
    private const string Stamp = "cvr-import";
    private const int StampVersion = 1;

    private readonly string _folder;

    public ImportCache(string folder) => _folder = folder;

    public string Folder => _folder;

    /// <summary>The saved copy for one layout of one game folder.</summary>
    public string PathFor(string gameFolder, string layoutName)
    {
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(gameFolder.ToLowerInvariant())))[..16].ToLowerInvariant();

        return System.IO.Path.Combine(_folder, key, layoutName + ".json");
    }

    /// <summary>Read one saved copy, or null when there is none or it cannot be read.</summary>
    public CachedImport? Read(string gameFolder, string layoutName)
    {
        string path = PathFor(gameFolder, layoutName);

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out JsonElement format)
                || format.GetString() != Stamp
                || !root.TryGetProperty("record", out JsonElement record)
                || !root.TryGetProperty("project", out JsonElement project))
            {
                return null;
            }

            ImportRecord stamp = new(
                record.GetProperty("sourcePath").GetString() ?? string.Empty,
                record.GetProperty("sourceBytes").GetInt64(),
                record.GetProperty("sourceSha256").GetString() ?? string.Empty,
                record.GetProperty("toolkitVersion").GetString() ?? string.Empty,
                record.GetProperty("importedAt").GetString() ?? string.Empty,
                record.GetProperty("milliseconds").GetInt32());

            return new CachedImport(stamp, project.GetRawText(), path, new FileInfo(path).Length);
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Save one import, atomically: a half-written copy is never read.</summary>
    public void Write(string gameFolder, string layoutName, ImportRecord record, string projectJson)
    {
        string path = PathFor(gameFolder, layoutName);
        string? folder = System.IO.Path.GetDirectoryName(path);

        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        using var buffer = new MemoryStream();

        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", StampVersion);
            writer.WriteString("format", Stamp);
            writer.WriteStartObject("record");
            writer.WriteString("sourcePath", record.SourcePath);
            writer.WriteNumber("sourceBytes", record.SourceBytes);
            writer.WriteString("sourceSha256", record.SourceSha256);
            writer.WriteString("toolkitVersion", record.ToolkitVersion);
            writer.WriteString("importedAt", record.ImportedAt);
            writer.WriteNumber("milliseconds", record.Milliseconds);
            writer.WriteEndObject();
            writer.WritePropertyName("project");
            writer.WriteRawValue(projectJson, skipInputValidation: false);
            writer.WriteEndObject();
        }

        string text = Encoding.UTF8.GetString(buffer.ToArray());
        string temporary = path + ".tmp";

        File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The SHA-256 of a file's bytes, as the stamp holds it.</summary>
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>The project document of a cache file, read with the normal project rules.</summary>
    public static Cvr.Core.Model.Project ReadProject(CachedImport import, Cvr.Core.Content.AreaRegistry registry) =>
        ProjectJson.ReadText(import.ProjectJson, registry, import.Path);
}
