using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The patrol route over HTTP: one real behaviour tree and its task blueprint copied
/// into a temp game folder. The route reads them and writes nothing.
/// </summary>
public sealed class PatrolApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-patrol-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Character", "Enemy", "FleaMan", "AI"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Content/Character/Enemy/FleaMan/AI/BT_FleaMan.uasset", game);
            Copy(source, "Content/Character/Enemy/FleaMan/AI/BTT_FleaManPatrol.uasset", game);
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
    public async Task The_route_reads_the_tree_and_the_numbers_of_its_patrol_task()
    {
        if (!_hasData) return;

        await _client.PostAsJsonAsync("/api/game", new { folder = Path.Combine(_root, "game") });
        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/patrol"));
        JsonElement trees = document.RootElement.GetProperty("trees");

        JsonElement tree = trees.EnumerateArray().Single(item => item.GetProperty("name").GetString() == "BT_FleaMan");
        JsonElement task = tree.GetProperty("patrolNodes").EnumerateArray().Single();
        JsonElement values = task.GetProperty("values");

        Assert.Equal("BTT_FleaManPatrol_C", task.GetProperty("class").GetString());
        Assert.Contains(values.EnumerateArray(), value =>
            value.GetProperty("name").GetString() == "HighJumpRate" && value.GetProperty("value").GetString() == "0.3");
        Assert.True(System.IO.File.Exists(Path.Combine(_root, "game", "Content", "Character", "Enemy", "FleaMan", "AI", "BT_FleaMan.uasset")));
    }

    [Fact]
    public async Task A_game_with_no_tree_reads_an_empty_list_and_says_so()
    {
        if (!_hasData) return;

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(Path.Combine(empty, "Content", "Level"));
        await _client.PostAsJsonAsync("/api/game", new { folder = empty });

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/patrol"));

        Assert.Empty(document.RootElement.GetProperty("trees").EnumerateArray());
        Assert.Empty(document.RootElement.GetProperty("notes").EnumerateArray());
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

        return File.Exists(Path.Combine(folder, "Content", "Character", "Enemy", "FleaMan", "AI", "BT_FleaMan.uasset")) ? folder : null;
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
