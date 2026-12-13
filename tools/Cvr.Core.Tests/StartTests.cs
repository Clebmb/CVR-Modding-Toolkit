using Cvr.Core.Rooms;
using Cvr.Core.Starts;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 31: the player starts of a room and its door links. The real DAC_000 holds
/// one start and three door links; a second start is added to a copy and read back,
/// and the gate now refuses a room with no start.
/// </summary>
public class StartTests
{
    [Fact]
    public void The_real_room_holds_one_start_and_three_door_links()
    {
        string? game = Game();

        if (game is null) return;

        RoomStartsReport report = RoomStarts.Read(game, "DAC_000");

        StartPlace start = Assert.Single(report.Starts);
        Assert.Equal("PlayerStart_3", start.Actor);
        Assert.Equal(new[] { "DAC_000_0_0_Left", "DAC_000_1_0_Right", "DAC_000_1_1_Right" },
            report.Doors.Select(door => door.Row).ToArray());
        Assert.All(report.Doors, door => Assert.Equal("map", door.Target));
        Assert.Empty(report.Note);
    }

    [Fact]
    public void A_start_is_added_to_a_copy_and_the_room_still_has_one()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        StartAddResult result = RoomStarts.Add(game, "DAC_000", "PlayerStart_3", 100, 0, 200, output);

        Assert.True(result.Proved, result.Summary);
        Assert.Equal(2, result.Starts);
        Assert.StartsWith("PlayerStart_3_copy", result.Placed, StringComparison.Ordinal);
        Assert.True(File.Exists(output));

        RoomActorReport copy = RoomPackage.Read("DAC_000", output);
        RoomActor placed = copy.Actors.Single(actor => actor.Name == result.Placed);
        Assert.Equal(100, placed.X, 3);
        Assert.Equal(200, placed.Z, 3);

        RoomActor first = copy.Actors.Single(actor => actor.Name == "PlayerStart_3");
        RoomActor was = RoomPackage.Read("DAC_000", RoomStarts.Read(game, "DAC_000").Path).Actors.Single(actor => actor.Name == "PlayerStart_3");
        Assert.Equal(was.X, first.X, 3);
        Assert.Equal(was.Z, first.Z, 3);

        Assert.Single(RoomStarts.Read(game, "DAC_000").Starts);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        StartAddResult result = RoomStarts.Add(game, "DAC_000", "PlayerStart_3", 10, 0, 20, output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(result.Proved);
        Assert.False(File.Exists(output));
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void An_actor_that_is_not_a_start_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");

        StartException error = Assert.Throws<StartException>(() => RoomStarts.Add(game, "DAC_000", "BP_ItemChest_C_1", 0, 0, 0, output));

        Assert.Contains("BP_ItemChest_C_1", error.Message, StringComparison.Ordinal);
        Assert.Contains("not a player start", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));

        StartException missing = Assert.Throws<StartException>(() => RoomStarts.Add(game, "DAC_000", "NoSuchStart", 0, 0, 0, output));
        Assert.Contains("NoSuchStart", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_with_no_start_fails_the_gate_and_a_fixture_proves_the_rule()
    {
        string? game = Game();

        if (game is not null)
        {
            // Every room of his layout that the gate reads holds a start: STR_000 and
            // END_000 are checked here, and the gate run in the notes reads all 113.
            Assert.NotEmpty(RoomStarts.Read(game, "STR_000").Starts);
            Assert.NotEmpty(RoomStarts.Read(game, "END_000").Starts);
        }

        var fixture = new GameFacts(
            "fixture",
            Array.Empty<GameRow>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<DropReference>(),
            Array.Empty<SaveItemReference>(),
            Array.Empty<ChestFlagReference>(),
            Array.Empty<TextureFact>(),
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new[] { new RoomSize("DAC_000", 2, 2) },
            Array.Empty<AssetReference>(),
            Array.Empty<ChestFact>())
        {
            ChestPackagesRead = 1,
            RoomsWithoutStart = new[] { "DAC_000" },
        };

        Finding error = GameValidator.Validate(fixture).Findings.Single(finding => finding.Code == FindingCodes.RoomStartMissing);

        Assert.True(error.IsError);
        Assert.Equal("DAC_000.umap", error.File);
        Assert.Equal("DAC_000", error.Row);
        Assert.Contains("no BP_PlayerStart", error.Message, StringComparison.Ordinal);
    }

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
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-starts-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
