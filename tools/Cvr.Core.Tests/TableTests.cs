using Cvr.Core.Tables;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The table engine without Unreal: any DataTable, a column with a build suffix,
/// and one value written to a copy and read back. The tables come from the
/// machine's game folder when there is one, so the tests that need them step aside
/// when there is none.
/// </summary>
public class TableTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-tables-" + Guid.NewGuid().ToString("n"));

    public TableTests()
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
    public void A_column_name_loses_its_build_suffix()
    {
        Assert.Equal("RoomWidth", GameTables.Clean("RoomWidth_11_71F169734FF9A2C09273D39188C00"));
        Assert.Equal("Plain", GameTables.Clean("Plain"));
    }

    [Fact]
    public void The_catalog_lists_the_tables_and_marks_the_two_sheets()
    {
        string? game = Game();

        if (game is null) return;

        IReadOnlyList<TableCatalogEntry> catalog = GameTables.Catalog(game);

        Assert.True(catalog.Count > 10, $"the catalog held {catalog.Count} tables");
        Assert.Contains(catalog, entry => entry.Key == "DT_RoomParameter" && entry.IsSheet);
        Assert.Contains(catalog, entry => entry.Key == "DT_EnemyParameter" && entry.IsSheet);
        Assert.Contains(catalog, entry => entry.Key == "Item/DT_WeaponParameter");
        Assert.All(catalog, entry => Assert.True(entry.Bytes > 0));
    }

    [Fact]
    public void The_room_sheet_holds_DAC_000_with_a_writable_width_and_a_read_only_type()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport report = GameTables.Read(game, "DT_RoomParameter");

        Assert.Equal("SRoomParameter", report.RowStruct);
        Assert.NotNull(report.Sheet);
        Assert.Equal("Rooms", report.Sheet!.Title);

        GameTableRow room = Assert.Single(report.Rows, row => row.Name == "DAC_000");
        GameTableField width = Assert.Single(room.Fields, field => field.Name == "RoomWidth");
        Assert.True(width.Editable);
        Assert.True(int.TryParse(width.Value, out int value) && value > 0, $"the width was '{width.Value}'");

        Assert.Contains(room.Fields, field => field.Name == "MusicId" && field.Kind == "name");
        Assert.Contains(room.Fields, field => field.Name == "TimeLimit" && field.Editable);
        Assert.Contains(room.Fields, field => field.Name == "DoorList" && !field.Editable);

        // A room row holds only the values it sets: DAC_000 has no RoomType.
        Assert.DoesNotContain(room.Fields, field => field.Name == "RoomType");
    }

    [Fact]
    public void The_enemy_sheet_holds_Skeleton_with_writable_health()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport report = GameTables.Read(game, "DT_EnemyParameter");

        Assert.Equal("SEnemyParameter", report.RowStruct);
        Assert.NotNull(report.Sheet);
        Assert.Equal("Enemies", report.Sheet!.Title);

        GameTableRow skeleton = Assert.Single(report.Rows, row => row.Name == "Skeleton");
        GameTableField health = Assert.Single(skeleton.Fields, field => field.Name == "MaxHealth");

        Assert.True(health.Editable);
        Assert.True(int.TryParse(health.Value, out int value) && value > 0, $"the health was '{health.Value}'");
        Assert.Contains(skeleton.Fields, field => field.Name == "Weight" && field.Editable);
        Assert.Contains(skeleton.Fields, field => field.Name == "IsRandom" && field.Editable);
        Assert.Contains(skeleton.Fields, field => field.Name == "SpawnClass" && !field.Editable);
    }

    [Fact]
    public void A_room_width_written_to_a_copy_reads_back_and_leaves_every_other_value_alone()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "DT_RoomParameter.uasset");
        GameTableRow before = Assert.Single(GameTables.Read(game, "DT_RoomParameter").Rows, row => row.Name == "DAC_000");
        string was = Assert.Single(before.Fields, field => field.Name == "RoomWidth").Value;

        TableWriteResult result = GameTables.Set(game, "DT_RoomParameter", "DAC_000", "RoomWidth", "3", output);

        Assert.Equal("3", result.Value);
        Assert.False(result.DryRun);
        Assert.True(result.OtherValuesUnchanged);
        Assert.Equal(119, result.RowsBefore);
        Assert.Equal(result.RowsBefore, result.RowsAfter);
        Assert.True(File.Exists(output));

        // The game's own table did not change.
        string now = Assert.Single(GameTables.Read(game, "DT_RoomParameter").Rows, row => row.Name == "DAC_000")
            .Fields.Single(field => field.Name == "RoomWidth").Value;
        Assert.Equal(was, now);

        // The copy is the thing that changed.
        Assert.Equal("3", ValueOf(output, "DAC_000", "RoomWidth"));
    }

    [Fact]
    public void A_dry_run_checks_the_value_and_writes_nothing()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "dry.uasset");
        TableWriteResult result = GameTables.Set(game, "DT_RoomParameter", "DAC_000", "RoomWidth", "4", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(result.OtherValuesUnchanged);
        Assert.Equal("4", result.Value);
        Assert.False(File.Exists(output));
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_inside_the_game_table_folder_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(game, "Content", "DataTable", "DT_RoomParameter.uasset");
        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_RoomParameter", "DAC_000", "RoomWidth", "3", output));

        Assert.Contains("game's own table folder", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_this_build_only_reads_is_refused_by_name()
    {
        string? game = Game();

        if (game is null) return;

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_RoomParameter", "DAC_000", "DoorList", "1", Path.Combine(_root, "no.uasset")));

        Assert.Contains("reads but does not write", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "no.uasset")));
    }

    [Fact]
    public void A_row_or_a_value_that_is_not_there_is_refused_by_name()
    {
        string? game = Game();

        if (game is null) return;

        TableException row = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_RoomParameter", "NOWHERE_000", "RoomWidth", "1", Path.Combine(_root, "no.uasset")));

        Assert.Contains("no row named 'NOWHERE_000'", row.Message, StringComparison.Ordinal);

        TableException field = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_RoomParameter", "DAC_000", "RoofHeight", "1", Path.Combine(_root, "no.uasset")));

        Assert.Contains("has no value named 'RoofHeight'", field.Message, StringComparison.Ordinal);
    }

    /// <summary>Read one value of a written copy, with the same code the page uses.</summary>
    private static string ValueOf(string tablePath, string row, string field)
    {
        string game = Path.Combine(Path.GetDirectoryName(tablePath)!, "game-" + Guid.NewGuid().ToString("n")[..6]);
        string folder = Path.Combine(game, "Content", "DataTable");
        Directory.CreateDirectory(folder);

        File.Copy(tablePath, Path.Combine(folder, "DT_RoomParameter.uasset"), overwrite: true);

        return GameTables.Read(game, "DT_RoomParameter")
            .Rows.Single(item => item.Name == row)
            .Fields.Single(item => item.Name == field)
            .Value;
    }

    /// <summary>The game folder the tables are read from, when this machine has one.</summary>
    private static string? Game()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_GAME");

        if (named is not null && Directory.Exists(Path.Combine(named, "Content", "DataTable"))) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR",
            @"C:\Games\CVR\CVR",
        })
        {
            if (Directory.Exists(Path.Combine(folder, "Content", "DataTable"))) return folder;
        }

        return null;
    }
}
