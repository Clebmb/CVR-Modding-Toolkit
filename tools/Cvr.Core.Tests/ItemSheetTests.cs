using Cvr.Core.Tables;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 38: the nine item tables, read through the table engine. A real weapon
/// row is edited and read back, a bad value is refused, and every item kind row
/// must have a catalogue row, which the gate checks.
/// </summary>
public class ItemSheetTests
{
    private static readonly string[] KindTables =
    {
        "Item/DT_AccessoryParameter",
        "Item/DT_ArmorParameter",
        "Item/DT_ConsumableParameter",
        "Item/DT_FoodParameter",
        "Item/DT_ProgressionParameter",
        "Item/DT_SpecialParameter",
        "Item/DT_UpgradeParameter",
        "Item/DT_WeaponParameter",
    };

    [Fact]
    public void Every_item_table_has_a_sheet()
    {
        Assert.NotNull(Sheets.Find("DT_ItemParameter"));

        foreach (string key in KindTables) Assert.NotNull(Sheets.Find(key));
    }

    [Fact]
    public void A_real_weapon_row_is_edited_and_reads_back()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport before = GameTables.Read(game, "Item/DT_WeaponParameter");
        GameTableRow row = before.Rows.Single(item => item.Name == "LeatherWhip");
        string attack = row.Fields.Single(field => field.Name == "AttackValue").Value;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "weapons.uasset");
        TableWriteResult result = GameTables.Set(game, "Item/DT_WeaponParameter", "LeatherWhip", "AttackValue", "30", output);

        Assert.True(result.OtherValuesUnchanged, result.Summary);
        Assert.Equal(before.Rows.Count, result.RowsAfter);
        Assert.Equal("30", result.Value);

        // Read the copy back through a game folder of its own: the same read the
        // gate uses. The weapon keeps its 153 rows and every other value.
        string copyGame = Path.Combine(folder.Path, "game", "Content", "DataTable", "Item");
        Directory.CreateDirectory(copyGame);
        File.Copy(output, Path.Combine(copyGame, "DT_WeaponParameter.uasset"));

        GameTableReport after = GameTables.Read(Path.Combine(folder.Path, "game"), "Item/DT_WeaponParameter");
        Assert.Equal("30", after.Rows.Single(item => item.Name == "LeatherWhip").Fields.Single(field => field.Name == "AttackValue").Value);
        Assert.Equal(before.Rows.Count, after.Rows.Count);
        Assert.Equal(OtherValues(before, "LeatherWhip", "AttackValue"), OtherValues(after, "LeatherWhip", "AttackValue"));

        // The game's own table still reads what it read before.
        Assert.Equal(attack, GameTables.Read(game, "Item/DT_WeaponParameter").Rows
            .Single(item => item.Name == "LeatherWhip").Fields.Single(field => field.Name == "AttackValue").Value);
    }

    [Fact]
    public void A_damage_value_that_is_not_a_number_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.Set(game, "Item/DT_WeaponParameter", "LeatherWhip", "AttackValue", "strong", Path.Combine(folder.Path, "weapons.uasset")));

        Assert.Contains("strong", error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(folder.Path, "weapons.uasset")));
    }

    [Fact]
    public void A_kind_row_the_catalogue_does_not_hold_is_an_error()
    {
        var rows = new List<GameRow> { Row("DT_ItemParameter", "Potion"), Row("Item/DT_WeaponParameter", "NoSuchSword") };

        foreach (string key in KindTables.Where(key => !key.Contains("Weapon", StringComparison.Ordinal)))
        {
            rows.Add(Row(key, "Potion"));
        }

        var facts = new GameFacts(
            "fixture",
            rows,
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

        Finding finding = Assert.Single(GameValidator.Validate(facts).WithCode(FindingCodes.ItemKindRowMissing));

        Assert.True(finding.IsError);
        Assert.Equal("DT_WeaponParameter.uasset", finding.File);
        Assert.Equal("NoSuchSword", finding.Row);
        Assert.Contains("DT_ItemParameter.uasset", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_real_item_tables_have_no_row_the_catalogue_lacks()
    {
        string? game = Game();

        if (game is null) return;

        ValidationReport report = GameValidator.Validate(GameFactsLoader.Load(game));

        Assert.DoesNotContain(report.Findings, finding => finding.Code == FindingCodes.ItemKindRowMissing);
    }

    private static string OtherValues(GameTableReport table, string row, string field) =>
        string.Join("\n", table.Rows
            .Where(item => item.Name != row)
            .SelectMany(item => item.Fields.Select(value => $"{item.Name}.{value.Name}={value.Value}"))
            .Concat(table.Rows.Where(item => item.Name == row).SelectMany(item => item.Fields
                .Where(value => value.Name != field)
                .Select(value => $"{item.Name}.{value.Name}={value.Value}"))));

    private static GameRow Row(string table, string name) =>
        new(table, name, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "Item", "DT_WeaponParameter.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-items-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
