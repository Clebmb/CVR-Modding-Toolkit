using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The room package routes: move, copy and delete write a copy, and only the
/// install route writes in the game folder. The tests use a real room package when
/// the machine has one; without it they check the typed refusals.
/// </summary>
public class RoomApiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-room-api-" + Guid.NewGuid().ToString("n"));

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
    public async Task A_room_edit_without_a_game_folder_is_a_typed_400()
    {
        await using var world = new World(_root);

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/move", new { room = "DAC_000", actor = "X", x = 0, y = 0, z = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no_game", (await World.Read(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_room_edit_for_a_missing_package_says_so_and_writes_nothing()
    {
        await using var world = new World(_root);
        await world.Connect();

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/delete", new { room = "DAC_000", actor = "X" });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_room_edit", error.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("no room package at", error.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_room_edit_writes_a_copy_and_the_install_route_puts_it_in_the_game()
    {
        await using var world = new World(_root);
        string? package = Package(world);
        await world.Connect();

        if (package is null) return;

        RoomActor actor = RoomPackage.Read("DAC_000", package).Actors[0];
        string target = Path.Combine(world.Game, "Content", "Level", "DAC", "DAC_000.umap");
        byte[] inGame = File.ReadAllBytes(target);

        JsonElement edited = await world.Post("/api/room/move", new { room = "DAC_000", actor = actor.Name, x = 1, y = 2, z = 3 });

        Assert.Equal("move", edited.GetProperty("kind").GetString());
        Assert.True(edited.GetProperty("checks").GetProperty("actorsMatch").GetBoolean());
        Assert.True(edited.GetProperty("checks").GetProperty("othersUnchanged").GetBoolean());
        Assert.True(edited.GetProperty("changedBytes").GetInt32() > 0);

        string copy = edited.GetProperty("output").GetString()!;
        Assert.True(File.Exists(copy));

        // The edit went to a copy of its own, and the game's package is untouched.
        Assert.NotEqual(copy, target);
        Assert.Equal(inGame, File.ReadAllBytes(target));

        JsonElement install = await world.Post("/api/room/install", new { room = "DAC_000", path = copy });
        string? backup = install.GetProperty("backup").GetString();

        Assert.Equal(target, install.GetProperty("target").GetString());
        Assert.NotNull(backup);
        Assert.Equal(target + ".bak", backup);
        Assert.Equal(inGame, File.ReadAllBytes(target + ".bak"));
        Assert.Contains(RoomPackage.Read("DAC_000", target).Actors, item => item.Name == actor.Name && item.X == 1);
    }

    [Fact]
    public async Task A_room_edit_refuses_to_write_in_the_game_folder()
    {
        await using var world = new World(_root);
        string? package = Package(world);
        await world.Connect();

        if (package is null) return;

        RoomActor actor = RoomPackage.Read("DAC_000", package).Actors[0];
        string inside = Path.Combine(world.Game, "Content", "Level", "DAC", "DAC_000.umap");

        HttpResponseMessage response = await world.Client.PostAsJsonAsync("/api/room/delete", new { room = "DAC_000", actor = actor.Name, output = inside });
        JsonElement error = await World.Read(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_room_edit", error.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("install step", error.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.True(File.Exists(package));
    }

    /// <summary>Copy the game's DAC_000 package into the test game folder, when the machine has one.</summary>
    private static string? Package(World world)
    {
        string? named = Environment.GetEnvironmentVariable("CVR_ROOM_PACKAGE");
        string? source = named is not null && File.Exists(named)
            ? named
            : new[]
            {
                @"C:\Users\User\Documents\CVR\Content\Level\DAC\DAC_000.umap",
                @"C:\Games\CVR\CVR\Content\Level\DAC\DAC_000.umap",
            }.FirstOrDefault(File.Exists);

        if (source is null) return null;

        string target = Path.Combine(world.Game, "Content", "Level", "DAC", "DAC_000.umap");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);

        return target;
    }
}
