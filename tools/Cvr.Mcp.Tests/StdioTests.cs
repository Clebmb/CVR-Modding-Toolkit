using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Cvr.Mcp.Tests;

/// <summary>
/// The other shape an agent uses: <c>cvr mcp</c> as a child process, JSON-RPC on
/// standard input and output. The test starts the built executable, so it also
/// proves the command line wiring.
/// </summary>
public class StdioTests
{
    [Fact]
    public async Task The_stdio_server_lists_its_tools_and_answers_one()
    {
        string exe = ToolExe();

        Assert.True(File.Exists(exe), $"build the CLI first, expected {exe}");

        await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = exe,
            Arguments = ["mcp", "--stdio"],
        }));

        var tools = await client.ListToolsAsync();
        Assert.Equal(37, tools.Count);

        CallToolResult result = await client.CallToolAsync("layout_validate", new Dictionary<string, object?>
        {
            ["path"] = Path.Combine(AppContext.BaseDirectory, "fixtures", "MAP_000.cvr"),
        });

        Assert.NotEqual(true, result.IsError);

        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        Assert.Equal(0, JsonDocument.Parse(text).RootElement.GetProperty("errors").GetInt32());
    }

    private static string ToolExe()
    {
        string tests = AppContext.BaseDirectory;
        string tools = Path.GetFullPath(Path.Combine(tests, "..", "..", "..", ".."));

        return Path.Combine(tools, "Cvr.Cli", "bin", "Debug", "net8.0", OperatingSystem.IsWindows() ? "cvr.exe" : "cvr");
    }
}
