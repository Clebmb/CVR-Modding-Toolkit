using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

[Collection("Game copy")]
public class RoomPackageTests
{
    [Fact]
    public void A_room_package_is_the_level_folder_named_after_the_room()
    {
        Assert.Equal(
            Path.Combine("game", "Content", "Level", "DAC", "DAC_000.umap"),
            RoomPackage.PathOf("game", "DAC_000"));
        Assert.Equal(
            Path.Combine("game", "Content", "Level", "MET", "MET_049.umap"),
            RoomPackage.PathOf("game", "MET_049"));
    }

    [Fact]
    public void Every_transition_room_shares_one_package()
    {
        Assert.Equal(
            Path.Combine("game", "Content", "Level", "Transition", "Transition.umap"),
            RoomPackage.PathOf("game", "Transition"));
        Assert.Equal(
            Path.Combine("game", "Content", "Level", "Transition", "Transition.umap"),
            RoomPackage.PathOf("game", "Transition.2"));
    }

    [Fact]
    public void A_name_without_an_area_is_refused()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => RoomPackage.PathOf("game", "DAC"));

        Assert.Contains("DAC_000", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_package_is_reported_with_its_path()
    {
        string path = Path.Combine(Path.GetTempPath(), "cvr-nope-" + Guid.NewGuid().ToString("n"), "DAC_000.umap");

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => RoomPackage.Read("DAC_000", path));

        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_actor_drops_the_class_suffix_and_says_where_it_is()
    {
        var actor = new RoomActor("BP_CandleSmall_DAC_C_1", "BP_CandleSmall_DAC_C", 672, 0.0075, 128, 0, 90, 0);

        Assert.Equal("BP_CandleSmall_DAC", actor.Kind);
        Assert.Equal("BP_CandleSmall_DAC BP_CandleSmall_DAC_C_1 at (672, 0.01, 128)", actor.Describe());
    }

    [Fact]
    public void A_class_without_the_suffix_is_left_alone()
    {
        Assert.Equal("Brush", new RoomActor("Brush_0", "Brush", 0, 0, 0, 0, 0, 0).Kind);
    }

    [Fact]
    public void Actor_kinds_are_counted_largest_first()
    {
        var report = new RoomActorReport("DAC_000", "x.umap", 10, new[]
        {
            new RoomActor("A_1", "BP_Candle_C", 0, 0, 0, 0, 0, 0),
            new RoomActor("A_2", "BP_Candle_C", 0, 0, 0, 0, 0, 0),
            new RoomActor("B_1", "BP_Chest_C", 0, 0, 0, 0, 0, 0),
            new RoomActor("C_0", "Brush", 0, 0, 0, 0, 0, 0),
        }, 3);

        Assert.Equal(4, report.Actors.Count);
        Assert.Equal(new[] { ("BP_Candle", 2), ("BP_Chest", 1), ("Brush", 1) }, report.Kinds.ToArray());
    }

    /// <summary>
    /// The real proof needs a game copy, which this repo does not carry. Set
    /// CVR_GAME to a game folder to run it; the numbers below are from game 0.5.1
    /// on 11 December 2026.
    /// </summary>
    [Fact]
    public void Dac_000_reads_sixteen_actors_and_writes_back_identically()
    {
        string? game = Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            return;
        }

        string path = RoomPackage.PathOf(game, "DAC_000");
        RoomActorReport report = RoomPackage.Read("DAC_000", path);

        Assert.Equal(16, report.Actors.Count);
        Assert.Contains(report.Actors, actor => actor.Kind == "BP_CandleLarge_DAC");
        Assert.Contains(report.Actors, actor => actor.Kind == "BP_SaveStation");
        Assert.Contains(report.Actors, actor => actor is { Kind: "BP_PlayerStart", X: 512, Z: 220 });

        string copy = Path.Combine(Path.GetTempPath(), "cvr-room-test", "DAC_000.umap");
        WriteCheck check = RoomPackage.Check("DAC_000", path, copy);

        Assert.True(check.SameBytes, "the package reader did not write the same bytes");
        Assert.True(check.SameActors);
        Assert.Equal(16, check.Actors);
    }
}
