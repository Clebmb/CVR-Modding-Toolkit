using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The flipbook route over HTTP: one real book, one real sprite and one real sheet in a
/// temp game folder. The route reads them and writes nothing.
/// </summary>
public sealed class FlipbookApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-flip-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private bool _hasData;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Character", "Boss", "Death", "Sprite"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Character", "Boss", "Death", "Texture"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string? source = Game();

        if (source is not null)
        {
            Copy(source, "Content/Character/Boss/Death/Sprite/FB_DeathSigil.uasset", game);
            Copy(source, "Content/Character/Boss/Death/Sprite/SP_DeathSigil_0.uasset", game);
            Copy(source, "Content/Character/Boss/Death/Texture/TEX_DeathSigil.uasset", game);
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
    public async Task The_route_names_the_flipbooks_and_reads_the_frames_of_one()
    {
        if (!_hasData) return;

        using JsonDocument list = JsonDocument.Parse(await _client.GetStringAsync("/api/flipbooks"));
        Assert.Contains("FB_DeathSigil", list.RootElement.GetProperty("names").EnumerateArray().Select(item => item.GetString()));

        using JsonDocument one = JsonDocument.Parse(await _client.GetStringAsync("/api/flipbooks?name=FB_DeathSigil"));
        JsonElement book = one.RootElement.GetProperty("book");

        Assert.Equal(5, book.GetProperty("frames").GetArrayLength());
        Assert.Equal("SP_DeathSigil_0", book.GetProperty("frames")[0].GetProperty("sprite").GetString());
        Assert.Contains("keeps that decoder inside its own executable", book.GetProperty("pixels").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_that_is_not_there_is_a_typed_error()
    {
        if (!_hasData) return;

        HttpResponseMessage response = await _client.GetAsync("/api/flipbooks?name=FB_NoSuchBook");
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Contains("no flipbook named 'FB_NoSuchBook'", document.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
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

        return File.Exists(Path.Combine(folder, "Content", "Character", "Boss", "Death", "Sprite", "FB_DeathSigil.uasset")) ? folder : null;
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
