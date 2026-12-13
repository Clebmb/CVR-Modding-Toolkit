using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The drop pool route over HTTP: the real enemy drop table and the real enemy
/// blueprint in a temp game folder. The route reads them and writes nothing.
/// </summary>
public sealed class DropPoolApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-pool-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "DataTable"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Character"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Content/DataTable/DT_EnemyDropParameter.uasset", game);
            Copy(source, "Content/DataTable/DT_CandleDropGroupParameter.uasset", game);
            Copy(source, "Content/Character/BP_Enemy.uasset", game);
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
    public async Task The_route_reads_the_pool_the_shares_and_the_rates()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/drop-pool"));
        JsonElement root = document.RootElement;

        Assert.Equal(114, root.GetProperty("total").GetInt32());
        Assert.Equal(10, root.GetProperty("withRatio").GetInt32());
        Assert.Equal(0.05, root.GetProperty("baseItemDropRate").GetDouble(), 3);

        JsonElement potion = root.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("item").GetString() == "Potion");
        Assert.Equal(23.7, potion.GetProperty("share").GetDouble(), 1);
    }

    [Fact]
    public async Task A_game_with_no_pool_keeps_the_read_honest()
    {
        if (!_hasData) return;

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(Path.Combine(empty, "Content", "Level"));
        await _client.PostAsJsonAsync("/api/game", new { folder = empty });

        HttpResponseMessage response = await _client.GetAsync("/api/drop-pool");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("DT_EnemyDropParameter", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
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

        return File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_EnemyDropParameter.uasset")) ? folder : null;
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
