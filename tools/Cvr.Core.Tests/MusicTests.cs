using Cvr.Core.Tables;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 46: the music table. The sheet reads every track, a real loop point is
/// written to a copy and read back, and the gate refuses a loop that ends before it
/// starts.
/// </summary>
public class MusicTests
{
    [Fact]
    public void The_sheet_reads_the_real_dark_chapel_track()
    {
        string? game = Game();

        if (game is null) return;

        Assert.NotNull(Sheets.Find("DT_MusicParameter"));

        GameTableReport report = GameTables.Read(game, "DT_MusicParameter");

        Assert.Equal(69, report.Rows.Count);
        Assert.Contains("BGM_DarkChapel", report.Rows.Select(row => row.Name));

        GameTableRow track = report.Rows.Single(row => row.Name == "BGM_DarkChapel");
        long start = long.Parse(Field(track, "LoopStart"));
        long end = long.Parse(Field(track, "LoopEnd"));

        Assert.True(end > start, $"{start} to {end}");
        Assert.False(string.IsNullOrWhiteSpace(Field(track, "RandomGroupId")));
    }

    [Fact]
    public void A_real_loop_point_is_written_to_a_copy_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport before = GameTables.Read(game, "DT_MusicParameter");
        GameTableRow track = before.Rows.Single(row => row.Name == "BGM_DarkChapel");
        string start = Field(track, "LoopStart");
        long newStart = long.Parse(start) + 1024;

        using var folder = new TempFolder();
        string copyGame = Path.Combine(folder.Path, "game");
        Directory.CreateDirectory(Path.Combine(copyGame, "Content", "DataTable"));
        string output = Path.Combine(copyGame, "Content", "DataTable", "DT_MusicParameter.uasset");
        TableWriteResult result = GameTables.Set(game, "DT_MusicParameter", "BGM_DarkChapel", "LoopStart", newStart.ToString(), output, dryRun: false);

        Assert.True(result.OtherValuesUnchanged, result.Summary);
        Assert.Equal(69, result.RowsAfter);

        GameTableReport copy = GameTables.Read(copyGame, "DT_MusicParameter");
        Assert.Equal(newStart.ToString(), Field(copy.Rows.Single(row => row.Name == "BGM_DarkChapel"), "LoopStart"));
        Assert.Equal(Field(track, "LoopEnd"), Field(copy.Rows.Single(row => row.Name == "BGM_DarkChapel"), "LoopEnd"));
        Assert.Equal(Field(track, "LoopStart"), Field(GameTables.Read(game, "DT_MusicParameter").Rows.Single(row => row.Name == "BGM_DarkChapel"), "LoopStart"));
    }

    [Fact]
    public void A_loop_point_that_is_not_a_number_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DT_MusicParameter.uasset");

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_MusicParameter", "BGM_DarkChapel", "LoopStart", "soon", output, dryRun: false));

        Assert.Contains("soon", error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_loop_that_ends_before_it_starts_fails_the_gate()
    {
        string? game = Game();

        if (game is null) return;

        Assert.DoesNotContain(GameValidator.Validate(GameFactsLoader.Load(game)).Findings, finding => finding.Code == FindingCodes.MusicLoopInvalid);

        GameFacts fixture = With("backwards", new Dictionary<string, string> { ["LoopStart"] = "1000", ["LoopEnd"] = "500" });
        Finding error = GameValidator.Validate(fixture).Findings.Single(finding => finding.Code == FindingCodes.MusicLoopInvalid);

        Assert.True(error.IsError);
        Assert.Equal("DT_MusicParameter.uasset", error.File);
        Assert.Equal("backwards", error.Row);
        Assert.Equal("LoopEnd", error.Field);
        Assert.Contains("loops from 1000 to 500", error.Message, StringComparison.Ordinal);

        GameFacts good = With("forwards", new Dictionary<string, string> { ["LoopStart"] = "500", ["LoopEnd"] = "1000" });
        Assert.DoesNotContain(GameValidator.Validate(good).Findings, finding => finding.Code == FindingCodes.MusicLoopInvalid);
    }

    private static GameFacts With(string name, Dictionary<string, string> fields) => new(
        "fixture",
        new[] { new GameRow("DT_MusicParameter", name, fields) },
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

    private static string Field(GameTableRow row, string name) =>
        row.Fields.FirstOrDefault(field => field.Name == name)?.Value ?? string.Empty;

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_MusicParameter.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-music-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
