using Cvr.Core.Content;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// One test per phase 63 rule. Each test builds a small set of facts where that
/// rule must fail, so a rule that silently passes is caught here and not by a run.
/// The last test runs every rule on the machine's own game folder.
/// </summary>
public class GameValidationTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    [Fact]
    public void A_clean_set_of_facts_reports_nothing()
    {
        ValidationReport report = GameValidator.Validate(Clean().Build());

        Assert.True(report.IsClean, string.Join("; ", report.Findings.Select(finding => $"{finding.Code} {finding.Message}")));
        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(0, report.UnprovenCount);
    }

    [Fact]
    public void A_music_id_with_no_music_row_names_the_file_the_row_and_the_field()
    {
        Facts facts = Clean();
        facts.Rows.RemoveAll(row => row.Table == "DT_RoomParameter");
        facts.Rows.Add(Row("DT_RoomParameter", "DAC_000", ("MusicId", "BGM_NoSuchTrack"), ("RoomWidth", "2"), ("RoomHeight", "2")));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.MusicMissing));

        Assert.True(finding.IsError);
        Assert.Equal("DT_RoomParameter.uasset", finding.File);
        Assert.Equal("DAC_000", finding.Row);
        Assert.Equal("MusicId", finding.Field);
        Assert.Contains("BGM_NoSuchTrack", finding.Message, StringComparison.Ordinal);
        Assert.Contains("DT_MusicParameter.uasset", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_enemy_class_with_no_package_is_an_error()
    {
        Facts facts = Clean();
        facts.Assets.RemoveAll(asset => asset.Row == "Zombie");
        facts.Assets.Add(new AssetReference("DT_EnemyParameter", "Zombie", "SpawnClass", "/Game/Character/Enemy/Zombie/BP_NoSuchEnemy.BP_NoSuchEnemy_C"));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.EnemyClassUnknown));

        Assert.True(finding.IsError);
        Assert.Equal("Zombie", finding.Row);
        Assert.Contains("BP_NoSuchEnemy", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_enemy_class_the_loader_did_not_read_is_unproven_not_clean()
    {
        Facts facts = Clean();
        facts.Assets.Clear();

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.EnemyClassUnknown));

        Assert.True(finding.IsUnproven);
        Assert.False(finding.IsError);
    }

    [Fact]
    public void A_drop_item_with_no_item_row_is_an_error()
    {
        Facts facts = Clean();
        facts.Drops.Add(new DropReference("enemy", "NoSuchItem", "NoSuchItem"));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.ItemRowMissing));

        Assert.True(finding.IsError);
        Assert.Equal("NoSuchItem", finding.Row);
        Assert.Contains("DT_ItemParameter.uasset", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_item_with_no_item_row_is_an_error()
    {
        Facts facts = Clean();
        facts.SaveItems.Add(new SaveItemReference("Data0.sav", "ConsumableList", "NoSuchPotion"));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.ItemRowMissing));

        Assert.True(finding.IsError);
        Assert.Equal("Data0.sav", finding.File);
        Assert.Equal("ConsumableList", finding.Row);
        Assert.Contains("NoSuchPotion", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chest_flag_with_no_logic_row_is_unproven_not_clean()
    {
        Facts facts = Clean();
        facts.ChestFlags.Add(new ChestFlagReference("Data0.sav", "DAC_900_Item_0"));
        facts.Rows.Add(Row("DT_LogicParameter", "DAC_900_0_0_Left", ("Target", "map")));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.ChestFlagNoLogic));

        Assert.True(finding.IsUnproven);
        Assert.Contains("cannot tell", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_size_that_differs_from_the_sheet_is_an_error()
    {
        Facts facts = Clean();
        facts.Rooms.Add(new RoomSize("DAC_000", 3, 3));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.RoomSizeMismatch));

        Assert.True(finding.IsError);
        Assert.Equal("DAC_000", finding.Row);
        Assert.Contains("2x2", finding.Message, StringComparison.Ordinal);
        Assert.Contains("3x3", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_the_sheet_leaves_at_the_default_size_matches()
    {
        Facts facts = Clean();
        facts.Rows.RemoveAll(row => row.Table == "DT_RoomParameter");
        facts.Rows.Add(Row("DT_RoomParameter", "DAC_000", ("MusicId", "BGM_Test")));
        facts.Rooms.Clear();
        facts.Rooms.Add(new RoomSize("DAC_000", 1, 1));

        Assert.Empty(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.RoomSizeMismatch));
    }

    [Fact]
    public void A_requirement_that_is_not_a_row_is_an_error()
    {
        Facts facts = Clean();
        facts.Requirements.Add(new RequirementReference("DT_RoomParameter.uasset", "DAC_000", "Requirement", "NoSuchAbility"));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.RequirementDangling));

        Assert.True(finding.IsError);
        Assert.Contains("NoSuchAbility", finding.Message, StringComparison.Ordinal);
        Assert.Contains("DT_RequirementParameter.uasset", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_reader_for_requirements_the_rule_says_it_cannot_tell()
    {
        Facts facts = Clean();
        facts.Requirements.Clear();

        ValidationReport report = GameValidator.Validate(facts.Build());

        Finding finding = Assert.Single(report.WithCode(FindingCodes.RequirementDangling));

        Assert.True(finding.IsUnproven);
    }

    [Fact]
    public void A_string_key_that_is_not_in_the_table_is_an_error()
    {
        Facts facts = Clean();
        facts.StringKeys.Add(new StringKeyReference("ST_GameText", "NO_SUCH_KEY"));
        facts.KnownStringKeys.Add("DAC_000_NAME");

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.StringKeyMissing));

        Assert.True(finding.IsError);
        Assert.Contains("NO_SUCH_KEY", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_texture_that_is_not_a_power_of_two_is_an_error()
    {
        Facts facts = Clean();
        facts.Textures.Add(new TextureFact("C:/mods/art.png", 100, 128));

        Finding finding = Assert.Single(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.TextureNotPowerOfTwo));

        Assert.True(finding.IsError);
        Assert.Contains("100x128", finding.Message, StringComparison.Ordinal);
        Assert.Contains("128x256", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_power_of_two_texture_passes()
    {
        Facts facts = Clean();
        facts.Textures.Add(new TextureFact("C:/mods/art.png", 128, 64));

        Assert.Empty(GameValidator.Validate(facts.Build()).WithCode(FindingCodes.TextureNotPowerOfTwo));
    }

    [Fact]
    public void The_untouched_install_has_no_errors_and_lists_what_it_could_not_read()
    {
        string? game = Game();

        if (game is null) return;

        IReadOnlyList<RoomSize> rooms = Array.Empty<RoomSize>();
        string layout = Path.Combine(game, "Maps", "MAP_000.cvr");
        AreaRegistry registry = TestData.Areas();
        RoomPool pool = TestData.Pool(registry);

        if (File.Exists(layout))
        {
            rooms = ProjectConverter.FromLayout(CvrLayoutReader.Read(layout), registry, pool).Project.Rooms
                .Select(room => new RoomSize(room.Name.Text, room.Details?.Width ?? 1, room.Details?.Height ?? 1))
                .ToArray();
        }

        string save = Path.Combine(game, "Saved", "SaveGames", "Data0.sav");
        GameFacts facts = GameFactsLoader.Load(game, rooms, File.Exists(save) ? save : null);
        ValidationReport report = GameValidator.Validate(facts);

        Assert.Equal(0, report.ErrorCount);
        Assert.True(report.UnprovenCount > 0, "the rules that cannot tell must list themselves, not pass");
        Assert.Contains(report.Findings, finding => finding.Code == FindingCodes.StringKeyMissing && finding.IsUnproven);
    }

    /// <summary>A small set of facts where every rule passes.</summary>
    private static Facts Clean()
    {
        var facts = new Facts();

        facts.Rows.Add(Row("DT_RoomParameter", "DAC_000", ("MusicId", "BGM_Test"), ("RoomWidth", "2"), ("RoomHeight", "2")));
        facts.Rows.Add(Row("DT_MusicParameter", "BGM_Test", ("WaveAsset", "asset")));
        facts.Rows.Add(Row("DT_EnemyParameter", "Zombie", ("MaxHealth", "120"), ("SpawnClass", "asset")));
        facts.Rows.Add(Row("DT_ItemParameter", "Potion", ("IconIndex", "178")));

        foreach (string kind in new[]
                 {
                     "Item/DT_AccessoryParameter", "Item/DT_ArmorParameter", "Item/DT_ConsumableParameter",
                     "Item/DT_FoodParameter", "Item/DT_ProgressionParameter", "Item/DT_SpecialParameter",
                     "Item/DT_UpgradeParameter", "Item/DT_WeaponParameter",
                 })
        {
            facts.Rows.Add(Row(kind, "Potion", ("EffectValue", "0.1")));
        }
        facts.Rows.Add(Row("DT_LogicParameter", "DAC_000_0_0_Left", ("Target", "map")));
        facts.Rows.Add(Row("DT_RequirementParameter", "Height", ("Requirement", "array")));
        facts.Rows.Add(Row("DT_CandleDropParameter", "HeartSmall", ("EffectValue", "0.05")));
        facts.Rows.Add(Row("DT_CandleDropGroupParameter", "Heart", ("CommonDrop", "HeartSmall"), ("RareDrop", "HeartSmall"), ("DropRatio", "200")));

        facts.Packages.Add("BP_Zombie");
        facts.Assets.Add(new AssetReference("DT_EnemyParameter", "Zombie", "SpawnClass", "/Game/Character/Enemy/Zombie/BP_Zombie.BP_Zombie_C"));
        facts.Drops.Add(new DropReference("enemy", "Potion", "Potion"));
        facts.SaveItems.Add(new SaveItemReference("Data0.sav", "ConsumableList", "Potion"));
        facts.Rooms.Add(new RoomSize("DAC_000", 2, 2));
        facts.Requirements.Add(new RequirementReference("DT_RoomParameter.uasset", "DAC_000", "Requirement", "Height"));
        facts.StringKeys.Add(new StringKeyReference("ST_GameText", "DAC_000_NAME"));
        facts.KnownStringKeys.Add("DAC_000_NAME");

        return facts;
    }

    private static GameRow Row(string table, string name, params (string Field, string Value)[] fields) =>
        new(table, name, fields.ToDictionary(field => field.Field, field => field.Value, StringComparer.OrdinalIgnoreCase));

    /// <summary>A facts set a test can change before it is built.</summary>
    private sealed class Facts
    {
        public List<GameRow> Rows { get; } = new();

        public HashSet<string> Packages { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<AssetReference> Assets { get; } = new();

        public List<DropReference> Drops { get; } = new();

        public List<SaveItemReference> SaveItems { get; } = new();

        public List<ChestFlagReference> ChestFlags { get; } = new();

        public List<TextureFact> Textures { get; } = new();

        public List<RequirementReference> Requirements { get; } = new();

        public List<StringKeyReference> StringKeys { get; } = new();

        public HashSet<string> KnownStringKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<RoomSize> Rooms { get; } = new();

        public GameFacts Build() => new(
            "fixture",
            Rows,
            Packages,
            Drops,
            SaveItems,
            ChestFlags,
            Textures,
            Requirements,
            StringKeys,
            KnownStringKeys,
            Rooms,
            Assets,
            new[] { new ChestFact("DAC_000", "BP_ItemChest_C_1", "DAC_000_Item_0") })
        {
            ChestPackagesRead = 1,
        };
    }

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(Path.Combine(folder, "Content", "DataTable"))) return folder;
        }

        return null;
    }
}
