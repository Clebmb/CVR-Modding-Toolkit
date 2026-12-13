using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The progression route over HTTP: the real tables and the real save in a temp game
/// folder. Nothing is written.
/// </summary>
public sealed class ProgressionApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-progression-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "DataTable"));
        Directory.CreateDirectory(Path.Combine(game, "Saved", "SaveGames"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Content/DataTable/DT_RequirementParameter.uasset", game);
            Copy(source, "Content/DataTable/Item/DT_ProgressionParameter.uasset", game);
            Copy(source, "Saved/SaveGames/Data0.sav", game);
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
    public async Task The_route_shows_the_unlock_and_the_gates_they_open()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/progression"));
        JsonElement root = document.RootElement;

        Assert.Equal(10, root.GetProperty("unlocks").GetInt32());
        Assert.Equal(23, root.GetProperty("gates").GetInt32());
        Assert.Equal(23, root.GetProperty("open").GetInt32());

        JsonElement jump = root.GetProperty("order").EnumerateArray().Single(unlock => unlock.GetProperty("name").GetString() == "DoubleJump");
        Assert.True(jump.GetProperty("inSave").GetBoolean());
        Assert.Equal(2, jump.GetProperty("place").GetInt32());

        JsonElement divekick = jump.GetProperty("opens").EnumerateArray().Single(gate => gate.GetProperty("name").GetString() == "Divekick");
        Assert.Equal("open", divekick.GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_game_with_no_tables_is_a_typed_error()
    {
        if (!_hasData) return;

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(Path.Combine(empty, "Content"));
        Directory.CreateDirectory(Path.Combine(empty, "Content", "Level"));
        await _client.PostAsJsonAsync("/api/game", new { folder = empty });

        HttpResponseMessage response = await _client.GetAsync("/api/progression");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("the game holds no DT_ProgressionParameter.uasset", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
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

        return File.Exists(Path.Combine(folder, "Saved", "SaveGames", "Data0.sav")) ? folder : null;
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
