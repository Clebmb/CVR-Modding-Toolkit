using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.AspNetCore;

namespace Cvr.Mcp;

/// <summary>
/// The MCP server, in the two shapes an agent can use: a process that talks over
/// standard input and output, and a local HTTP endpoint at <c>/mcp</c>. Both serve
/// the same tools, so an agent gets the same answers either way.
/// </summary>
public static class McpHost
{
    /// <summary>Read JSON-RPC from stdin and write it to stdout, as an agent's child process.</summary>
    public static async Task<int> RunStdioAsync(string[] args)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // stdout carries the protocol, so every log line goes to stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Services
            .AddMcpServer()
            .WithStdioServerTransport()
            .WithToolsFromAssembly()
            .WithResourcesFromAssembly()
            .WithPromptsFromAssembly();

        await builder.Build().RunAsync();

        return 0;
    }

    /// <summary>
    /// A local HTTP app at <c>/mcp</c>. Port 0 picks a free port, which the tests
    /// use so a test run never collides with a server a person has open.
    /// </summary>
    public static WebApplication CreateHttp(int port)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.Services
            .AddMcpServer()
            .WithHttpTransport()
            .WithToolsFromAssembly()
            .WithResourcesFromAssembly()
            .WithPromptsFromAssembly();

        WebApplication app = builder.Build();

        app.MapMcp("/mcp");
        app.Urls.Add($"http://127.0.0.1:{port}");

        return app;
    }

    /// <summary>Run the HTTP endpoint until the process stops.</summary>
    public static async Task<int> RunHttpAsync(int port)
    {
        WebApplication app = CreateHttp(port);

        Console.WriteLine($"mcp        : http://127.0.0.1:{port}/mcp");
        Console.WriteLine("stop       : Ctrl+C");

        await app.RunAsync();

        return 0;
    }
}
