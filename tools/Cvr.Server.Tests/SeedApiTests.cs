using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cvr.Core.Seeding;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The seed routes: the pick from the test game's Maps folder, the save check, and
/// opening the picked layout. The rule itself is tested in the core.
/// </summary>
public class SeedApiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-seed-api-" + Guid.NewGuid().ToString("n"));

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

    [Fact]
    public async Task A_seed_without_a_game_folder_is_a_typed_400()
    {
        await using var world = new World(_root);

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/seed", new { text = "MAP_000.CVR" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_game", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_seed_route_gives_the_number_the_index_and_the_pool_in_order()
    {
        await using var world = new World(_root);
        await world.Connect();
        File.Copy(world.MapFile, Path.Combine(Path.GetDirectoryName(world.MapFile)!, "MAP_001.cvr"));

        JsonElement pick = await world.Post("/api/seed", new { text = "MAP_000.CVR" });
        string[] pool = pick.GetProperty("pool").EnumerateArray().Select(name => name.GetString()!).ToArray();
        string[] listing = Directory.EnumerateFiles(Path.GetDirectoryName(world.MapFile)!, "*.cvr").Select(Path.GetFileName).ToArray()!;

        Assert.Equal(GameSeed.FromText("MAP_000.CVR"), pick.GetProperty("seed").GetInt32());
        Assert.Equal(listing, pool);
        Assert.Equal(2, pool.Length);
        Assert.Equal(pick.GetProperty("index").GetInt32(), Array.IndexOf(pool, pick.GetProperty("file").GetString()));
        Assert.False(pick.GetProperty("orderProven").GetBoolean());
        Assert.Contains("unproven", pick.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_seed_text_twice_gives_the_same_answer()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement first = await world.Post("/api/seed", new { text = "castle" });
        JsonElement second = await world.Post("/api/seed", new { text = "castle" });

        Assert.Equal(first.GetProperty("index").GetInt32(), second.GetProperty("index").GetInt32());
        Assert.Equal(first.GetProperty("file").GetString(), second.GetProperty("file").GetString());
    }

    [Fact]
    public async Task A_save_that_names_a_pool_file_is_compared_and_one_that_does_not_says_so()
    {
        await using var world = new World(_root);
        await world.Connect();

        string maps = Path.GetDirectoryName(world.MapFile)!;
        string named = Path.Combine(_root, "named.sav");
        string blank = Path.Combine(_root, "blank.sav");

        File.WriteAllBytes(named, new byte[32].Concat(Encoding.ASCII.GetBytes("MAP_000.cvr")).ToArray());
        File.WriteAllBytes(blank, Encoding.ASCII.GetBytes("a save with no layout name in it"));

        JsonElement compared = await world.Post("/api/seed/save", new { text = "MAP_000.CVR", save = named });
        JsonElement unknown = await world.Post("/api/seed/save", new { text = "MAP_000.CVR", save = blank });

        Assert.Equal("MAP_000.cvr", compared.GetProperty("save").GetProperty("name").GetString());
        Assert.True(compared.GetProperty("matches").GetBoolean());
        Assert.Contains("same file", compared.GetProperty("answer").GetString(), StringComparison.Ordinal);

        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("matches").ValueKind);
        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("save").GetProperty("name").ValueKind);
        Assert.Contains("nothing is compared", unknown.GetProperty("answer").GetString(), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(maps, "MAP_000.cvr")));
    }

    [Fact]
    public async Task Opening_the_picked_layout_opens_that_layout()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement answer = await world.Post("/api/seed/open", new { text = "MAP_000.CVR" });
        string file = answer.GetProperty("pick").GetProperty("file").GetString()!;

        Assert.Equal("MAP_000.cvr", file);
        Assert.Equal(file, answer.GetProperty("state").GetProperty("layout").GetProperty("name").GetString());
        Assert.Equal(118, answer.GetProperty("state").GetProperty("layout").GetProperty("rooms").GetInt32());
    }
}
