using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The tile grid routes over HTTP: a real room layer from this machine's source
/// project, read, and one cell checked in a copy. Nothing is written in the game
/// folder, and nothing is kept on a dry run.
/// </summary>
public sealed class TileApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-tile-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level", "DAC"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            string layout = Path.Combine(source, "Maps", "MAP_000.cvr");
            string layer = Path.Combine(source, "Content", "Level", "DAC", "DAC_000_FG.uasset");

            if (File.Exists(layout) && File.Exists(layer))
            {
                File.Copy(layout, Path.Combine(game, "Maps", "MAP_000.cvr"));
                File.Copy(layer, Path.Combine(game, "Content", "Level", "DAC", "DAC_000_FG.uasset"));
                _hasData = true;
            }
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

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder that stays behind is not worth failing a test for.
        }
    }

    [Fact]
    public async Task The_tile_grid_answers_with_every_cell_and_every_layer()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.GetAsync("/api/room/tiles?room=DAC_000&layer=FG");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement body = await Read(response);

        Assert.Equal(48, body.GetProperty("width").GetInt32());
        Assert.Equal(28, body.GetProperty("height").GetInt32());
        Assert.Equal(1344, body.GetProperty("cells").GetArrayLength());
        // This test folder holds the foreground only, so one layer is named.
        Assert.Equal(1, body.GetProperty("layers").GetArrayLength());
        Assert.Equal("FG", body.GetProperty("layers")[0].GetProperty("layer").GetString());
        Assert.True(body.GetProperty("reports").GetArrayLength() >= 1);
        Assert.Contains("TS_", body.GetProperty("tileSet").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_room_the_layout_does_not_hold_is_a_typed_404()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.GetAsync("/api/room/tiles?room=NOPE_000&layer=FG");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("room_not_in_layout", (await Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task One_cell_is_checked_in_a_copy_and_nothing_is_kept()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/room/tile", new
        {
            room = "DAC_000",
            layer = "FG",
            x = 3,
            y = 4,
            tile = 5,
            flip = 0,
            erase = false,
            dryRun = true,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement body = await Read(response);

        Assert.True(body.GetProperty("proved").GetBoolean());
        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.Equal(1, body.GetProperty("cellsChanged").GetInt32());
        Assert.Equal(1344, body.GetProperty("cellsAfter").GetInt32());
        Assert.False(File.Exists(body.GetProperty("output").GetString()!));
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);

    private static string? Game()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_GAME");

        if (named is not null && Directory.Exists(Path.Combine(named, "Content", "Level"))) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR",
            @"C:\Games\CVR\CVR",
        })
        {
            if (Directory.Exists(Path.Combine(folder, "Content", "Level"))) return folder;
        }

        return null;
    }
}
