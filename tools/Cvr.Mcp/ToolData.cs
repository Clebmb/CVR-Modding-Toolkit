using Cvr.Core.Content;

namespace Cvr.Mcp;

/// <summary>
/// The area list and the base map every tool needs, loaded once for the life of
/// the server. Also remembers the last layout a tool touched and the last index
/// it built, so the resources can show them.
/// </summary>
internal static class ToolData
{
    private static readonly Lazy<AreaRegistry> RegistryValue = new(() => AreaRegistry.Load(Path("data", "area_color.json"), Path("data", "shipped-areas.json")));
    private static readonly Lazy<RoomPool> PoolValue = new(() => RoomPool.Load(Path("data", "base_map.json"), RegistryValue.Value));

    public static AreaRegistry Registry => RegistryValue.Value;

    public static RoomPool Pool => PoolValue.Value;

    /// <summary>Path of the last layout or project a tool read, or null.</summary>
    public static string? LastLayout { get; set; }

    /// <summary>Summary of the last index a tool built, or null.</summary>
    public static object? LastIndex { get; set; }

    /// <summary>The rooms of the last layout or project a tool read, or null.</summary>
    public static object? LastRooms { get; set; }

    /// <summary>The last table a tool read, with its row count, or null.</summary>
    public static object? LastTable { get; set; }

    /// <summary>The catalogue of the last game folder a table tool read, or null.</summary>
    public static object? LastTables { get; set; }

    /// <summary>The last save a tool read, with its class and property count, or null.</summary>
    public static object? LastSave { get; set; }

    public static string FormatDocument()
    {
        string path = Path("docs", "FORMATS.md");

        return File.Exists(path)
            ? File.ReadAllText(path)
            : "The format document is not next to this server. It is docs/FORMATS.md in the toolkit repository.";
    }

    private static string Path(string folder, string name) => System.IO.Path.Combine(AppContext.BaseDirectory, folder, name);
}
