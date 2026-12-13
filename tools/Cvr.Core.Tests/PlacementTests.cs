using Cvr.Core.Placements;
using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 35: the enemy placeholders of a room. The real DAC_000 holds three, and one
/// more enemy is placed in a copy, told to spawn an enemy the game knows, and read
/// back with the other three placeholders unchanged.
/// </summary>
public class PlacementTests
{
    [Fact]
    public void The_real_room_holds_three_placeholders_and_the_palette_lists_the_enemies()
    {
        string? game = Game();

        if (game is null) return;

        RoomPlacementsReport report = EnemyPlacements.Read(game, "DAC_000");

        Assert.Equal(73, report.Enemies.Count);
        Assert.All(report.Placements, placement => Assert.False(string.IsNullOrWhiteSpace(placement.Spawn)));
        Assert.Contains(report.Enemies, name => name == "Skeleton");
        Assert.Contains(report.Enemies, name => name == "Ghoul");
        Assert.Empty(report.Note);
    }

    [Fact]
    public void An_enemy_is_placed_in_a_copy_and_the_others_stay_put()
    {
        string? game = Game();

        if (game is null) return;

        RoomPlacementsReport before = EnemyPlacements.Read(game, "DAC_000");
        Placement source = before.Placements[0];

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        PlacementResult result = EnemyPlacements.Add(game, "DAC_000", source.Actor, "Ghoul", 3, 100, 0, 200, output);

        Assert.True(result.Proved, result.Summary);
        Assert.Equal("Ghoul", result.Spawn);
        Assert.True(File.Exists(output));

        RoomPlacementsReport copy = Read(output);
        Assert.Equal(before.Placements.Count + 1, copy.Placements.Count);

        Placement placed = copy.Placements.Single(item => item.Actor == result.Placed);
        Assert.Equal("Ghoul", placed.Spawn);
        Assert.Equal(3, placed.Weight);
        Assert.Equal(100, placed.X, 3);
        Assert.Equal(200, placed.Z, 3);

        foreach (Placement other in before.Placements)
        {
            Placement same = copy.Placements.Single(item => item.Actor == other.Actor);
            Assert.Equal(other.Spawn, same.Spawn);
            Assert.Equal(other.Weight, same.Weight);
            Assert.Equal(other.X, same.X, 3);
        }

        Assert.Equal(3, EnemyPlacements.Read(game, "DAC_000").Placements.Count);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");
        PlacementResult result = EnemyPlacements.Add(game, "DAC_000", "BP_EnemyPlaceholder_C_6", "Skeleton", 2, 10, 0, 20, output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.True(result.Proved);
        Assert.False(File.Exists(output));
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void An_enemy_the_game_does_not_know_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "DAC_000.umap");

        PlacementException error = Assert.Throws<PlacementException>(() =>
            EnemyPlacements.Add(game, "DAC_000", "BP_EnemyPlaceholder_C_6", "NoSuchEnemy", 1, 0, 0, 0, output));

        Assert.Contains("NoSuchEnemy", error.Message, StringComparison.Ordinal);
        Assert.Contains("no row named", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));

        PlacementException notPlaceholder = Assert.Throws<PlacementException>(() =>
            EnemyPlacements.Add(game, "DAC_000", "BP_ItemChest_C_1", "Skeleton", 1, 0, 0, 0, output));

        Assert.Contains("not an enemy placeholder", notPlaceholder.Message, StringComparison.Ordinal);
    }

    private static RoomPlacementsReport Read(string path)
    {
        RoomActorReport actors = RoomPackage.Read("DAC_000", path);
        var placements = new List<Placement>();

        foreach (RoomActor actor in actors.Actors.Where(item => item.Kind.Contains(EnemyPlacements.ClassHint, StringComparison.OrdinalIgnoreCase)))
        {
            ActorPropertyReport report = ActorProperties.Read("DAC_000", path, actor.Name);
            string spawn = report.Rows.FirstOrDefault(row => row.Name == "DefaultSpawn")?.Value ?? string.Empty;
            string weight = report.Rows.FirstOrDefault(row => row.Name == "DefaultWeight")?.Value ?? string.Empty;

            placements.Add(new Placement(actor.Name, spawn, int.TryParse(weight, out int value) ? value : 0, actor.X, actor.Y, actor.Z, 0));
        }

        return new RoomPlacementsReport("DAC_000", path, actors.Bytes, placements, Array.Empty<string>(), string.Empty, actors.Milliseconds);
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
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-place-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
