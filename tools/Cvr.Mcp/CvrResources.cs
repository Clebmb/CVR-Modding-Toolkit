using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// Things an agent can read without calling a tool: the format document, the area
/// codes, the last layout it touched and the last index it built.
/// </summary>
[McpServerResourceType]
public static class CvrResources
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerResource(UriTemplate = "cvr://format", Name = "format", Title = "Layout file format", MimeType = "text/markdown")]
    [Description("How a .cvr layout is laid out on disk, and the rules a room must follow.")]
    public static string Format() => ToolData.FormatDocument();

    [McpServerResource(UriTemplate = "cvr://areas", Name = "areas", Title = "Area codes", MimeType = "application/json")]
    [Description("The 14 area codes with their colours and whether the shipped game has rooms for them.")]
    public static string Areas() => JsonSerializer.Serialize(ToolData.Registry.Areas.Select(area => new
    {
        code = area.Code,
        hex = area.Hex,
        shipped = area.InShippedGame,
        shippedRooms = area.ShippedRooms,
    }), Json);

    [McpServerResource(UriTemplate = "cvr://layout", Name = "layout", Title = "Last layout used", MimeType = "application/json")]
    [Description("The last layout or project a tool read or wrote in this session.")]
    public static string Layout() => JsonSerializer.Serialize(new
    {
        path = ToolData.LastLayout,
        note = ToolData.LastLayout is null ? "No tool has touched a layout yet in this session." : "Call layout_info with this path for its rooms.",
    }, Json);

    [McpServerResource(UriTemplate = "cvr://index", Name = "index", Title = "Last content index", MimeType = "application/json")]
    [Description("The last game folder an index was built for, with its build stamp, packages and rooms.")]
    public static string Index() => JsonSerializer.Serialize(new
    {
        index = ToolData.LastIndex,
        note = ToolData.LastIndex is null ? "No tool has built an index yet in this session." : "Call index_build to refresh it.",
    }, Json);

    [McpServerResource(UriTemplate = "cvr://rooms", Name = "rooms", Title = "Rooms of the last layout", MimeType = "application/json")]
    [Description("Every room of the last layout or project a tool read: its name, its area, its cell, its size and its save flag.")]
    public static string Rooms() => JsonSerializer.Serialize(new
    {
        path = ToolData.LastLayout,
        rooms = ToolData.LastRooms,
        note = ToolData.LastRooms is null
            ? "No tool has read a layout yet in this session. Call layout_info or layout_export first."
            : "The rooms as the last read found them. A write makes a new file; read that file to see its rooms here.",
    }, Json);

    [McpServerResource(UriTemplate = "cvr://tables", Name = "tables", Title = "Tables of the last game folder", MimeType = "application/json")]
    [Description("The DataTables of the last game folder a table tool read, and the one table whose rows were read last.")]
    public static string Tables() => JsonSerializer.Serialize(new
    {
        catalogue = ToolData.LastTables,
        last = ToolData.LastTable,
        note = ToolData.LastTables is null
            ? "No tool has listed a table yet in this session. Call table_list with a game folder first."
            : "Call table_show with a table key to read its rows.",
    }, Json);

    [McpServerResource(UriTemplate = "cvr://save", Name = "save", Title = "Last save read", MimeType = "application/json")]
    [Description("The last save a tool read: its class, its engine, its property count and whether reading then writing gives the same bytes.")]
    public static string Save() => JsonSerializer.Serialize(new
    {
        save = ToolData.LastSave,
        readOnly = true,
        note = ToolData.LastSave is null
            ? "No tool has read a save yet in this session. Call save_read with a Data0.sav path."
            : "Read only. This server writes no save file.",
    }, Json);
}
