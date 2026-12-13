using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The string routes over HTTP: his three tables in a temp game folder, one read and
/// one long value checked in a copy. Nothing is written in the game folder.
/// </summary>
public sealed class TextApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-text-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "StringTable"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        Directory.CreateDirectory(Path.Combine(game, "Content", "Localization", "Game", "en"));

        string? source = Game();

        if (source is not null)
        {
            string locres = Path.Combine(source, "Content", "Localization", "Game", "en", "Game.locres");

            if (File.Exists(locres)) File.Copy(locres, Path.Combine(game, "Content", "Localization", "Game", "en", "Game.locres"));

            string folder = Path.Combine(source, "Content", "StringTable");

            foreach (string name in new[] { "ST_GameText", "ST_SystemText", "ST_ScenarioText" })
            {
                string file = Path.Combine(folder, name + ".uasset");

                if (File.Exists(file))
                {
                    File.Copy(file, Path.Combine(game, "Content", "StringTable", name + ".uasset"));
                    _hasData = true;
                }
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
    public async Task A_string_table_reads_with_its_keys_in_file_order()
    {
        if (!_hasData) return;

        JsonElement body = await Read(await _client.GetAsync("/api/strings?table=ST_SystemText"));

        Assert.Equal("ST_SystemText", body.GetProperty("name").GetString());
        Assert.Equal("SystemText", body.GetProperty("tableId").GetString());
        Assert.Equal(103, body.GetProperty("entries").GetArrayLength());
        Assert.Equal("MenuText_Save", body.GetProperty("entries")[0].GetProperty("key").GetString());
        Assert.Equal("Save", body.GetProperty("entries")[0].GetProperty("value").GetString());
        Assert.Equal(4, body.GetProperty("tables").GetArrayLength());
        Assert.Empty(body.GetProperty("skipped").EnumerateArray());
    }

    [Fact]
    public async Task The_locres_file_sits_beside_the_tables_and_reads_its_keys()
    {
        if (!_hasData) return;

        JsonElement body = await Read(await _client.GetAsync("/api/strings?table=Game.locres"));

        Assert.Equal("Game.locres", body.GetProperty("name").GetString());
        Assert.Equal(1412, body.GetProperty("entries").GetArrayLength());
        Assert.Equal("GameText.ItemName_ThousandYearEgg", body.GetProperty("entries")[0].GetProperty("key").GetString());
        Assert.Equal("GameText", body.GetProperty("entries")[0].GetProperty("space").GetString());
        Assert.Contains(body.GetProperty("tables").EnumerateArray(), name => name.GetString() == "Game.locres");
        Assert.Contains(body.GetProperty("tables").EnumerateArray(), name => name.GetString() == "ST_GameText");
    }

    [Fact]
    public async Task A_locres_text_is_checked_in_a_copy_and_writes_nothing()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/strings/set", new
        {
            table = "Game.locres",
            key = "GameText.ItemName_ThousandYearEgg",
            value = "Thousand Year Egg",
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("proved").GetBoolean());
        Assert.Contains("nothing was written", body.GetProperty("summary").GetString()!, StringComparison.Ordinal);
        Assert.False(File.Exists(body.GetProperty("output").GetString()));
    }

    [Fact]
    public async Task A_long_text_is_checked_in_a_copy_and_writes_nothing()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/strings/set", new
        {
            table = "ST_ScenarioText",
            key = "IntroText_0",
            value = "A line long enough to wrap in the panel.\nA second line, kept as it is.",
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.True(body.GetProperty("proved").GetBoolean());
        Assert.Contains("nothing was written", body.GetProperty("summary").GetString()!, StringComparison.Ordinal);
        Assert.False(File.Exists(body.GetProperty("output").GetString()));
    }

    [Fact]
    public async Task A_key_that_is_not_there_is_a_typed_400()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/strings/set", new
        {
            table = "ST_SystemText",
            key = "NoSuchKey",
            value = "x",
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_text_edit", body.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("NoSuchKey", body.GetProperty("error").GetProperty("message").GetString()!, StringComparison.Ordinal);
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
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "StringTable", "ST_SystemText.uasset"))) return folder;
        }

        return null;
    }
}
