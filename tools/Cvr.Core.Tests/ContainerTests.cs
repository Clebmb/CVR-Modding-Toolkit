using Cvr.Core.Drops;
using Cvr.Core.Tables;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 42: the container groups. A group names a common drop and a rare drop, and
/// both are rows of the candle table. The group sheet reads and writes through the
/// table engine; the gate holds the names together.
/// </summary>
public class ContainerTests
{
    [Fact]
    public void The_containers_sheet_lists_the_drop_fields()
    {
        TableSheet sheet = Assert.IsType<TableSheet>(Sheets.Find("DT_CandleDropGroupParameter"));

        Assert.Equal("Containers", sheet.Title);
        Assert.Contains(sheet.Groups, group => group.Fields.Contains("CommonDrop") && group.Fields.Contains("RareDrop"));
    }

    [Fact]
    public void A_real_group_is_edited_and_reads_back()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport before = GameTables.Read(game, "DT_CandleDropGroupParameter");
        GameTableRow strUp = before.Rows.Single(row => row.Name == "StrUp");
        string ratio = strUp.Fields.Single(field => field.Name == "DropRatio").Value;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "groups.uasset");
        TableWriteResult result = GameTables.Set(game, "DT_CandleDropGroupParameter", "StrUp", "DropRatio", "16", output);

        Assert.True(result.OtherValuesUnchanged, result.Summary);
        Assert.Equal("16", result.Value);
        Assert.Equal(before.Rows.Count, result.RowsAfter);

        string copyGame = Path.Combine(folder.Path, "game", "Content", "DataTable");
        Directory.CreateDirectory(copyGame);
        File.Copy(output, Path.Combine(copyGame, "DT_CandleDropGroupParameter.uasset"));

        GameTableReport after = GameTables.Read(Path.Combine(folder.Path, "game"), "DT_CandleDropGroupParameter");
        Assert.Equal("16", after.Rows.Single(row => row.Name == "StrUp").Fields.Single(field => field.Name == "DropRatio").Value);
        Assert.Equal(before.Rows.Count, after.Rows.Count);

        // The game's own table still reads the old weight.
        Assert.Equal(ratio, GameTables.Read(game, "DT_CandleDropGroupParameter").Rows.Single(row => row.Name == "StrUp").Fields.Single(field => field.Name == "DropRatio").Value);
    }

    [Fact]
    public void A_weight_that_is_not_a_number_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_CandleDropGroupParameter", "StrUp", "DropRatio", "often", Path.Combine(folder.Path, "groups.uasset")));

        Assert.Contains("often", error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_real_groups_name_drops_the_candle_table_holds()
    {
        string? game = Game();

        if (game is null) return;

        ValidationReport report = GameValidator.Validate(GameFactsLoader.Load(game));

        Assert.DoesNotContain(report.Findings, finding => finding.Code == FindingCodes.ContainerDropMissing);
    }

    [Fact]
    public void A_group_that_names_no_drop_row_fails_the_rule()
    {
        var facts = new GameFacts(
            "fixture",
            new[]
            {
                Row("DT_CandleDropParameter", "HeartSmall"),
                Row("DT_CandleDropGroupParameter", "Heart", ("CommonDrop", "HeartSmall"), ("RareDrop", "NoSuchHeart"), ("DropRatio", "200")),
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<DropReference>(),
            Array.Empty<SaveItemReference>(),
            Array.Empty<ChestFlagReference>(),
            Array.Empty<TextureFact>(),
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<RoomSize>(),
            Array.Empty<AssetReference>());

        Finding finding = Assert.Single(GameValidator.Validate(facts).Findings, item => item.Code == FindingCodes.ContainerDropMissing);

        Assert.True(finding.IsError);
        Assert.Equal("DT_CandleDropGroupParameter.uasset", finding.File);
        Assert.Equal("Heart", finding.Row);
        Assert.Equal("RareDrop", finding.Field);
        Assert.Contains("NoSuchHeart", finding.Message, StringComparison.Ordinal);
    }

    private static GameRow Row(string table, string name, params (string Field, string Value)[] fields) =>
        new(table, name, fields.ToDictionary(field => field.Field, field => field.Value, StringComparer.OrdinalIgnoreCase));

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_CandleDropGroupParameter.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-groups-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
