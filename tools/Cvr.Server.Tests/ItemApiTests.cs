using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The item route over HTTP: the real item tables, the drop pool and the real save in a
/// temp game folder. Nothing is written.
/// </summary>
public sealed class ItemApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-item-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "DataTable", "Item"));
        Directory.CreateDirectory(Path.Combine(game, "Saved", "SaveGames"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            foreach (string table in new[]
            {
                "DT_ItemParameter", "DT_EnemyDropParameter", "DT_CandleDropParameter", "DT_CandleDropGroupParameter",
                "Item/DT_WeaponParameter", "Item/DT_ConsumableParameter", "Item/DT_UpgradeParameter", "Item/DT_SpecialParameter",
                "Item/DT_ArmorParameter", "Item/DT_AccessoryParameter", "Item/DT_FoodParameter",
            })
            {
                Copy(source, $"Content/DataTable/{table}.uasset", game);
            }

            Copy(source, "Content/Character/Player/Soma/Weapon/Knife/BP_Knife.uasset", game);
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
    public async Task The_route_shows_one_item_with_its_pool_and_its_list()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/item?name=Potion"));
        JsonElement root = document.RootElement;
        JsonElement card = root.GetProperty("card");

        Assert.Equal(745, root.GetProperty("rows").GetInt32());
        Assert.Equal("Potion", card.GetProperty("name").GetString());
        Assert.True(card.GetProperty("hasRow").GetBoolean());
        Assert.Equal(27, int.Parse(card.GetProperty("drops")[0].GetProperty("ratio").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("ConsumableList", card.GetProperty("lists")[0].GetProperty("list").GetString());
        Assert.Equal(0, root.GetProperty("missingRows").GetInt32());
    }

    [Fact]
    public async Task A_name_with_no_row_is_a_card_and_not_an_error()
    {
        if (!_hasData) return;

        using JsonDocument document = JsonDocument.Parse(await _client.GetStringAsync("/api/item?name=NoSuchItemName"));
        JsonElement card = document.RootElement.GetProperty("card");

        Assert.False(card.GetProperty("hasRow").GetBoolean());
        Assert.Empty(card.GetProperty("faults").EnumerateArray());
    }

    [Fact]
    public async Task A_call_with_no_name_is_a_typed_error()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.GetAsync("/api/item");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("an item name is needed", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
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
