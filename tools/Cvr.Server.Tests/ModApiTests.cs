using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The mod routes, over one temporary game folder. Every test here writes only
/// inside the temp folder the world made.
/// </summary>
public class ModApiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-mods-api-" + Guid.NewGuid().ToString("n"));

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

    private string Mod(string name, string target, string version = "1.0.0")
    {
        string folder = Path.Combine(_root, "mod-" + name);
        string file = Path.Combine(folder, target.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "layout " + name);
        File.WriteAllText(Path.Combine(folder, "mod.json"), $$"""
        { "name": "{{name}}", "version": "{{version}}", "author": "the page test", "description": "one file", "loadOrder": 2, "files": [ { "path": "{{target}}" } ] }
        """);

        return folder;
    }

    [Fact]
    public async Task Mods_need_a_game_folder_and_a_fresh_one_holds_none()
    {
        await using var world = new World(_root);

        HttpResponseMessage refused = await world.Client.GetAsync("/api/mods");
        JsonElement error = await World.Read(refused);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("no_game", error.GetProperty("error").GetProperty("code").GetString());

        await world.Connect();

        JsonElement mods = await world.Get("/api/mods");

        Assert.Equal(0, mods.GetProperty("count").GetInt32());
        Assert.Empty(mods.GetProperty("mods").EnumerateArray());
        Assert.Equal(world.Game, mods.GetProperty("game").GetString());
    }

    [Fact]
    public async Task Pack_writes_an_archive_and_verify_agrees_with_it()
    {
        await using var world = new World(_root);
        string folder = Mod("page-mod", "Maps/MOD_000.cvr");

        JsonElement packed = await world.Post("/api/mods/pack", new { folder, output = "" });

        string archive = packed.GetProperty("archive").GetString()!;

        Assert.Equal(Path.Combine(_root, "mod-page-mod.cvrmod"), archive);
        Assert.True(File.Exists(archive));
        Assert.True(packed.GetProperty("bytes").GetInt64() > 0);
        Assert.Equal(64, packed.GetProperty("sha256").GetString()!.Length);

        JsonElement check = await world.Post("/api/mods/verify", new { file = archive });

        Assert.True(check.GetProperty("ok").GetBoolean());
        Assert.Equal(0, check.GetProperty("bad").GetInt32());
        Assert.Equal("page-mod", check.GetProperty("manifest").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Verify_names_an_archive_whose_file_changed()
    {
        await using var world = new World(_root);
        string folder = Mod("changed", "Maps/CHANGED.cvr");
        JsonElement packed = await world.Post("/api/mods/pack", new { folder, output = "" });
        string archive = packed.GetProperty("archive").GetString()!;

        // Rewrite the entry, the way a bad copy would.
        using (var stream = new FileStream(archive, FileMode.Open, FileAccess.ReadWrite))
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update))
        {
            zip.GetEntry("Maps/CHANGED.cvr")!.Delete();

            using Stream write = zip.CreateEntry("Maps/CHANGED.cvr").Open();
            write.Write("not the packed bytes"u8);
        }

        JsonElement check = await world.Post("/api/mods/verify", new { file = archive });

        Assert.False(check.GetProperty("ok").GetBoolean());
        Assert.Equal(1, check.GetProperty("bad").GetInt32());
        Assert.Equal("changed", check.GetProperty("entries")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Install_lists_and_uninstall_takes_the_mod_away()
    {
        await using var world = new World(_root);
        await world.Connect();

        JsonElement packed = await world.Post("/api/mods/pack", new { folder = Mod("page-mod", "Maps/MOD_000.cvr"), output = "" });
        string archive = packed.GetProperty("archive").GetString()!;

        JsonElement installed = await world.Post("/api/mods/install", new { file = archive, force = false });

        Assert.False(installed.GetProperty("unchanged").GetBoolean());
        Assert.True(File.Exists(Path.Combine(world.Game, "Maps", "MOD_000.cvr")));

        JsonElement mods = await world.Get("/api/mods");

        Assert.Equal(1, mods.GetProperty("count").GetInt32());

        JsonElement row = mods.GetProperty("mods")[0];

        Assert.Equal("page-mod", row.GetProperty("name").GetString());
        Assert.Equal("1.0.0", row.GetProperty("version").GetString());
        Assert.Equal("the page test", row.GetProperty("author").GetString());
        Assert.Equal(1, row.GetProperty("files").GetInt32());
        Assert.Equal(2, row.GetProperty("loadOrder").GetInt32());

        JsonElement removed = await world.Post("/api/mods/uninstall", new { name = "page-mod" });

        Assert.Equal(1, removed.GetProperty("removed").GetInt32());
        Assert.False(File.Exists(Path.Combine(world.Game, "Maps", "MOD_000.cvr")));
        Assert.Equal(0, (await world.Get("/api/mods")).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task A_second_install_needs_force_and_says_so()
    {
        await using var world = new World(_root);
        await world.Connect();

        string first = (await world.Post("/api/mods/pack", new { folder = Mod("twice", "Maps/TWICE.cvr", "1.0.0"), output = Path.Combine(_root, "one.cvrmod") })).GetProperty("archive").GetString()!;
        string second = (await world.Post("/api/mods/pack", new { folder = Mod("twice", "Maps/TWICE.cvr", "2.0.0"), output = Path.Combine(_root, "two.cvrmod") })).GetProperty("archive").GetString()!;

        await world.Post("/api/mods/install", new { file = first, force = false });

        // The same archive again writes nothing.
        JsonElement same = await world.Post("/api/mods/install", new { file = first, force = false });
        Assert.True(same.GetProperty("unchanged").GetBoolean());

        // Another version of the same mod is a conflict until the person forces it.
        HttpResponseMessage again = await world.Client.PostAsJsonAsync("/api/mods/install", new { file = second, force = false });
        JsonElement error = await World.Read(again);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("mod_conflict", error.GetProperty("error").GetProperty("code").GetString());

        JsonElement forced = await world.Post("/api/mods/install", new { file = second, force = true });
        Assert.Equal("2.0.0", forced.GetProperty("manifest").GetProperty("version").GetString());
    }

    [Fact]
    public async Task A_mod_that_writes_outside_Maps_is_refused_with_one_error_shape()
    {
        await using var world = new World(_root);
        await world.Connect();

        string archive = (await world.Post("/api/mods/pack", new { folder = Mod("escape", "Content/Level/STR/STR_000.umap"), output = "" })).GetProperty("archive").GetString()!;

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/mods/install", new { file = archive, force = false });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("mod_bad", error.GetProperty("error").GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("error").GetProperty("requestId").GetString()));
        Assert.False(File.Exists(Path.Combine(world.Game, "Content", "Level", "STR", "STR_000.umap.bak")));
    }

    [Fact]
    public async Task A_missing_archive_is_a_typed_404()
    {
        await using var world = new World(_root);
        await world.Connect();

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/mods/verify", new { file = Path.Combine(_root, "not-here.cvrmod") });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("mod_file_missing", error.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Known_folders_come_with_a_name_and_a_kind()
    {
        await using var world = new World(_root);

        JsonElement games = await world.Get("/api/games");

        Assert.True(games.GetProperty("folders").GetArrayLength() >= 1);

        foreach (JsonElement folder in games.GetProperty("folders").EnumerateArray())
        {
            Assert.False(string.IsNullOrWhiteSpace(folder.GetProperty("name").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(folder.GetProperty("path").GetString()));
            Assert.Contains(folder.GetProperty("kind").GetString(), new[] { "shipped", "source", "unknown" });
        }

        await world.Connect();

        JsonElement connected = await world.Get("/api/games");

        Assert.Equal(world.Game, connected.GetProperty("current").GetProperty("path").GetString());
    }
}
