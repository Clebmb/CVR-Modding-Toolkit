using Cvr.Core.Layers;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 30: the layers of a room. The real DAC_000 holds three, and one is moved
/// in a copy and read back while the other two stay where they were.
/// </summary>
public class LayerTests
{
    [Fact]
    public void The_real_room_holds_three_layers_that_carry_a_tile_map()
    {
        string? game = Game();

        if (game is null) return;

        RoomLayersReport report = RoomLayers.Read(game, "DAC_000");

        Assert.Equal(3, report.Layers.Count);
        Assert.Equal(new[] { "BP_RoomLayer_C_1", "BP_RoomLayer_C_3", "BP_RoomLayer_C_4" },
            report.Layers.Select(layer => layer.Actor).ToArray());
        Assert.All(report.Layers, layer => Assert.False(string.IsNullOrWhiteSpace(layer.TileMap)));
        Assert.All(report.Layers, layer => Assert.NotEqual(0, layer.Z));
        Assert.True(report.Bytes > 0);
    }

    [Fact]
    public void A_layer_is_moved_in_a_copy_and_the_others_stay_put()
    {
        string? game = Game();

        if (game is null) return;

        RoomLayersReport before = RoomLayers.Read(game, "DAC_000");
        LayerPlace layer = before.Layers.Single(item => item.Actor == "BP_RoomLayer_C_1");

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        LayerMoveResult result = RoomLayers.Move(game, "DAC_000", layer.Actor, layer.X + 16, layer.Y, layer.Z, output);

        Assert.True(result.Proved, result.Summary);
        Assert.True(File.Exists(output));

        List<LayerPlace> copy = RoomLayers.ReadLayers("DAC_000", output);
        LayerPlace moved = copy.Single(item => item.Actor == layer.Actor);
        Assert.Equal(layer.X + 16, moved.X, 3);
        Assert.Equal(layer.Y, moved.Y, 3);
        Assert.Equal(layer.Z, moved.Z, 3);

        foreach (LayerPlace other in before.Layers.Where(item => item.Actor != layer.Actor))
        {
            LayerPlace same = copy.Single(item => item.Actor == other.Actor);
            Assert.Equal(other.X, same.X, 3);
            Assert.Equal(other.Y, same.Y, 3);
            Assert.Equal(other.Z, same.Z, 3);
        }

        // The game's own package still holds the old place.
        LayerPlace still = RoomLayers.Read(game, "DAC_000").Layers.Single(item => item.Actor == layer.Actor);
        Assert.Equal(layer.X, still.X, 3);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        LayerMoveResult result = RoomLayers.Move(game, "DAC_000", "BP_RoomLayer_C_1", 10, 20, 30, output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(result.Proved);
        Assert.False(File.Exists(output));
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void An_actor_that_is_not_a_layer_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();

        LayerException error = Assert.Throws<LayerException>(() =>
            RoomLayers.Move(game, "DAC_000", "BP_ItemChest_C_1", 0, 0, 0, Path.Combine(folder.Path, "DAC_000.umap")));

        Assert.Contains("BP_ItemChest_C_1", error.Message, StringComparison.Ordinal);
        Assert.Contains("no layer named", error.Message, StringComparison.Ordinal);

        LayerException missing = Assert.Throws<LayerException>(() =>
            RoomLayers.Move(game, "DAC_000", "NoSuchLayer", 0, 0, 0, Path.Combine(folder.Path, "DAC_000.umap")));

        Assert.Contains("NoSuchLayer", missing.Message, StringComparison.Ordinal);
    }

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "Level", "DAC", "DAC_000.umap"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-layers-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
