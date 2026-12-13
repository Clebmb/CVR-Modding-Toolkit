using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The collision routes over HTTP: his foreground tile map and tile sets in a temp
/// game folder, one read and one thickness checked in a copy. Nothing is written in
/// the game folder.
/// </summary>
public sealed class CollisionApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-collision-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level", "DAC", "Tileset"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level", "Common", "Tileset"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Content/Level/DAC/DAC_000_FG.uasset", game);
            Copy(source, "Content/Level/DAC/Tileset/TS_DAC.uasset", game);
            Copy(source, "Content/Level/Common/Tileset/TS_Collision.uasset", game);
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
    public async Task The_collision_of_a_room_reads_with_its_layers_and_sets()
    {
        if (!_hasData) return;

        JsonElement body = await Read(await _client.GetAsync("/api/collision?room=DAC_000"));

        Assert.Equal("DAC_000", body.GetProperty("room").GetString());
        Assert.Equal(48, body.GetProperty("mapWidth").GetInt32());
        Assert.Equal(28, body.GetProperty("mapHeight").GetInt32());
        Assert.Equal(64, body.GetProperty("thickness").GetDouble());
        Assert.True(body.GetProperty("collisionCells").GetInt32() > 0);
        Assert.Equal(2, body.GetProperty("layers").GetArrayLength());
        Assert.Contains(body.GetProperty("sets").EnumerateArray(), set => set.GetProperty("name").GetString() == "TS_Collision");
        Assert.Contains(body.GetProperty("notes").EnumerateArray(), note => note.GetString()!.Contains("writes the map's thickness only", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_thickness_is_checked_in_a_copy_and_writes_nothing()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/collision/set", new
        {
            room = "DAC_000",
            thickness = 96,
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("proved").GetBoolean());
        Assert.Contains("nothing was written", body.GetProperty("summary").GetString()!, StringComparison.Ordinal);
        Assert.False(File.Exists(body.GetProperty("output").GetString()));
    }

    [Fact]
    public async Task A_thickness_out_of_range_is_a_typed_400()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/collision/set", new
        {
            room = "DAC_000",
            thickness = 0,
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_collision_edit", body.GetProperty("error").GetProperty("code").GetString());
    }

    private static void Copy(string source, string relative, string game)
    {
        string from = Path.Combine(source, relative.Replace('/', Path.DirectorySeparatorChar));
        string to = Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar));

        if (File.Exists(from)) File.Copy(from, to);
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();

        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "Level", "DAC", "DAC_000_FG.uasset"))) return folder;
        }

        return null;
    }
}
