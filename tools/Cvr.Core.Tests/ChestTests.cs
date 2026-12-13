using Cvr.Core.Chests;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 41: the chests of one room package. A real chest is read, one of its
/// writable values is set in a copy and read back, a value this build does not
/// write is refused, and the gate catches a chest with no flag.
/// </summary>
public class ChestTests
{
    [Fact]
    public void The_real_chest_in_DAC_000_holds_its_flag()
    {
        string? game = Game();

        if (game is null) return;

        ChestReport report = ChestSheet.Read(game, "DAC_000");
        ChestRow chest = Assert.Single(report.Chests);

        Assert.Equal("BP_ItemChest_C_1", chest.Actor);
        Assert.Equal("DAC_000_Item_0", chest.EventFlag);
        Assert.Equal("Sprite", chest.Sprite);
        Assert.False(chest.MimicReadable);
        Assert.True(report.Bytes > 0);
    }

    [Fact]
    public void A_flag_set_on_a_copy_is_read_back_and_the_room_is_unchanged()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        ChestWriteResult result = ChestSheet.Set(game, "DAC_000", "BP_ItemChest_C_1", "EventFlag", "DAC_000_Item_9", output);

        Assert.True(result.Proved, result.Summary);
        Assert.True(File.Exists(output));
        Assert.Contains("set to DAC_000_Item_9", result.Summary, StringComparison.Ordinal);
        Assert.Equal("DAC_000_Item_0", ChestSheet.Read(game, "DAC_000", "BP_ItemChest_C_1").EventFlag);
        Assert.Equal("DAC_000_Item_9", Cvr.Core.Rooms.ActorProperties.Read("DAC_000", output, "BP_ItemChest_C_1").Rows
            .Single(row => row.Name == "EventFlag").Value);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        ChestWriteResult result = ChestSheet.Set(game, "DAC_000", "BP_ItemChest_C_1", "EventFlag", "DAC_000_Item_9", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(result.Proved);
        Assert.False(File.Exists(output));
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mimic_chance_is_refused_with_its_name()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();

        ChestException error = Assert.Throws<ChestException>(() =>
            ChestSheet.Set(game, "DAC_000", "BP_ItemChest_C_1", "MimicChance", "0.5", Path.Combine(folder.Path, "DAC_000.umap")));

        Assert.Contains("MimicChance", error.Message, StringComparison.Ordinal);
        Assert.Contains("not a value this build writes", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(folder.Path, "DAC_000.umap")));
    }

    [Fact]
    public void A_chest_with_no_flag_is_an_error_and_no_chest_read_is_unproven()
    {
        var rooms = new[] { new RoomSize("DAC_000", 2, 2) };
        var empty = new GameFacts(
            "fixture",
            new[] { new GameRow("DT_RoomParameter", "DAC_000", new Dictionary<string, string> { ["RoomWidth"] = "2", ["RoomHeight"] = "2", ["MusicId"] = "BGM_Test" }) },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<DropReference>(),
            Array.Empty<SaveItemReference>(),
            Array.Empty<ChestFlagReference>(),
            Array.Empty<TextureFact>(),
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            rooms,
            Array.Empty<AssetReference>(),
            Array.Empty<ChestFact>());

        Finding unproven = ValidationReportOf(empty, FindingCodes.ChestFlagEmpty);

        Assert.True(unproven.IsUnproven);
        Assert.Contains("no room package of the layout was read", unproven.Message, StringComparison.Ordinal);

        var withChest = new GameFacts(
            "fixture",
            new[] { new GameRow("DT_RoomParameter", "DAC_000", new Dictionary<string, string> { ["RoomWidth"] = "2", ["RoomHeight"] = "2", ["MusicId"] = "BGM_Test" }) },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<DropReference>(),
            Array.Empty<SaveItemReference>(),
            Array.Empty<ChestFlagReference>(),
            Array.Empty<TextureFact>(),
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            rooms,
            Array.Empty<AssetReference>(),
            new[] { new ChestFact("DAC_000", "BP_ItemChest_C_1", string.Empty) })
        {
            ChestPackagesRead = 1,
        };

        Finding error = ValidationReportOf(withChest, FindingCodes.ChestFlagEmpty);

        Assert.True(error.IsError);
        Assert.Equal("DAC_000.umap", error.File);
        Assert.Equal("BP_ItemChest_C_1", error.Row);
        Assert.Contains("no EventFlag", error.Message, StringComparison.Ordinal);
    }

    private static Finding ValidationReportOf(GameFacts facts, string code) =>
        GameValidator.Validate(facts).Findings.First(finding => finding.Code == code);

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "Level", "DAC", "DAC_000.umap"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-chests-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
