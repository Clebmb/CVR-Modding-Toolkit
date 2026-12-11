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
}
