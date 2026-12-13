using System.Security.Cryptography;
using Cvr.Core.Collision;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 32: the tile collision of a room. His foreground tile map reads with its
/// layers, tile sets and shapes; a copy with no change gives the same bytes; the
/// thickness is written and read back; and a room with no foreground map, a thickness
/// out of range and a copy over the game's file are refused with a sentence.
/// </summary>
public class CollisionTests
{
    [Fact]
    public void The_real_foreground_reads_with_its_layers_sets_and_shapes()
    {
        string? game = Game();

        if (game is null) return;

        CollisionReport report = RoomCollision.Read(game, "DAC_000");

        Assert.Equal(48, report.MapWidth);
        Assert.Equal(28, report.MapHeight);
        Assert.Equal(16, report.TileWidth);
        Assert.Equal(64, report.Thickness);
        Assert.Equal(2, report.Layers.Count);
        Assert.Contains(report.Sets, set => set.Name == "TS_Collision");
        Assert.Contains(report.Sets, set => set.Name == "TS_DAC");
        Assert.True(report.CollisionCells > 0, "the room has no colliding cell");
        Assert.All(report.Layers, layer => Assert.True(layer.Used > 0));
        Assert.True(report.Sets.Single(set => set.Name == "TS_Collision").Shapes > 0);
        Assert.Contains(report.Notes, note => note.Contains("reads those shapes", StringComparison.Ordinal));
    }

    [Fact]
    public void A_copy_with_no_change_gives_the_input_bytes()
    {
        string? game = Game();

        if (game is null) return;

        string source = RoomCollision.PathOf(game, "DAC_000");
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000_FG.uasset");
        CollisionWriteResult result = RoomCollision.SetThickness(game, "DAC_000", 64, output);

        Assert.True(result.Proved, result.Summary);
        Assert.Equal(Sha(source), Sha(output));
        Assert.Equal(result.BytesBefore, result.BytesAfter);
    }

    [Fact]
    public void The_thickness_is_written_and_read_back_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        string source = RoomCollision.PathOf(game, "DAC_000");
        string before = Sha(source);
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000_FG.uasset");
        CollisionWriteResult result = RoomCollision.SetThickness(game, "DAC_000", 48, output);

        Assert.True(result.Proved, result.Summary);

        CollisionReport copy = RoomCollision.ReadFile(output, game, "DAC_000");
        CollisionReport real = RoomCollision.Read(game, "DAC_000");

        Assert.Equal(48, copy.Thickness);
        Assert.Equal(Lines(real.Layers), Lines(copy.Layers));
        Assert.Equal(real.CollisionCells, copy.CollisionCells);
        Assert.Equal(before, Sha(source));
        Assert.Equal(64, real.Thickness);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000_FG.uasset");
        CollisionWriteResult result = RoomCollision.SetThickness(game, "DAC_000", 32, output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void A_room_with_no_foreground_a_bad_thickness_and_a_copy_over_the_game_are_refused()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "copy.uasset");

        CollisionException none = Assert.Throws<CollisionException>(() => RoomCollision.Read(game, "DAC_003"));
        Assert.Contains("has no foreground tile map", none.Message, StringComparison.Ordinal);

        CollisionException zero = Assert.Throws<CollisionException>(() => RoomCollision.SetThickness(game, "DAC_000", 0, output));
        Assert.Contains("is not a thickness this build writes", zero.Message, StringComparison.Ordinal);

        CollisionException wide = Assert.Throws<CollisionException>(() => RoomCollision.SetThickness(game, "DAC_000", 5000, output));
        Assert.Contains("is not a thickness this build writes", wide.Message, StringComparison.Ordinal);

        CollisionException over = Assert.Throws<CollisionException>(() =>
            RoomCollision.SetThickness(game, "DAC_000", 32, RoomCollision.PathOf(game, "DAC_000")));
        Assert.Contains("never over the game's own file", over.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_shape_a_cell_points_at_is_read_and_a_missing_tile_set_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        CollisionReport report = RoomCollision.Read(game, "DAC_000");
        CollisionSet collision = report.Sets.Single(set => set.Name == "TS_Collision");
        CollisionLayer layer = report.Layers.Single(item => item.Sets.Contains("TS_Collision"));

        Assert.Equal(8, collision.WidthInTiles);
        Assert.Equal(8, collision.HeightInTiles);
        Assert.True(layer.CollisionCells > 0 && layer.CollisionCells <= layer.Used);
        Assert.Equal(report.Layers.Sum(item => item.CollisionCells), report.CollisionCells);
        Assert.True(report.Shapes >= collision.TilesWithShapes);
    }

    /// <summary>Each layer as one line, so a list of tile set names compares by value.</summary>
    private static string[] Lines(IReadOnlyList<CollisionLayer> layers) =>
        layers.Select(layer => $"{layer.Name}|{layer.Collides}|{layer.Cells}|{layer.Used}|{layer.CollisionCells}|{string.Join(",", layer.Sets)}").ToArray();

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "Level", "DAC", "DAC_000_FG.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-collision-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
