using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The text-shows route over HTTP: a real widget that names a key, the three real string
/// tables and the real rich-text table in a temp game folder. Nothing is written.
/// </summary>
public sealed class TextShowsApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-shows-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "StringTable"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Text"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "UI", "Guide"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            foreach (string name in new[] { "ST_GameText", "ST_SystemText", "ST_ScenarioText" })
            {
                Copy(source, $"Content/StringTable/{name}.uasset", game);
            }

            Copy(source, "Content/Text/DT_RichTextStyle.uasset", game);
            Copy(source, "Content/UI/Guide/UW_GuideEntry.uasset", game);
            _hasData = true;
        }

        string ui = Path.Combine(_root, "ui");
        Directory.CreateDirectory(ui);
        File.WriteAllText(Path.Combine(ui, "index.html"), "<!doctype html><title>test</title>");

        _app = CvrServer.Create(new ServerOptions(Registry, Pool, game, ui, 0, Path.Combine(_root, "cache")));
        await _app.StartAsync();

        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public async Task The_route_finds_the_widget_that_names_a_key()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/text-shows?key=MenuText_Save"));
        JsonElement root = document.RootElement;

        Assert.Equal("ST_SystemText", root.GetProperty("table").GetString());
        Assert.NotEqual(string.Empty, root.GetProperty("text").GetString());
        Assert.Single(root.GetProperty("shows").EnumerateArray());
        Assert.Contains("UW_GuideEntry", root.GetProperty("sum").GetString(), StringComparison.Ordinal);

        JsonElement style = root.GetProperty("richText").EnumerateArray().Single();
        Assert.False(style.GetProperty("holdsText").GetBoolean());
    }

    [Fact]
    public async Task A_key_no_table_holds_is_a_typed_error()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.GetAsync("/api/text-shows?key=NoSuchKey_AtAll");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("no string table holds the key", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    private static void Copy(string source, string relative, string game)
    {
        string from = Path.Combine(source, relative.Replace('/', Path.DirectorySeparatorChar));
        string to = Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, true);
    }

    private static string? Game()
    {
        string folder = Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

        return File.Exists(Path.Combine(folder, "Content", "StringTable", "ST_SystemText.uasset")) ? folder : null;
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
