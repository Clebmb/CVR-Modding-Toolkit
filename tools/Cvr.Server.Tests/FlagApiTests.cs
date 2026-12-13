using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The flags route over HTTP: the real save, the real event assets and the real logic
/// table in a temp game folder. Nothing is written.
/// </summary>
public sealed class FlagApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-flags-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Object", "RoomEvent"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "System", "GameMode"));
        Directory.CreateDirectory(Path.Combine(game, "Saved", "SaveGames"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Saved/SaveGames/Data0.sav", game);
            Copy(source, "Content/Object/RoomEvent/BP_STR_000_Intro.uasset", game);
            Copy(source, "Content/Object/RoomEvent/BP_END_002_Dracula.uasset", game);
            Copy(source, "Content/System/GameMode/GM_Main.uasset", game);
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
    public async Task The_route_pairs_the_save_flags_with_the_event_assets()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/flags"));
        JsonElement root = document.RootElement;

        Assert.Equal(3, root.GetProperty("saveFlags").GetInt32());

        JsonElement intro = root.GetProperty("pairs").EnumerateArray().Single(pair => pair.GetProperty("name").GetString() == "STR_000_Intro");
        Assert.True(intro.GetProperty("inSave").GetBoolean());
        Assert.Contains("BP_STR_000_Intro", intro.GetProperty("assets").EnumerateArray().Select(item => item.GetString()));

        JsonElement dracula = root.GetProperty("pairs").EnumerateArray().Single(pair => pair.GetProperty("name").GetString() == "END_002_Dracula");
        Assert.False(dracula.GetProperty("inSave").GetBoolean());

        JsonElement orphan = root.GetProperty("pairs").EnumerateArray().Single(pair => pair.GetProperty("name").GetString() == "FIRST_GAME_START");
        Assert.True(orphan.GetProperty("inSave").GetBoolean());
        Assert.Empty(orphan.GetProperty("assets").EnumerateArray());
    }

    [Fact]
    public async Task A_game_with_no_save_is_a_typed_error()
    {
        if (!_hasData) return;

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(Path.Combine(empty, "Content", "Level"));
        await _client.PostAsJsonAsync("/api/game", new { folder = empty });

        HttpResponseMessage response = await _client.GetAsync("/api/flags");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("there is no save at", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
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
