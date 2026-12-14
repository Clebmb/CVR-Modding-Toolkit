using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The tile grid of a room, without Unreal: a layer read, one cell painted, one
/// erased, on a copy of a real layer package. The package comes from the machine's
/// source project when there is one, so the tests that need it step aside when
/// there is none.
/// </summary>
public class RoomTilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-room-tiles-" + Guid.NewGuid().ToString("n"));

    public RoomTilesTests()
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
    public void A_package_that_is_not_there_says_so()
    {
        RoomTileException error = Assert.Throws<RoomTileException>(() =>
            RoomTiles.Read("DAC_000", Path.Combine(_root, "none.uasset")));

        Assert.Contains("no tile layer at", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_foreground_of_a_real_room_reads_its_grid()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        RoomTileReport report = RoomTiles.Read("DAC_000", layer);

        Assert.NotEmpty(report.Layers);

        RoomTileGrid foreground = report.Layers[0];
        Assert.True(foreground.WidthTiles > 0, $"the width was {foreground.WidthTiles}");
        Assert.True(foreground.HeightTiles > 0, $"the height was {foreground.HeightTiles}");
        Assert.Equal(foreground.WidthTiles * foreground.HeightTiles, foreground.Cells);
        Assert.True(foreground.Used > 0, "the foreground held no tile at all");
        Assert.Contains("TS_", foreground.TileSet, StringComparison.Ordinal);
    }

    [Fact]
    public void A_painted_cell_reads_back_and_holds_no_other_change()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        RoomTileReport report = RoomTiles.Read("DAC_000", layer);
        int[] before = RoomTiles.Cells("DAC_000", layer, 0);
        string output = Path.Combine(_root, "painted.uasset");

        RoomTileWriteResult result = RoomTiles.Paint("DAC_000", layer, 0, 3, 4, 5, 0, output);

        Assert.True(result.Proved);
        Assert.Equal(5, result.After);
        Assert.Equal(1, result.CellsChanged);
        Assert.True(File.Exists(output));

        int[] after = RoomTiles.Cells("DAC_000", output, 0);

        Assert.Equal(before.Length, after.Length);
        Assert.Equal(5, after[4 * report.Layers[0].WidthTiles + 3]);

        for (int index = 0; index < before.Length; index++)
        {
            if (index == 4 * report.Layers[0].WidthTiles + 3) continue;

            Assert.Equal(before[index], after[index]);
        }

        // The copy is a different file, and it is not the source.
        Assert.NotEqual(Path.GetFullPath(layer), Path.GetFullPath(output));
        Assert.True(new FileInfo(output).Length > 0);
    }

    [Fact]
    public void An_erased_cell_holds_no_tile_and_the_read_back_agrees()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        int[] before = RoomTiles.Cells("DAC_000", layer, 0);
        int used = Array.FindIndex(before, cell => (cell & RoomTiles.IndexMask) != RoomTiles.IndexMask && cell != RoomTiles.Empty);

        if (used < 0) return;

        RoomTileReport report = RoomTiles.Read("DAC_000", layer);
        int across = report.Layers[0].WidthTiles;
        string output = Path.Combine(_root, "erased.uasset");

        RoomTileWriteResult result = RoomTiles.Erase("DAC_000", layer, 0, used % across, used / across, output);

        Assert.Equal(RoomTiles.Empty, result.After);
        Assert.Equal(RoomTiles.Empty, RoomTiles.Cells("DAC_000", output, 0)[used]);
        Assert.Contains("no tile", RoomTiles.TileOf(result.After), StringComparison.Ordinal);
    }

    [Fact]
    public void A_dry_run_writes_nothing_and_says_what_it_would_do()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        string output = Path.Combine(_root, "dry.uasset");
        RoomTileWriteResult result = RoomTiles.Paint("DAC_000", layer, 0, 0, 0, 2, 0, output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("dry run", result.Summary, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_cell_outside_the_grid_is_refused()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        RoomTileException error = Assert.Throws<RoomTileException>(() =>
            RoomTiles.Paint("DAC_000", layer, 0, 9999, 9999, 1, 0, Path.Combine(_root, "outside.uasset")));

        Assert.Contains("is outside the", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "outside.uasset")));
    }

    [Fact]
    public void A_layer_that_is_not_there_and_a_negative_tile_are_each_refused()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        RoomTileException layerError = Assert.Throws<RoomTileException>(() =>
            RoomTiles.Paint("DAC_000", layer, 7, 0, 0, 1, 0, Path.Combine(_root, "no-layer.uasset")));

        Assert.Contains("layer 7 is not one of them", layerError.Message, StringComparison.Ordinal);

        RoomTileException tileError = Assert.Throws<RoomTileException>(() =>
            RoomTiles.Paint("DAC_000", layer, 0, 0, 0, -2, 0, Path.Combine(_root, "no-tile.uasset")));

        Assert.Contains("is not a tile of the sheet", tileError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_write_into_the_game_folder_is_refused()
    {
        string? layer = Copy("DAC_000_FG");

        if (layer is null) return;

        string game = Path.Combine(_root, "game");
        string inside = Path.Combine(game, "Content", "Level", "DAC", "DAC_000_FG.uasset");

        RoomTileException error = Assert.Throws<RoomTileException>(() =>
            RoomTiles.Paint("DAC_000", layer, 0, 0, 0, 1, 0, inside, gameFolder: game));

        Assert.Contains("install step", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A copy of one real layer package, when the source project is on this machine.</summary>
    private string? Copy(string name)
    {
        string? source = null;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR\Content\Level\DAC",
            @"C:\Games\CVR\CVR\Content\Level\DAC",
        })
        {
            string candidate = Path.Combine(folder, name + ".uasset");

            if (File.Exists(candidate))
            {
                source = candidate;
                break;
            }
        }

        if (source is null) return null;

        string copy = Path.Combine(_root, name + ".uasset");
        File.Copy(source, copy, overwrite: true);

        return copy;
    }
}
