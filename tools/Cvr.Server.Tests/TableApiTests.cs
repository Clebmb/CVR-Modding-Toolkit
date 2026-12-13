using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The table routes over HTTP: a real table from this machine's game folder, read,
/// then one value checked in a copy. Nothing is written in the game folder.
/// </summary>
public sealed class TableApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-table-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "DataTable"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            string table = Path.Combine(source, "Content", "DataTable", "DT_RoomParameter.uasset");

            if (File.Exists(table))
            {
                File.Copy(table, Path.Combine(game, "Content", "DataTable", "DT_RoomParameter.uasset"));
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
    public async Task The_table_list_names_the_room_table()
    {
        if (!_hasData) return;

        JsonElement body = await Read(await _client.GetAsync("/api/tables"));

        Assert.True(body.GetProperty("count").GetInt32() >= 1);
        Assert.Contains(body.GetProperty("sheets").EnumerateArray(), sheet => sheet.GetProperty("title").GetString() == "Rooms");
        Assert.Contains(body.GetProperty("tables").EnumerateArray(), entry => entry.GetProperty("key").GetString() == "DT_RoomParameter");
    }

    [Fact]
    public async Task One_table_reads_with_its_rows_and_sheet()
    {
        if (!_hasData) return;

        JsonElement body = await Read(await _client.GetAsync("/api/table?key=DT_RoomParameter"));

        Assert.Equal("SRoomParameter", body.GetProperty("rowStruct").GetString());
        Assert.Equal("Rooms", body.GetProperty("sheet").GetProperty("title").GetString());
        Assert.Contains(body.GetProperty("rows").EnumerateArray(), row => row.GetProperty("name").GetString() == "DAC_000");
    }

    [Fact]
    public async Task A_dry_run_checks_a_value_and_writes_nothing()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/table/set", new
        {
            key = "DT_RoomParameter",
            row = "DAC_000",
            field = "RoomWidth",
            value = "3",
            dryRun = true,
        });

        JsonElement body = await Read(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.True(body.GetProperty("otherValuesUnchanged").GetBoolean());
        Assert.Equal("3", body.GetProperty("value").GetString());
        Assert.Contains("nothing was written", body.GetProperty("summary").GetString()!, StringComparison.Ordinal);
        Assert.False(File.Exists(body.GetProperty("output").GetString()));
    }

    [Fact]
    public async Task A_row_that_is_not_there_is_a_typed_400()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/table/set", new
        {
            key = "DT_RoomParameter",
            row = "NOWHERE_000",
            field = "RoomWidth",
            value = "3",
            dryRun = true,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_table_edit", (await Read(response)).GetProperty("error").GetProperty("code").GetString());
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

        if (named is not null && Directory.Exists(Path.Combine(named, "Content", "DataTable"))) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR",
            @"C:\Games\CVR\CVR",
        })
        {
            if (Directory.Exists(Path.Combine(folder, "Content", "DataTable"))) return folder;
        }

        return null;
    }
}
