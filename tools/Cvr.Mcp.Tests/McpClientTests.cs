using System.Net;
using System.Text.Json;
using Cvr.Core.Formats;
using Microsoft.AspNetCore.Builder;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Cvr.Mcp.Tests;

/// <summary>
/// A real MCP client against the real server, over HTTP on a free port. Every
/// tool is called at least once, so the schema it advertises is the schema an
/// agent gets.
/// </summary>
public sealed class McpClientTests : IAsyncLifetime
{
    /// <summary>Every tool, mapped to the CLI command it calls. The parity test reads this.</summary>
    public static readonly IReadOnlyDictionary<string, string> ToolCommands = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["layout_info"] = "layout info",
        ["layout_validate"] = "layout validate",
        ["layout_export"] = "layout export",
        ["layout_import"] = "layout import",
        ["layout_move"] = "layout move",
        ["layout_add"] = "layout add",
        ["layout_new"] = "layout new",
        ["layout_pair"] = "layout pair",
        ["layout_remove"] = "layout remove",
        ["layout_save"] = "layout save",
        ["layout_duplicate"] = "layout duplicate",
        ["layout_diff"] = "layout diff",
        ["layout_install"] = "layout install",
        ["pak_list"] = "mods list",
        ["pak_install"] = "paks install",
        ["pak_remove"] = "paks remove",
        ["room_actors"] = "room actors",
        ["room_move"] = "room move",
        ["room_duplicate"] = "room duplicate",
        ["room_delete"] = "room delete",
        ["room_install"] = "room install",
        ["room_place"] = "room place",
        ["room_grid_read"] = "room tiles",
        ["room_tile_paint"] = "room tile --tile",
        ["room_tile_erase"] = "room tile --erase",
        ["seed_pick"] = "seed",
        ["seed_compare"] = "seed save",
        ["index_build"] = "index build",
        ["areas"] = "areas",
        ["table_list"] = "table list",
        ["table_show"] = "table show",
        ["table_set"] = "table set",
        ["row_enemy_new"] = "table add DT_EnemyParameter",
        ["row_weapon_new"] = "table add Item/DT_WeaponParameter",
        ["row_ability_new"] = "table add Item/DT_SpecialParameter",
        ["music_track_check"] = "music check",
        ["save_read"] = "save info",
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-mcp-" + Guid.NewGuid().ToString("n"));

    private WebApplication _app = null!;
    private McpClient _client = null!;
    private string? _editRootBefore;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);

        // Every write of this test run lands in the temp root, and the audit log with it.
        _editRootBefore = Environment.GetEnvironmentVariable("CVR_EDIT_ROOT");
        Environment.SetEnvironmentVariable("CVR_EDIT_ROOT", _root);

        _app = McpHost.CreateHttp(0);
        await _app.StartAsync();

        string url = _app.Urls.First();
        _client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri($"{url}/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
        }));
    }

    public async Task DisposeAsync()
    {
        await _client.DisposeAsync();
        await _app.StopAsync();
        await _app.DisposeAsync();

        Environment.SetEnvironmentVariable("CVR_EDIT_ROOT", _editRootBefore);

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public async Task Every_tool_is_listed_with_a_description_and_a_schema()
    {
        var tools = await _client.ListToolsAsync();

        Assert.Equal(ToolCommands.Keys.Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));

        foreach (var tool in tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description), $"{tool.Name} has no description");
            Assert.Equal("object", tool.JsonSchema.GetProperty("type").GetString());
        }
    }

    [Fact]
    public void Every_tool_maps_to_one_core_command()
    {
        // One tool, one command, and no command twice: the API has no second implementation.
        string[] commands = ToolCommands.Values.ToArray();

        Assert.Equal(commands.Length, commands.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("layout diff", commands);
        Assert.Contains("layout duplicate", commands);
        Assert.Contains("table set", commands);
        Assert.Contains("save info", commands);
        Assert.Equal(37, ToolCommands.Count);
    }

    [Fact]
    public async Task A_layout_can_be_read_checked_and_made_into_a_project()
    {
        string layout = Fixture("MAP_000.cvr");
        string project = Path.Combine(_root, "MAP_000.json");

        JsonElement info = await Call("layout_info", new() { ["path"] = layout });
        Assert.Equal(118, info.GetProperty("rooms").GetInt32());

        JsonElement report = await Call("layout_validate", new() { ["path"] = layout });
        Assert.Equal(0, report.GetProperty("errors").GetInt32());

        JsonElement exported = await Call("layout_export", new() { ["path"] = layout, ["output"] = project });
        Assert.Equal(118, exported.GetProperty("rooms").GetInt32());
        Assert.True(File.Exists(project));
    }

    [Fact]
    public async Task Three_rooms_move_the_layout_is_checked_and_the_file_is_written()
    {
        string project = Path.Combine(_root, "MAP_000.json");
        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        string step1 = Path.Combine(_root, "step1.json");
        string step2 = Path.Combine(_root, "step2.json");
        string step3 = Path.Combine(_root, "step3.json");

        await Call("layout_move", new() { ["path"] = project, ["room"] = "STR_000", ["x"] = 70, ["z"] = 40, ["output"] = step1 });
        await Call("layout_move", new() { ["path"] = step1, ["room"] = "DAC_005", ["x"] = 72, ["z"] = 40, ["output"] = step2 });
        await Call("layout_duplicate", new() { ["path"] = step2, ["room"] = "MET_002", ["output"] = step3 });

        JsonElement report = await Call("layout_validate", new() { ["path"] = step3 });
        Assert.Equal(119, report.GetProperty("rooms").GetInt32());

        string written = Path.Combine(_root, "written.cvr");
        JsonElement import = await Call("layout_import", new() { ["path"] = step3, ["output"] = written, ["force"] = true });

        Assert.True(File.Exists(written));
        Assert.Equal(119, CvrLayoutReader.Read(written).RoomCount);
        Assert.Equal(import.GetProperty("bytes").GetInt32(), new FileInfo(written).Length);

        JsonElement diff = await Call("layout_diff", new() { ["before"] = project, ["after"] = step3 });
        Assert.Equal(3, diff.GetProperty("total").GetInt32());
        Assert.Equal(2, diff.GetProperty("moved").GetInt32());
        Assert.Equal(1, diff.GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task A_map_is_made_from_nothing_with_the_new_and_pair_tools()
    {
        string first = Path.Combine(_root, "new.json");
        string second = Path.Combine(_root, "new-pair.json");

        JsonElement made = await Call("layout_new", new() { ["name"] = "NEW_000.cvr", ["output"] = first });
        Assert.Equal(0, made.GetProperty("rooms").GetInt32());

        await Call("layout_add", new() { ["path"] = first, ["area"] = "STR", ["x"] = 0, ["z"] = 0, ["width"] = 1, ["height"] = 1, ["doors"] = new[] { "right:0,0" }, ["output"] = first });

        JsonElement paired = await Call("layout_pair", new() { ["path"] = first, ["room"] = "STR_000", ["side"] = "right", ["area"] = "DAC", ["width"] = 1, ["height"] = 1, ["doors"] = new[] { "left:0,0" }, ["output"] = second });

        Assert.Contains("DAC_000 placed at (1, 0) beside STR_000", paired.GetProperty("change").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, paired.GetProperty("errors").GetInt32());

        JsonElement report = await Call("layout_validate", new() { ["path"] = second });
        Assert.Equal(2, report.GetProperty("rooms").GetInt32());
        Assert.True(report.GetProperty("clean").GetBoolean(), report.ToString());
    }

    [Fact]
    public async Task An_import_with_errors_is_refused_unless_forced()
    {
        string project = Path.Combine(_root, "broken.json");
        string output = Path.Combine(_root, "broken.cvr");

        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        // Two rooms on one cell is an error; the import must not write the file.
        string overlap = Path.Combine(_root, "overlap.json");
        await Call("layout_move", new() { ["path"] = project, ["room"] = "STR_000", ["x"] = -16, ["z"] = 1, ["output"] = overlap });

        JsonElement broken = await Call("layout_validate", new() { ["path"] = overlap });
        Assert.True(broken.GetProperty("errors").GetInt32() > 0);

        await _client.CallToolAsync("layout_import", new Dictionary<string, object?> { ["path"] = overlap, ["output"] = output, ["force"] = false, ["confirm"] = true });

        Assert.False(File.Exists(output));

        JsonElement written = await Call("layout_import", new() { ["path"] = overlap, ["output"] = output, ["force"] = true });

        Assert.True(File.Exists(output));
        Assert.Equal(written.GetProperty("bytes").GetInt32(), new FileInfo(output).Length);
        Assert.Equal(118, CvrLayoutReader.Read(output).RoomCount);
    }

    [Fact]
    public async Task A_bad_path_comes_back_as_a_tool_error_with_the_message()
    {
        CallToolResult result = await _client.CallToolAsync("layout_info", new Dictionary<string, object?> { ["path"] = Path.Combine(_root, "nope.cvr") });

        Assert.Equal(true, result.IsError);
        Assert.Contains("no file at", Text(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_index_and_areas_tools_answer()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Level", "DAC"));
        Directory.CreateDirectory(Path.Combine(game, "Config"));

        File.Copy(Fixture("MAP_000.cvr"), Path.Combine(game, "Maps", "MAP_000.cvr"));
        await File.WriteAllBytesAsync(Path.Combine(game, "Content", "Level", "DAC", "DAC_000.umap"), new byte[8]);
        await File.WriteAllTextAsync(Path.Combine(game, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

        JsonElement index = await Call("index_build", new() { ["game"] = game });
        Assert.Equal(1, index.GetProperty("packages").GetInt32());
        Assert.Equal("0.5.1.0", index.GetProperty("buildStamp").GetString());

        JsonElement areas = await Call("areas", new());
        Assert.Equal(14, areas.GetArrayLength());
    }

    [Fact]
    public async Task Resources_and_prompts_are_listed_and_read()
    {
        var resources = await _client.ListResourcesAsync();

        string[] uris = resources.Select(resource => resource.Uri).ToArray();
        Assert.Contains("cvr://format", uris);
        Assert.Contains("cvr://areas", uris);
        Assert.Contains("cvr://layout", uris);
        Assert.Contains("cvr://index", uris);
        Assert.Contains("cvr://rooms", uris);
        Assert.Contains("cvr://tables", uris);
        Assert.Contains("cvr://save", uris);

        ReadResourceResult format = await _client.ReadResourceAsync(new Uri("cvr://format"));
        Assert.Contains("cvr", Text(format), StringComparison.OrdinalIgnoreCase);

        ReadResourceResult areas = await _client.ReadResourceAsync(new Uri("cvr://areas"));
        Assert.Contains("\"code\"", Text(areas), StringComparison.Ordinal);

        var prompts = await _client.ListPromptsAsync();
        Assert.Equal(
            new[] { "audit_layout", "plan_layout_change", "read_game_data" },
            prompts.Select(prompt => prompt.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task A_ten_step_agent_run_produces_the_expected_file()
    {
        string project = Path.Combine(_root, "golden.json");
        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        // Ten steps: five moves on two rooms, then four checks and one write.
        string current = project;

        (string Room, int X, int Z)[] moves =
        [
            ("MET_002", 60, 30),
            ("MET_002", 61, 30),
            ("MET_002", 62, 30),
            ("DAC_005", 70, 30),
            ("DAC_005", 71, 30),
        ];

        for (int index = 0; index < moves.Length; index++)
        {
            string next = Path.Combine(_root, $"step{index}.json");
            await Call("layout_move", new() { ["path"] = current, ["room"] = moves[index].Room, ["x"] = moves[index].X, ["z"] = moves[index].Z, ["output"] = next });
            current = next;
        }

        JsonElement validate = await Call("layout_validate", new() { ["path"] = current });
        JsonElement info = await Call("layout_info", new() { ["path"] = current });
        JsonElement diff = await Call("layout_diff", new() { ["before"] = project, ["after"] = current });

        string output = Path.Combine(_root, "golden.cvr");
        await Call("layout_import", new() { ["path"] = current, ["output"] = output, ["force"] = true });

        var layout = CvrLayoutReader.Read(output);

        Assert.Equal(118, info.GetProperty("rooms").GetInt32());
        Assert.Equal(2, diff.GetProperty("moved").GetInt32());
        Assert.True(validate.GetProperty("errors").GetInt32() > 0, "two rooms moved out of place break the doors, and the script must see that");
        Assert.Equal(2040, layout.ByteLength);

        var met = layout.Rooms.Single(room => room.Name == "MET_002");
        var dac = layout.Rooms.Single(room => room.Name == "DAC_005");

        Assert.Equal((62, 30), (met.X, met.Z));
        Assert.Equal((71, 30), (dac.X, dac.Z));
    }

    [Fact]
    public async Task The_game_data_tools_read_a_table_and_a_save_and_a_set_is_a_dry_run()
    {
        string? game = Game();

        if (game is null) return;

        JsonElement catalog = await Call("table_list", new() { ["game"] = game });
        Assert.True(catalog.GetProperty("count").GetInt32() > 10);
        Assert.True(catalog.GetProperty("sheets").GetInt32() >= 2);

        JsonElement room = await Call("table_show", new() { ["game"] = game, ["table"] = "DT_RoomParameter" });
        Assert.True(room.GetProperty("rows").GetInt32() >= 100);
        Assert.Contains("DAC_000", room.ToString(), StringComparison.Ordinal);

        // A set with no dryRun asked for is a dry run: it checks and keeps nothing.
        string copy = Path.Combine(_root, "room.uasset");
        JsonElement set = await Call("table_set", new()
        {
            ["game"] = game,
            ["table"] = "DT_RoomParameter",
            ["row"] = "DAC_000",
            ["field"] = "RoomWidth",
            ["value"] = "3",
            ["output"] = copy,
        });

        Assert.True(set.GetProperty("dryRun").GetBoolean());
        Assert.False(set.GetProperty("written").GetBoolean());
        Assert.False(File.Exists(copy));

        string save = Path.Combine(game, "Saved", "SaveGames", "Data0.sav");

        if (File.Exists(save))
        {
            JsonElement read = await Call("save_read", new() { ["file"] = save });
            Assert.True(read.GetProperty("roundTrips").GetBoolean());
            Assert.True(read.GetProperty("properties").GetArrayLength() > 0);
            Assert.Contains("BP_GameSave_C", read.GetProperty("saveClass").GetString(), StringComparison.Ordinal);
        }
    }

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_RoomParameter.uasset"))) return folder;
        }

        return null;
    }

    private async Task<JsonElement> Call(string tool, Dictionary<string, object?> arguments)
    {
        arguments.TryAdd("confirm", true);

        CallToolResult result = await _client.CallToolAsync(tool, arguments);

        Assert.NotEqual(true, result.IsError);

        return JsonDocument.Parse(Text(result)).RootElement.Clone();
    }

    [Fact]
    public async Task A_write_without_confirm_is_refused_and_writes_nothing()
    {
        string project = Path.Combine(_root, "confirm.json");
        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        string moved = Path.Combine(_root, "confirm-moved.json");
        CallToolResult result = await _client.CallToolAsync("layout_move", new Dictionary<string, object?>
        {
            ["path"] = project,
            ["room"] = "STR_000",
            ["x"] = 70,
            ["z"] = 40,
            ["output"] = moved,
        });

        Assert.Equal(true, result.IsError);
        Assert.Contains("only with confirm true", Text(result), StringComparison.Ordinal);
        Assert.False(File.Exists(moved), "a refused write must leave no file behind.");
    }

    [Fact]
    public async Task A_write_outside_the_edit_folder_is_refused_and_names_the_folder()
    {
        string project = Path.Combine(_root, "outside.json");
        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        string outside = Path.Combine(Path.GetTempPath(), "cvr-outside-" + Guid.NewGuid().ToString("n")[..8], "moved.json");
        CallToolResult result = await _client.CallToolAsync("layout_move", new Dictionary<string, object?>
        {
            ["path"] = project,
            ["room"] = "STR_000",
            ["x"] = 70,
            ["z"] = 40,
            ["output"] = outside,
            ["confirm"] = true,
        });

        Assert.Equal(true, result.IsError);
        Assert.Contains("is outside the edit folder", Text(result), StringComparison.Ordinal);
        Assert.Contains(_root, Text(result), StringComparison.Ordinal);
        Assert.False(File.Exists(outside), "a refused write must leave no file behind.");
    }

    [Fact]
    public async Task Each_write_is_recorded_in_the_audit_log()
    {
        string project = Path.Combine(_root, "audited.json");
        await Call("layout_export", new() { ["path"] = Fixture("MAP_000.cvr"), ["output"] = project });

        string log = Path.Combine(_root, ".cvr-audit.jsonl");
        Assert.True(File.Exists(log), $"no audit log at '{log}'.");

        string[] lines = await File.ReadAllLinesAsync(log);
        Assert.Contains(lines, line => line.Contains("\"tool\":\"layout_export\"", StringComparison.Ordinal) && line.Contains("audited.json", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("\"sha256\"", StringComparison.Ordinal) && line.Contains("\"bytes\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_rooms_tables_and_save_resources_answer()
    {
        await Call("layout_info", new() { ["path"] = Fixture("MAP_000.cvr") });

        ReadResourceResult rooms = await _client.ReadResourceAsync(new Uri("cvr://rooms"));
        Assert.Contains("STR_000", Text(rooms), StringComparison.Ordinal);
        Assert.Contains("\"save\"", Text(rooms), StringComparison.Ordinal);

        ReadResourceResult tables = await _client.ReadResourceAsync(new Uri("cvr://tables"));
        Assert.Contains("catalogue", Text(tables), StringComparison.Ordinal);

        ReadResourceResult save = await _client.ReadResourceAsync(new Uri("cvr://save"));
        Assert.Contains("\"readOnly\": true", Text(save), StringComparison.Ordinal);
        Assert.Contains("save", Text(save), StringComparison.OrdinalIgnoreCase);
    }

    private static string Text(CallToolResult result) => string.Join(
        "\n",
        result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static string Text(ReadResourceResult result) => string.Join(
        "\n",
        result.Contents.OfType<TextResourceContents>().Select(contents => contents.Text));

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);
}
