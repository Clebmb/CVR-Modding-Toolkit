using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The routes that make a map from nothing: a new file, a room with a size and a
/// door, and a pair placed beside an existing room. Every test works in the temp
/// game folder the world makes.
/// </summary>
public class NewMapApiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-new-api-" + Guid.NewGuid().ToString("n"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // The system cleans the temp folder later.
        }
    }

    private static JsonElement Layout(JsonElement state) => state.GetProperty("layout");

    /// <summary>The World game folder holds one package; add the others a map needs.</summary>
    private static void Packages(World world, params string[] rooms)
    {
        foreach (string room in rooms)
        {
            string folder = Path.Combine(world.Game, "Content", "Level", room[..3]);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, room + ".umap"), new byte[16]);
        }
    }

    [Fact]
    public async Task A_new_map_has_its_name_and_no_rooms()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement state = await world.Post("/api/new", new { name = "NEW_000.cvr" });

        Assert.Equal("NEW_000.cvr", Layout(state).GetProperty("name").GetString());
        Assert.Equal(0, Layout(state).GetProperty("rooms").GetInt32());
        Assert.True(Layout(state).GetProperty("dirty").GetBoolean());
        Assert.Empty(Layout(state).GetProperty("roomList").EnumerateArray());
    }

    [Fact]
    public async Task A_new_name_that_is_a_shipped_file_is_refused()
    {
        await using var world = new World(_root);
        await world.Connect();

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/new", new { name = "MAP_000.cvr" });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_edit", error.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("already in", error.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);

        // The shipped layout still reads with its own rooms.
        JsonElement reopened = await world.Post("/api/open", new { name = "MAP_000.cvr" });
        Assert.Equal(118, Layout(reopened).GetProperty("rooms").GetInt32());
    }

    [Fact]
    public async Task A_new_name_that_is_a_path_or_not_a_layout_name_is_refused()
    {
        await using var world = new World(_root);
        await world.Connect();

        foreach (string name in new[] { "../NEW.cvr", "C:/work/NEW.cvr", "NEW.json", "" })
        {
            HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/new", new { name });
            JsonElement error = await World.Read(response);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("bad_edit", error.GetProperty("error").GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Add_takes_an_entered_size_and_a_door()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/new", new { name = "NEW_000.cvr" });

        JsonElement state = await world.Post("/api/add", new { area = "STR", x = 0, z = 0, width = 2, height = 1, doors = new[] { "right:1,0" } });
        JsonElement room = Layout(state).GetProperty("roomList")[0];

        Assert.Equal("STR_000", room.GetProperty("name").GetString());
        Assert.Equal(2, room.GetProperty("width").GetInt32());
        Assert.Equal(1, room.GetProperty("height").GetInt32());
    }

    [Fact]
    public async Task Pair_places_the_room_beside_the_door_and_leaves_no_dangling_door()
    {
        await using var world = new World(_root);
        Packages(world, "DAC_000");
        await world.Connect();
        await world.Post("/api/new", new { name = "NEW_000.cvr" });
        await world.Post("/api/add", new { area = "STR", x = 0, z = 0, width = 1, height = 1, doors = new[] { "right:0,0" } });

        JsonElement state = await world.Post("/api/pair", new { room = "STR_000", side = "right", area = "DAC", width = 1, height = 1, doors = new[] { "left:0,0" } });

        JsonElement rooms = Layout(state).GetProperty("roomList");

        Assert.Equal(2, rooms.GetArrayLength());
        Assert.Equal("DAC_000", rooms[1].GetProperty("name").GetString());
        Assert.Equal(1, rooms[1].GetProperty("x").GetInt32());
        Assert.True(Layout(state).GetProperty("findings").GetArrayLength() == 0, Layout(state).GetProperty("findings").ToString());
    }

    [Fact]
    public async Task Pair_on_a_side_with_no_door_is_refused()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/new", new { name = "NEW_000.cvr" });
        await world.Post("/api/add", new { area = "STR", x = 0, z = 0, width = 1, height = 1, doors = new[] { "right:0,0" } });

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/pair", new { room = "STR_000", side = "left", area = "DAC", width = 1, height = 1, doors = new[] { "right:0,0" } });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_edit", error.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("no door on its left side", error.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pair_into_a_cell_that_is_taken_is_refused()
    {
        await using var world = new World(_root);
        await world.Connect();
        await world.Post("/api/new", new { name = "NEW_000.cvr" });
        await world.Post("/api/add", new { area = "STR", x = 0, z = 0, width = 1, height = 1, doors = new[] { "right:0,0" } });
        await world.Post("/api/pair", new { room = "STR_000", side = "right", area = "DAC", width = 1, height = 1, doors = new[] { "left:0,0" } });

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/pair", new { room = "STR_000", side = "right", area = "MET", width = 1, height = 1, doors = new[] { "left:0,0" } });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("already owns", error.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_map_made_from_nothing_writes_a_layout_and_the_rooms_read_back()
    {
        await using var world = new World(_root);
        Packages(world, "DAC_000");
        await world.Connect();
        await world.Post("/api/new", new { name = "NEW_000.cvr" });
        await world.Post("/api/add", new { area = "STR", x = 0, z = 0, width = 1, height = 1, doors = new[] { "right:0,0" } });
        await world.Post("/api/pair", new { room = "STR_000", side = "right", area = "DAC", width = 1, height = 1, doors = new[] { "left:0,0" } });

        string output = Path.Combine(_root, "NEW_000.cvr");

        JsonElement written = await world.Post("/api/write", new { path = output, force = false });

        Assert.True(written.GetProperty("errors").GetInt32() == 0, written.ToString());
        Assert.True(File.Exists(output));

        JsonElement install = await world.Post("/api/install", new { name = "NEW_000.cvr", force = false });
        string path = Path.Combine(world.Game, "Maps", "NEW_000.cvr");

        Assert.Equal(path, install.GetProperty("path").GetString());
        Assert.Equal(2, install.GetProperty("rooms").GetInt32());

        // The installed file reads as the map that was made: STR_000 and DAC_000 on one row.
        var installed = Cvr.Core.Formats.CvrLayoutReader.Read(path);
        Assert.Equal(new[] { "DAC_000", "STR_000" }, installed.Rooms.Select(room => room.Name.ToString()).OrderBy(name => name).ToArray());
        Assert.Equal(1, installed.Rooms.Single(room => room.Name.ToString() == "DAC_000").X);
    }
}
