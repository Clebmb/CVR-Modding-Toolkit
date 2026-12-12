using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// One server on one temporary folder: a game folder with the fixture layout, a
/// page folder, and a state folder that holds the workspace file and the imports.
/// Starting a second world on the same state folder is how a restart is tested.
/// </summary>
public sealed class World : IAsyncDisposable
{
    private readonly WebApplication _app;

    public World(string root, bool createGame = true)
    {
        Root = root;
        State = Path.Combine(root, "state");
        Game = Path.Combine(root, "game");

        if (createGame)
        {
            Directory.CreateDirectory(Path.Combine(Game, "Maps"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures", "MAP_000.cvr"), MapFile, overwrite: true);
            Directory.CreateDirectory(Path.Combine(Game, "Content", "Level", "STR"));
            File.WriteAllBytes(Path.Combine(Game, "Content", "Level", "STR", "STR_000.umap"), new byte[16]);
            Directory.CreateDirectory(Path.Combine(Game, "Config"));
            File.WriteAllText(Path.Combine(Game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");
        }

        string ui = Path.Combine(root, "ui");
        Directory.CreateDirectory(ui);
        File.WriteAllText(Path.Combine(ui, "index.html"), "<!doctype html><title>test</title>");

        _app = CvrServer.Create(new ServerOptions(AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json")), RoomPool.Load(Data("base_map.json"), AreaRegistry.Load(Data("area_color.json"), Data("shipped-areas.json"))), null, ui, 0, State));
        _app.StartAsync().GetAwaiter().GetResult();

        Client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public string Root { get; }

    public string State { get; }

    public string Game { get; }

    public string MapFile => Path.Combine(Game, "Maps", "MAP_000.cvr");

    public HttpClient Client { get; }

    public string WorkspaceFile => Path.Combine(State, "workspace.json");

    public Task<JsonElement> Connect() => Post("/api/game", new { folder = Game });

    public async Task<JsonElement> Post(string path, object body) => await Read(await Client.PostAsJsonAsync(path, body));

    public async Task<JsonElement> Get(string path) => await Read(await Client.GetAsync(path));

    public static JsonElement Room(JsonElement state, string name) =>
        state.GetProperty("layout").GetProperty("roomList").EnumerateArray().First(room => room.GetProperty("name").GetString() == name);

    public static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();

        return JsonDocument.Parse(text).RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
}

public class PersistenceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-p11-" + Guid.NewGuid().ToString("n"));

    [Fact]
    public async Task A_layout_is_read_once_and_the_next_open_takes_the_cheaper_side()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement first = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement import = first.GetProperty("layout").GetProperty("import");
        JsonElement record = import.GetProperty("record");

        Assert.False(import.GetProperty("fromCache").GetBoolean());
        Assert.False(import.GetProperty("stale").GetBoolean());
        Assert.Equal(64, record.GetProperty("sourceSha256").GetString()!.Length);
        Assert.Equal(2040, record.GetProperty("sourceBytes").GetInt64());

        // Both sides were measured at import, so a later open can choose between them.
        int readMs = record.GetProperty("readMilliseconds").GetInt32();
        int copyMs = record.GetProperty("copyMilliseconds").GetInt32();
        Assert.True(readMs > 0);
        Assert.True(copyMs > 0);

        string cachePath = import.GetProperty("cachePath").GetString()!;
        Assert.True(File.Exists(cachePath));
        Assert.True(new FileInfo(cachePath).Length > 0);
        Assert.True(import.GetProperty("cacheBytes").GetInt64() > 0);

        JsonElement second = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement next = second.GetProperty("layout").GetProperty("import");

        // The open matches the rule the stamp's own numbers give.
        bool cheaperIsCopy = copyMs <= readMs;
        Assert.Equal(cheaperIsCopy, next.GetProperty("fromCache").GetBoolean());
        Assert.Equal(cheaperIsCopy ? "copy" : "file", next.GetProperty("decision").GetString());
        Assert.False(string.IsNullOrWhiteSpace(next.GetProperty("why").GetString()));
        Assert.False(next.GetProperty("stale").GetBoolean());
        Assert.Equal(118, second.GetProperty("layout").GetProperty("rooms").GetInt32());
    }

    [Fact]
    public void The_import_rule_picks_the_cheaper_side_and_keeps_a_large_copy()
    {
        Assert.Equal((true, "the copy is the faster side on this machine"), ImportChoice.Choose(2040, 12, 4));
        Assert.False(ImportChoice.Choose(2040, 4, 12).UseCopy);
        Assert.Contains("the copy is slower here (12 ms against 4 ms)", ImportChoice.Choose(2040, 4, 12).Why, StringComparison.Ordinal);
        Assert.False(ImportChoice.Choose(2040, 0, 0).UseCopy);
        Assert.Contains("no timings", ImportChoice.Choose(2040, 0, 0).Why, StringComparison.Ordinal);
        Assert.True(ImportChoice.Choose(ImportChoice.LargeLayoutBytes, 4, 999).UseCopy);
        Assert.Contains("large enough to keep the copy", ImportChoice.Choose(ImportChoice.LargeLayoutBytes, 4, 999).Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Room_actors_without_a_game_folder_is_a_typed_400()
    {
        await using var world = new World(_root);

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/actors", new { room = "DAC_000" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_game", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Room_actors_for_a_missing_package_is_a_typed_404()
    {
        await using var world = new World(_root);
        await world.Connect();

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/actors", new { room = "DAC_000" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("room_package_missing", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Room_art_without_a_game_folder_is_a_typed_400()
    {
        await using var world = new World(_root);

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/art", new { rooms = new[] { "DAC_000" } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_game", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Room_art_names_a_room_it_cannot_read_and_keeps_the_cache_empty()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement result = await world.Post("/api/room/art", new { rooms = new[] { "DAC_000" } });
        JsonElement room = result.GetProperty("rooms")[0];

        Assert.Equal("DAC_000", room.GetProperty("room").GetString());
        Assert.Contains("no room package", room.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Empty(room.GetProperty("layers").EnumerateArray());
        Assert.Equal(0, result.GetProperty("cache").GetProperty("entries").GetInt32());
        Assert.Equal(0, result.GetProperty("cache").GetProperty("bytes").GetInt64());
    }

    [Fact]
    public async Task Room_art_without_a_room_name_is_a_typed_400()
    {
        await using var world = new World(_root);
        await world.Connect();

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/art", new { rooms = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_rooms", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_changed_source_is_reported_stale_and_a_reimport_clears_it()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/open", new { name = "MAP_000.cvr" });

        // Change the source the way the game would: another valid layout with one room moved.
        Layout layout = CvrLayoutReader.Read(world.MapFile);
        Project project = ProjectConverter.FromLayout(layout, Registry(), Pool()).Project;
        CvrLayoutWriter.Write(ProjectConverter.ToLayout(LayoutEditor.Move(project, "STR_000", 70, 40)), world.MapFile);

        JsonElement opened = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement import = opened.GetProperty("layout").GetProperty("import");

        Assert.True(import.GetProperty("stale").GetBoolean());
        Assert.False(import.GetProperty("fromCache").GetBoolean());
        Assert.Contains("source file changed", import.GetProperty("staleReason").GetString(), StringComparison.Ordinal);
        Assert.Equal(70, World.Room(opened, "STR_000").GetProperty("x").GetInt32());

        JsonElement fresh = await world.Post("/api/reimport", new { });
        JsonElement after = fresh.GetProperty("layout").GetProperty("import");

        Assert.False(after.GetProperty("stale").GetBoolean());
        Assert.Null(after.GetProperty("staleReason").GetString());
        Assert.Equal(import.GetProperty("record").GetProperty("sourceSha256").GetString(), after.GetProperty("record").GetProperty("sourceSha256").GetString());
    }

    [Fact]
    public async Task A_changed_toolkit_version_makes_the_saved_copy_stale()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement first = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        string cachePath = first.GetProperty("layout").GetProperty("import").GetProperty("cachePath").GetString()!;

        JsonNode file = JsonNode.Parse(File.ReadAllText(cachePath))!;
        file["record"]!["toolkitVersion"] = "0.0.0-old";
        File.WriteAllText(cachePath, file.ToJsonString());

        JsonElement opened = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement import = opened.GetProperty("layout").GetProperty("import");

        Assert.True(import.GetProperty("stale").GetBoolean());
        Assert.Contains("the toolkit changed from 0.0.0-old", import.GetProperty("staleReason").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_workspace_brings_back_the_folder_the_layout_and_the_edits()
    {
        string state;

        await using (var first = new World(_root))
        {
            await first.Connect();
            await first.Post("/api/open", new { name = "MAP_000.cvr" });
            await first.Post("/api/move", new { room = "STR_000", x = 70, z = 40 });
            state = first.State;

            Assert.True(File.Exists(first.WorkspaceFile));
            Assert.True(new FileInfo(first.WorkspaceFile).Length > 0);
        }

        await using var second = new World(_root, createGame: false);
        JsonElement restored = await second.Get("/api/state");

        Assert.Equal(Path.Combine(_root, "game"), restored.GetProperty("game").GetString());
        Assert.Equal("MAP_000.cvr", restored.GetProperty("layout").GetProperty("name").GetString());
        Assert.True(restored.GetProperty("layout").GetProperty("dirty").GetBoolean());
        Assert.Equal(70, World.Room(restored, "STR_000").GetProperty("x").GetInt32());
        Assert.Equal(40, World.Room(restored, "STR_000").GetProperty("z").GetInt32());
        Assert.Equal(118, restored.GetProperty("layout").GetProperty("rooms").GetInt32());

        JsonElement workspace = restored.GetProperty("workspace");
        Assert.Equal(Path.Combine(state, "workspace.json"), workspace.GetProperty("path").GetString());
        Assert.True(workspace.GetProperty("bytes").GetInt64() > 0);
        Assert.False(string.IsNullOrEmpty(workspace.GetProperty("savedAt").GetString()));
        Assert.Null(workspace.GetProperty("error").GetString());
        Assert.True(workspace.GetProperty("restored").GetBoolean());
    }

    [Fact]
    public async Task The_seed_text_survives_a_restart()
    {
        await using (var first = new World(_root))
        {
            await first.Connect();
            await first.Post("/api/open", new { name = "MAP_000.cvr" });
            await first.Post("/api/move", new { room = "STR_000", x = 70, z = 40 });

            JsonNode file = JsonNode.Parse(File.ReadAllText(first.WorkspaceFile))!;
            file["seed"] = "MAP_000.CVR";
            File.WriteAllText(first.WorkspaceFile, file.ToJsonString());
        }

        await using var second = new World(_root, createGame: false);
        JsonElement restored = await second.Get("/api/state");

        Assert.Equal("MAP_000.CVR", restored.GetProperty("layout").GetProperty("seed").GetString());
        Assert.Equal(70, World.Room(restored, "STR_000").GetProperty("x").GetInt32());
    }

    [Fact]
    public async Task A_workspace_that_cannot_be_written_is_reported_not_hidden()
    {
        await using var world = new World(_root);
        await world.Connect();

        File.Delete(world.WorkspaceFile);
        Directory.CreateDirectory(world.WorkspaceFile);

        JsonElement opened = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement workspace = opened.GetProperty("workspace");

        Assert.False(string.IsNullOrEmpty(workspace.GetProperty("error").GetString()));
        Assert.Contains("workspace file could not be written", workspace.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_layout_list_and_the_open_layout_report_the_same_errors()
    {
        await using var world = new World(_root);
        await world.Connect();

        // The list reads the file from disk; opening the same layout must give the
        // same findings count. This is the badge a person sees in the Layouts list.
        JsonElement maps = await world.Get("/api/maps");
        JsonElement listed = maps.GetProperty("maps").EnumerateArray().Single(map => map.GetProperty("name").GetString() == "MAP_000.cvr");
        JsonElement opened = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        JsonElement findings = opened.GetProperty("layout").GetProperty("findings");

        Assert.Equal(listed.GetProperty("errors").GetInt32(), findings.EnumerateArray().Count(finding => finding.GetProperty("level").GetString() == "error"));
        Assert.Equal(listed.GetProperty("warnings").GetInt32(), findings.EnumerateArray().Count(finding => finding.GetProperty("level").GetString() == "warning"));

        // An install writes a new file, so the list must show it with its own count.
        await world.Post("/api/install", new { name = "PROBE-B.cvr", force = true });

        JsonElement next = await world.Get("/api/maps");
        JsonElement probe = next.GetProperty("maps").EnumerateArray().Single(map => map.GetProperty("name").GetString() == "PROBE-B.cvr");
        JsonElement reopened = await world.Post("/api/open", new { name = "PROBE-B.cvr" });
        JsonElement after = reopened.GetProperty("layout").GetProperty("findings");

        Assert.Equal(118, probe.GetProperty("rooms").GetInt32());
        Assert.Equal(probe.GetProperty("errors").GetInt32(), after.EnumerateArray().Count(finding => finding.GetProperty("level").GetString() == "error"));
    }

    [Fact]
    public async Task An_install_without_a_game_folder_is_a_typed_400()
    {
        await using var world = new World(_root);

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/install", new { name = "MAP_000.cvr" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_game", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_install_puts_the_layout_in_maps_and_keeps_the_old_file()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/open", new { name = "MAP_000.cvr" });
        await world.Post("/api/move", new { room = "STR_000", x = 0, z = 40 });

        byte[] original = File.ReadAllBytes(world.MapFile);
        JsonElement install = await world.Post("/api/install", new { name = "MAP_000.cvr", force = true });

        Assert.False(install.GetProperty("unchanged").GetBoolean());
        Assert.Equal("MAP_000.cvr", install.GetProperty("fileName").GetString());
        Assert.Equal(world.MapFile, install.GetProperty("path").GetString());
        Assert.Equal(install.GetProperty("sha256").GetString(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(world.MapFile))).ToLowerInvariant());
        Assert.Equal(original, File.ReadAllBytes(world.MapFile + ".bak"));
        Assert.Contains("kept as MAP_000.cvr.bak", install.GetProperty("summary").GetString(), StringComparison.Ordinal);

        JsonElement changes = install.GetProperty("changes");
        Assert.Equal(2, changes.GetArrayLength());
        Assert.Equal("replaced", changes[0].GetProperty("action").GetString());
        Assert.Equal("kept", changes[1].GetProperty("action").GetString());

        // The installed file is the edited layout: STR_000 is on its new cell.
        Layout installed = CvrLayoutReader.Read(world.MapFile);
        Room moved = installed.Rooms.First(room => room.Name.ToString() == "STR_000");

        Assert.Equal(0, moved.X);
        Assert.Equal(40, moved.Z);
    }

    [Fact]
    public async Task An_install_with_a_path_for_a_name_is_a_typed_400()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/open", new { name = "MAP_000.cvr" });

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/install", new { name = "..\\MAP_000.cvr" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_install_name", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
        Assert.False(File.Exists(Path.Combine(world.Game, "MAP_000.cvr")));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder that stays behind is not worth failing a test for.
        }
    }

    private static AreaRegistry Registry() => AreaRegistry.Load(Path.Combine(AppContext.BaseDirectory, "data", "area_color.json"), Path.Combine(AppContext.BaseDirectory, "data", "shipped-areas.json"));

    private static RoomPool Pool() => RoomPool.Load(Path.Combine(AppContext.BaseDirectory, "data", "base_map.json"), Registry());
}
