using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The install gate: a broken fixture must block, the untouched install must pass
/// with no error, and a pending layout write must be proved by a temporary copy and
/// a read-back. Nothing here writes in a game folder.
/// </summary>
public class GateTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();
    private static readonly RoomPool Pool = TestData.Pool(Registry);

    [Fact]
    public void A_broken_fixture_blocks_the_gate_with_the_file_the_row_and_the_field()
    {
        var facts = new GameFacts(
            "fixture",
            new[]
            {
                Row("DT_RoomParameter", "DAC_000", ("MusicId", "BGM_Missing"), ("RoomWidth", "2"), ("RoomHeight", "2")),
                Row("DT_MusicParameter", "BGM_Other", ("WaveAsset", "asset")),
                Row("DT_ItemParameter", "Potion", ("IconIndex", "178")),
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

        GateReport report = InstallGate.Check("fixture", null, null, facts, Registry, Pool);

        Assert.False(report.CanInstall);
        Assert.Equal(1, report.ErrorCount);
        Assert.Contains("nothing may install", report.Summary, StringComparison.Ordinal);

        Finding finding = Assert.Single(report.Findings, item => item.Code == FindingCodes.MusicMissing);
        Assert.Equal("DT_RoomParameter.uasset", finding.File);
        Assert.Equal("DAC_000", finding.Row);
        Assert.Equal("MusicId", finding.Field);
    }

    [Fact]
    public void The_untouched_install_passes_with_no_errors()
    {
        string? game = Game();

        if (game is null) return;

        Project project = ProjectFrom(Path.Combine(game, "Maps", "MAP_000.cvr"));
        GameFacts facts = Facts(game, project);
        GateReport report = InstallGate.Check(game, Path.Combine(game, "Maps", "MAP_000.cvr"), project, facts, Registry, Pool);

        Assert.Equal(0, report.ErrorCount);
        Assert.True(report.CanInstall, report.Summary);
        Assert.Empty(report.Writes);
        Assert.True(report.UnprovenCount > 0);
        Assert.Equal(report.UnprovenCount, report.Unproven.Count);
        Assert.DoesNotContain(report.Findings, finding => finding.IsError);
    }

    [Fact]
    public void A_pending_layout_write_is_proved_by_a_temporary_copy()
    {
        string? game = Game();

        if (game is null) return;

        string layout = Path.Combine(game, "Maps", "MAP_000.cvr");
        Project edited = LayoutEditor.SetSave(ProjectFrom(layout), "DAC_000", true);
        GateReport report = InstallGate.Check(game, layout, edited, Facts(game, edited), Registry, Pool);

        GateWrite write = Assert.Single(report.Writes);

        Assert.True(write.Proven, write.Note);
        Assert.Equal("layout", write.Kind);
        Assert.Contains("temporary file", write.Note, StringComparison.Ordinal);
        Assert.True(report.CanInstall, report.Summary);
        Assert.DoesNotContain(report.Unproven, sentence => sentence.Contains("dry run", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_layout_the_gate_cannot_read_leaves_the_write_unproven()
    {
        string? game = Game();

        if (game is null) return;

        Project edited = LayoutEditor.SetSave(ProjectFrom(Path.Combine(game, "Maps", "MAP_000.cvr")), "DAC_000", true);
        string missing = Path.Combine(Path.GetTempPath(), "no-such-layout-" + Guid.NewGuid().ToString("n")[..6] + ".cvr");
        GateReport report = InstallGate.Check(game, missing, edited, Facts(game, edited), Registry, Pool);

        GateWrite write = Assert.Single(report.Writes);

        Assert.False(write.Proven);
        Assert.False(report.CanInstall);
        Assert.Contains("could not be read", write.Note, StringComparison.Ordinal);
    }

    private static GameFacts Facts(string game, Project project)
    {
        string save = Path.Combine(game, "Saved", "SaveGames", "Data0.sav");
        IReadOnlyList<RoomSize> rooms = project.Rooms
            .Select(room => new RoomSize(room.Name.Text, room.Details?.Width ?? 1, room.Details?.Height ?? 1))
            .ToArray();

        return GameFactsLoader.Load(game, rooms, File.Exists(save) ? save : null);
    }

    private static Project ProjectFrom(string layout) =>
        ProjectConverter.FromLayout(CvrLayoutReader.Read(layout), Registry, Pool).Project;

    private static GameRow Row(string table, string name, params (string Field, string Value)[] fields) =>
        new(table, name, fields.ToDictionary(field => field.Field, field => field.Value, StringComparer.OrdinalIgnoreCase));

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Maps", "MAP_000.cvr"))) return folder;
        }

        return null;
    }
}
