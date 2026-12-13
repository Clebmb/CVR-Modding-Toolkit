using Cvr.Core.Drops;
using Cvr.Core.Rooms;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The drop tables without Unreal: a row is an item, a column keeps a build suffix,
/// and one value of one row is written to a copy and read back. The tables come
/// from the machine's game folder when there is one, so the tests that need them
/// step aside when there is none.
/// </summary>
public class DropTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-drops-" + Guid.NewGuid().ToString("n"));

    public DropTests()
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
        Assert.Equal("DropRatio", DropTables.Clean("DropRatio_3_D48368B54C913CB10499E9A2401D1F8A"));
        Assert.Equal("EffectValue", DropTables.Clean("EffectValue_13_60DAE0CA49804E4F9B59BD91334D0DDD"));
        Assert.Equal("Plain", DropTables.Clean("Plain"));
    }

    [Fact]
    public void A_table_this_build_does_not_know_is_refused_with_the_three_it_has()
    {
        DropException error = Assert.Throws<DropException>(() => DropTables.PathOf(_root, "spells"));

        Assert.Contains("enemy, candle or candle-group", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_table_that_is_not_there_says_so()
    {
        DropException error = Assert.Throws<DropException>(() => DropTables.Read(_root, "enemy"));

        Assert.Contains("no drop table at", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_enemy_table_holds_one_row_per_item_with_a_drop_ratio()
    {
        string? game = Game();

        if (game is null) return;

        DropTableReport report = DropTables.Read(game, "enemy");

        Assert.Equal(13, report.Rows.Count);
        Assert.Equal("SEnemyDropParameter", report.RowStruct);

        DropRow potion = Assert.Single(report.Rows, row => row.Name == "Potion");
        DropField ratio = Assert.Single(potion.Fields);
        Assert.Equal("DropRatio", ratio.Name);
        Assert.True(ratio.Editable);
        Assert.True(int.TryParse(ratio.Value, out int value) && value > 0, $"the ratio was '{ratio.Value}'");
    }

    [Fact]
    public void A_dry_run_names_the_value_and_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        int before = int.Parse(DropTables.Read(game, "enemy").Rows.Single(row => row.Name == "Potion").Fields.Single().Value);
        string output = Path.Combine(_root, "enemy.uasset");
        DropWriteResult result = DropTables.Set(game, "enemy", "Potion", "DropRatio", "30", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.False(File.Exists(output));
        Assert.Equal("30", result.Value);
        Assert.True(result.SameRows);
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Equal(before, int.Parse(DropTables.Read(game, "enemy").Rows.Single(row => row.Name == "Potion").Fields.Single().Value));
    }

    [Fact]
    public void A_drop_row_that_names_no_item_fails_the_gate_rule()
    {
        var facts = new GameFacts(
            "fixture",
            new[] { new GameRow("DT_ItemParameter", "Potion", new Dictionary<string, string>()) },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new[] { new DropReference("DT_EnemyDropParameter", "NoSuchItem", "NoSuchItem") },
            Array.Empty<SaveItemReference>(),
            Array.Empty<ChestFlagReference>(),
            Array.Empty<TextureFact>(),
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<RoomSize>(),
            Array.Empty<AssetReference>());

        Finding finding = GameValidator.Validate(facts).Findings.Single(item => item.Code == FindingCodes.ItemRowMissing);

        Assert.True(finding.IsError);
        Assert.Equal("DT_EnemyDropParameter.uasset", finding.File);
        Assert.Equal("NoSuchItem", finding.Row);
    }

    [Fact]
    public void The_candle_table_holds_one_row_per_drop_and_a_value_that_can_be_set()
    {
        string? game = Game();

        if (game is null) return;

        DropTableReport report = DropTables.Read(game, "candle");

        Assert.Equal(11, report.Rows.Count);
        Assert.Equal("SCandleDropParameter", report.RowStruct);

        DropRow heart = Assert.Single(report.Rows, row => row.Name == "HeartSmall");
        Assert.Contains(heart.Fields, field => field.Name == "EffectValue" && field.Editable);
        Assert.Contains(heart.Fields, field => field.Name == "Sprite" && !field.Editable);
    }

    [Fact]
    public void The_group_table_holds_the_drop_groups()
    {
        string? game = Game();

        if (game is null) return;

        DropTableReport report = DropTables.Read(game, "candle-group");

        Assert.Equal(6, report.Rows.Count);
        Assert.Contains(report.Rows, row => row.Name == "Heart");
    }

    [Fact]
    public void A_ratio_written_to_a_copy_reads_back_and_leaves_the_other_rows_alone()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "DT_EnemyDropParameter.uasset");
        DropTableReport before = DropTables.Read(game, "enemy");
        DropRow potion = Assert.Single(before.Rows, row => row.Name == "Potion");
        string was = Assert.Single(potion.Fields).Value;

        DropWriteResult result = DropTables.Set(game, "enemy", "Potion", "DropRatio", "30", output);

        Assert.Equal("30", result.Value);
        Assert.Equal(13, result.RowsBefore);
        Assert.Equal(13, result.RowsAfter);
        Assert.True(result.SameRows);
        Assert.True(File.Exists(output));

        DropRow after = Assert.Single(DropTables.Read(game, "enemy").Rows, row => row.Name == "Potion");
        Assert.Equal(was, Assert.Single(after.Fields).Value);

        // The copy is the thing that changed.
        Assert.Equal("30", Read(output, "Potion"));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_refused_and_nothing_is_written()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "refused.uasset");

        DropException error = Assert.Throws<DropException>(() =>
            DropTables.Set(game, "enemy", "Potion", "DropRatio", "often", output));

        Assert.Contains("is not a value", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_row_or_a_value_that_is_not_there_is_refused_by_name()
    {
        string? game = Game();

        if (game is null) return;

        DropException row = Assert.Throws<DropException>(() =>
            DropTables.Set(game, "enemy", "NoSuchItem", "DropRatio", "1", Path.Combine(_root, "no.uasset")));

        Assert.Contains("no row named 'NoSuchItem'", row.Message, StringComparison.Ordinal);

        DropException field = Assert.Throws<DropException>(() =>
            DropTables.Set(game, "enemy", "Potion", "NoSuchValue", "1", Path.Combine(_root, "no.uasset")));

        Assert.Contains("has no value named 'NoSuchValue'", field.Message, StringComparison.Ordinal);
    }

    /// <summary>Read one row of a table from a copy, with the same code the page uses.</summary>
    private static string Read(string tablePath, string row)
    {
        string game = Path.Combine(Path.GetDirectoryName(tablePath)!, "game");
        string folder = Path.Combine(game, "Content", "DataTable");
        Directory.CreateDirectory(folder);

        File.Copy(tablePath, Path.Combine(folder, "DT_EnemyDropParameter.uasset"), overwrite: true);

        return Assert.Single(DropTables.Read(game, "enemy").Rows, item => item.Name == row).Fields[0].Value;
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
