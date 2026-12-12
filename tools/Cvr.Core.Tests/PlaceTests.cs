using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Placing a copy of an actor at a place, without Unreal. The room package comes
/// from the machine's game folder when there is one, so the tests that need it
/// step aside when there is none.
/// </summary>
public class PlaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-place-" + Guid.NewGuid().ToString("n"));

    public PlaceTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public void A_place_of_an_actor_that_is_not_there_says_so()
    {
        string? package = Copy();

        if (package is null) return;

        string output = Path.Combine(_root, "none.umap");

        RoomEditException error = Assert.Throws<RoomEditException>(() =>
            RoomEditor.Place("DAC_000", package, "NoSuchActor", new ActorPlace(0, 0, 0, 0, 0, 0), output));

        Assert.Contains("no actor named 'NoSuchActor'", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_placed_copy_lands_at_the_place_given_and_every_other_actor_stays()
    {
        string? package = Copy();

        if (package is null) return;

        string output = Path.Combine(_root, "placed.umap");
        RoomActorReport before = RoomPackage.Read("DAC_000", package);

        RoomEditResult result = RoomEditor.Place("DAC_000", package, "BP_ItemChest_C_1", new ActorPlace(512, 0, 2048, 0, 180, 0), output);

        Assert.Equal("place", result.Kind);
        Assert.True(result.ActorsMatch);
        Assert.True(result.OthersUnchanged);
        Assert.True(result.Parses);
        Assert.Equal(before.Actors.Count + 1, result.ActorsAfter.Count);

        RoomActor copy = Assert.Single(result.ActorsAfter, actor => actor.Name.StartsWith("BP_ItemChest_C_1_copy", StringComparison.Ordinal));
        Assert.Equal(512, copy.X);
        Assert.Equal(2048, copy.Z);
        Assert.Equal("BP_ItemChest", copy.Kind);

        // The actor the copy came from did not move.
        RoomActor original = Assert.Single(result.ActorsAfter, actor => actor.Name == "BP_ItemChest_C_1");
        RoomActor was = Assert.Single(before.Actors, actor => actor.Name == "BP_ItemChest_C_1");
        Assert.Equal(was, original);

        Assert.True(File.Exists(output));
        Assert.Equal(before.Actors.Count + 1, RoomPackage.Read("DAC_000", output).Actors.Count);
    }

    /// <summary>Copy the game's own DAC_000 package into the test folder, when there is one.</summary>
    private string? Copy()
    {
        string? source = Find();

        if (source is null) return null;

        string copy = Path.Combine(_root, "DAC_000.umap");
        File.Copy(source, copy, overwrite: true);

        return copy;
    }

    private static string? Find()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_ROOM_PACKAGE");

        if (named is not null && File.Exists(named)) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR\Content\Level\DAC\DAC_000.umap",
            @"C:\Games\CVR\CVR\Content\Level\DAC\DAC_000.umap",
        })
        {
            if (File.Exists(folder)) return folder;
        }

        return null;
    }
}
