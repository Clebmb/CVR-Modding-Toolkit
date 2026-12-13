using Cvr.Core.Progression;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The progression graph: the real tables of the game, and the sentences it gives
/// when a folder does not have what it needs.
/// </summary>
public sealed class ProgressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-progression-" + Guid.NewGuid().ToString("n"));

    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    private static bool HasData => Directory.Exists(Path.Combine(Game, "Content", "DataTable"));

    [Fact]
    public void The_save_holds_every_unlock_so_every_gate_is_open()
    {
        if (!HasData) return;

        ProgressionReport report = ProgressionGraph.Read(Game);

        Assert.Equal(10, report.Unlocks);
        Assert.Equal(23, report.Gates);
        Assert.Equal(10, report.InSave);
        Assert.Equal(23, report.Open);
        Assert.Equal(0, report.Closed);
        Assert.Equal(0, report.Unproven);
        Assert.Contains("holds 10 of 10 unlock(s)", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gate_needs_one_alternative_and_an_alternative_needs_all_of_its_names()
    {
        if (!HasData) return;

        ProgressionReport report = ProgressionGraph.Read(Game);
        ProgressionGate height = report.GateList.Single(gate => gate.Name == "Height");
        ProgressionGate heightPlusPlus = report.GateList.Single(gate => gate.Name == "Height++");
        ProgressionGate stones = report.GateList.Single(gate => gate.Name == "ThreeStones");

        // Height accepts DoubleJump or HighJump: two alternatives of one name each.
        Assert.Equal(2, height.Alternatives.Count);
        Assert.All(height.Alternatives, alternative => Assert.Single(alternative));

        // Height++ needs DoubleJump and HighJump together: one alternative of two names.
        Assert.Single(heightPlusPlus.Alternatives);
        Assert.Equal(new[] { "DoubleJump", "HighJump" }, heightPlusPlus.Alternatives[0].ToArray());

        Assert.Single(stones.Alternatives);
        Assert.Equal(3, stones.Alternatives[0].Count);
    }

    [Fact]
    public void Every_name_a_gate_requires_has_a_row()
    {
        if (!HasData) return;

        ProgressionReport report = ProgressionGraph.Read(Game);

        Assert.All(report.GateList, gate => Assert.Empty(gate.Missing));
    }

    [Fact]
    public void The_cards_follow_the_saves_order_and_name_what_each_unlock_opens()
    {
        if (!HasData) return;

        ProgressionReport report = ProgressionGraph.Read(Game);
        ProgressionUnlock first = report.Order[0];
        ProgressionUnlock jump = report.Order.Single(unlock => unlock.Name == "DoubleJump");

        Assert.Equal("QuickSlide", first.Name);
        Assert.Equal(1, first.Place);
        Assert.True(first.InSave);

        UnlockGate divekick = jump.Opens.Single(gate => gate.Name == "Divekick");
        Assert.Equal("open", divekick.State);
        Assert.Equal("on its own", divekick.Note);

        UnlockGate heightPlusPlus = jump.Opens.Single(gate => gate.Name == "Height++");
        Assert.Equal("with HighJump", heightPlusPlus.Note);
    }

    [Fact]
    public void A_game_with_tables_but_no_save_leaves_every_gate_unproven()
    {
        if (!HasData) return;

        string game = Path.Combine(_root, "game");
        Copy(Path.Combine(Game, "Content", "DataTable", "DT_RequirementParameter.uasset"), Path.Combine(game, "Content", "DT_RequirementParameter.uasset"));
        Copy(Path.Combine(Game, "Content", "DataTable", "Item", "DT_ProgressionParameter.uasset"), Path.Combine(game, "Content", "Item", "DT_ProgressionParameter.uasset"));

        ProgressionReport report = ProgressionGraph.Read(game);

        Assert.Equal(0, report.InSave);
        Assert.Equal(0, report.Open);
        Assert.Equal(23, report.Unproven);
        Assert.Contains("every gate stays unproven", string.Join(" ", report.Notes), StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_tables_is_refused_with_a_sentence()
    {
        string game = Path.Combine(_root, "empty");
        Directory.CreateDirectory(Path.Combine(game, "Content"));

        ProgressionException error = Assert.Throws<ProgressionException>(() => ProgressionGraph.Read(game));

        Assert.Contains("the game holds no DT_ProgressionParameter.uasset", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_content_is_refused_with_a_sentence()
    {
        string game = Path.Combine(_root, "bare");
        Directory.CreateDirectory(game);

        ProgressionException error = Assert.Throws<ProgressionException>(() => ProgressionGraph.Read(game));

        Assert.Contains("no Content folder", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, true);
    }
}
