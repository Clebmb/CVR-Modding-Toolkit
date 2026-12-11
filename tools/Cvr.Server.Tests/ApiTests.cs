using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Content;
using Cvr.Core.Formats;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

public sealed class ApiTests : IAsyncLifetime
{
    private static readonly AreaRegistry Registry = AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"));
    private static readonly RoomPool Pool = RoomPool.Load(Data("base_map.json"), Registry);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-api-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures", "MAP_000.cvr"), Path.Combine(game, "Maps", "MAP_000.cvr"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level", "STR"));
        File.WriteAllBytes(Path.Combine(game, "Content", "Level", "STR", "STR_000.umap"), new byte[16]);
        Directory.CreateDirectory(Path.Combine(game, "Config"));
        File.WriteAllText(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        string ui = Path.Combine(_root, "ui");
        Directory.CreateDirectory(ui);
        File.WriteAllText(Path.Combine(ui, "index.html"), "<!doctype html><title>test</title>");

        _app = CvrServer.Create(new ServerOptions(Registry, Pool, null, ui, 0, Path.Combine(_root, "cache")));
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
    public async Task Health_is_ok()
    {
        JsonElement body = await Read(await _client.GetAsync("/api/health"));

        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal("cvr", body.GetProperty("name").GetString());
    }

    [Fact]
    public async Task An_unknown_route_is_a_typed_404()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/nowhere");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        JsonElement error = (await Read(response)).GetProperty("error");
        Assert.Equal("not_found", error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(error.GetProperty("requestId").GetString()));
    }

    [Fact]
    public async Task A_bad_game_folder_is_a_typed_400()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/game", new { folder = Path.Combine(_root, "nope") });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("game_folder_not_found", (await Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_layout_opens_with_its_rooms()
    {
        await Connect();

        JsonElement state = await Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement layout = state.GetProperty("layout");

        Assert.Equal("MAP_000.cvr", layout.GetProperty("name").GetString());
        Assert.Equal(118, layout.GetProperty("rooms").GetInt32());
        Assert.Equal(118, layout.GetProperty("roomList").GetArrayLength());
        Assert.False(layout.GetProperty("dirty").GetBoolean());
    }

    [Fact]
    public async Task A_room_moves_and_the_state_shows_the_new_cell()
    {
        await Connect();
        await Post("/api/open", new { name = "MAP_000.cvr" });

        JsonElement state = await Post("/api/move", new { room = "STR_000", x = 4, z = 0 });
        JsonElement room = Room(state, "STR_000");

        Assert.Equal(4, room.GetProperty("x").GetInt32());
        Assert.Equal(0, room.GetProperty("z").GetInt32());
        Assert.True(state.GetProperty("layout").GetProperty("dirty").GetBoolean());
    }

    [Fact]
    public async Task A_write_with_errors_is_refused_unless_forced()
    {
        await Connect();
        await Post("/api/open", new { name = "MAP_000.cvr" });

        string output = Path.Combine(_root, "out", "MAP_000.cvr");

        HttpResponseMessage refused = await _client.PostAsJsonAsync("/api/write", new { path = output, force = false });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("layout_has_errors", (await Read(refused)).GetProperty("error").GetProperty("code").GetString());
        Assert.False(File.Exists(output));

        HttpResponseMessage written = await _client.PostAsJsonAsync("/api/write", new { path = output, force = true });
        Assert.Equal(HttpStatusCode.OK, written.StatusCode);

        JsonElement result = await Read(written);
        Assert.Equal(2040, result.GetProperty("bytes").GetInt32());
        Assert.True(File.Exists(output));
    }

    [Fact]
    public async Task Two_writes_at_once_leave_two_valid_files()
    {
        await Connect();
        await Post("/api/open", new { name = "MAP_000.cvr" });
        await Post("/api/move", new { room = "STR_000", x = 6, z = 2 });

        string first = Path.Combine(_root, "out", "one.cvr");
        string second = Path.Combine(_root, "out", "two.cvr");

        Task<HttpResponseMessage> one = _client.PostAsJsonAsync("/api/write", new { path = first, force = true });
        Task<HttpResponseMessage> two = _client.PostAsJsonAsync("/api/write", new { path = second, force = true });

        HttpResponseMessage[] responses = await Task.WhenAll(one, two);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(2040, CvrLayoutReader.Read(first).ByteLength);
        Assert.Equal(2040, CvrLayoutReader.Read(second).ByteLength);
    }

    [Fact]
    public async Task A_change_goes_out_on_the_event_stream()
    {
        await Connect();
        await Post("/api/open", new { name = "MAP_000.cvr" });

        using HttpResponseMessage stream = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/events"),
            HttpCompletionOption.ResponseHeadersRead);

        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync());
        await Post("/api/save", new { room = "DAC_005", save = false });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string? line;

        do
        {
            line = await reader.ReadLineAsync(timeout.Token);
        }
        while (line is not null && !line.StartsWith("data:", StringComparison.Ordinal));

        Assert.NotNull(line);
        Assert.Contains("layout-changed", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_openapi_document_lists_every_operation_the_page_uses()
    {
        JsonElement document = await Read(await _client.GetAsync("/api/openapi.json"));

        string[] all = document.GetProperty("paths").EnumerateObject()
            .Select(path => path.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        string[] operations = document.GetProperty("paths").EnumerateObject()
            .Where(path => path.Value.TryGetProperty("post", out _))
            .Select(path => path.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Keep in step with ui/src/api.ts: the page may only call what has an operation here.
        string[] page = ["/api/add", "/api/game", "/api/move", "/api/open", "/api/remove", "/api/revert", "/api/save", "/api/write"];

        Assert.All(page, path => Assert.Contains(path, operations));
        Assert.Contains("/api/health", all);
        Assert.Contains("/api/events", all);
    }

    private async Task Connect()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/game", new { folder = Path.Combine(_root, "game") });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<JsonElement> Post(string path, object body) => await Read(await _client.PostAsJsonAsync(path, body));

    private static JsonElement Room(JsonElement state, string name) =>
        state.GetProperty("layout").GetProperty("roomList").EnumerateArray().First(room => room.GetProperty("name").GetString() == name);

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();

        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}
