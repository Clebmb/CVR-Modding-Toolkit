using Cvr.Core.Tables;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 36: the spawner table. Nine rows, each an enemy the game also lists; a real
/// value is written to a copy and read back, and the gate refuses a row that names no
/// enemy.
/// </summary>
public class SpawnerTests
{
    [Fact]
    public void The_sheet_reads_the_real_zombie_and_medusa_head_rows()
    {
        string? game = Game();

        if (game is null) return;

        Assert.NotNull(Sheets.Find("DT_SpawnerParameter"));

        GameTableReport report = GameTables.Read(game, "DT_SpawnerParameter");

        Assert.Equal(9, report.Rows.Count);
        Assert.Contains("Zombie", report.Rows.Select(row => row.Name));
        Assert.Contains("MedusaHead", report.Rows.Select(row => row.Name));

        GameTableRow zombie = report.Rows.Single(row => row.Name == "Zombie");
        Assert.Equal("500", Field(zombie, "SpawnRadius"));
        Assert.Equal("5", Field(zombie, "MaxSpawnCount"));

        GameTableRow medusa = report.Rows.Single(row => row.Name == "MedusaHead");
        Assert.Equal("300", Field(medusa, "SpawnRadius"));
        Assert.Equal("400", Field(medusa, "SafeZoneRadius"));
        Assert.Equal("8", Field(medusa, "MaxSpawnCount"));
    }

    [Fact]
    public void A_real_spawner_value_is_written_to_a_copy_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string copyGame = Path.Combine(folder.Path, "game", "Content", "DataTable");
        Directory.CreateDirectory(copyGame);
        string output = Path.Combine(copyGame, "DT_SpawnerParameter.uasset");
        TableWriteResult result = GameTables.Set(game, "DT_SpawnerParameter", "Zombie", "SpawnRadius", "600", output, dryRun: false);

        Assert.True(result.OtherValuesUnchanged, result.Summary);
        Assert.Equal(9, result.RowsAfter);

        GameTableReport copy = GameTables.Read(Path.Combine(folder.Path, "game"), "DT_SpawnerParameter");
        Assert.Equal("600", Field(copy.Rows.Single(row => row.Name == "Zombie"), "SpawnRadius"));
        Assert.Equal("5", Field(copy.Rows.Single(row => row.Name == "Zombie"), "MaxSpawnCount"));
        Assert.Equal("300", Field(copy.Rows.Single(row => row.Name == "MedusaHead"), "SpawnRadius"));

        GameTableReport real = GameTables.Read(game, "DT_SpawnerParameter");
        Assert.Equal("500", Field(real.Rows.Single(row => row.Name == "Zombie"), "SpawnRadius"));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DT_SpawnerParameter.uasset");

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "DT_SpawnerParameter", "Zombie", "SpawnRadius", "wide", output, dryRun: false));

        Assert.Contains("wide", error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_spawner_row_that_names_no_enemy_fails_the_gate()
    {
        string? game = Game();

        if (game is null) return;

        ValidationReport real = GameValidator.Validate(GameFactsLoader.Load(game));

        Assert.DoesNotContain(real.Findings, finding => finding.Code == FindingCodes.SpawnerEnemyUnknown);

        GameFacts fixture = WithSpawner("NoSuchEnemy");
        Finding error = GameValidator.Validate(fixture).Findings.Single(finding => finding.Code == FindingCodes.SpawnerEnemyUnknown);

        Assert.True(error.IsError);
        Assert.Equal("DT_SpawnerParameter.uasset", error.File);
        Assert.Equal("NoSuchEnemy", error.Row);
        Assert.Contains("has no row named NoSuchEnemy", error.Message, StringComparison.Ordinal);

        Assert.DoesNotContain(
            GameValidator.Validate(WithSpawner("Zombie")).Findings,
            finding => finding.Code == FindingCodes.SpawnerEnemyUnknown);
    }

    private static GameFacts WithSpawner(string name) => new(
        "fixture",
        new[]
        {
            new GameRow("DT_EnemyParameter", "Zombie", new Dictionary<string, string> { ["MaxHealth"] = "100" }),
            new GameRow("DT_SpawnerParameter", name, new Dictionary<string, string> { ["SpawnRadius"] = "500", ["MaxSpawnCount"] = "5" }),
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

    private static string Field(GameTableRow row, string name) =>
        row.Fields.FirstOrDefault(field => field.Name == name)?.Value ?? string.Empty;

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_SpawnerParameter.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-spawner-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
