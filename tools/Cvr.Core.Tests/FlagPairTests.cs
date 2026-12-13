using Cvr.Core.Flags;
using Xunit;

namespace Cvr.Core.Tests;

public class FlagPairTests
{
    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    [Fact]
    public void The_save_holds_its_three_event_flags()
    {
        FlagReport report = FlagPairs.Read(Game);

        Assert.Equal(3, report.SaveFlags);
        Assert.Equal(101292, report.SaveBytes);
        Assert.Contains("STR_000_Intro", report.Pairs.Where(pair => pair.InSave).Select(pair => pair.Name));
        Assert.Contains("FIRST_GAME_START", report.Pairs.Where(pair => pair.InSave).Select(pair => pair.Name));
        Assert.Contains("END_000_Item_2", report.Pairs.Where(pair => pair.InSave).Select(pair => pair.Name));
    }

    [Fact]
    public void A_flag_the_save_holds_pairs_with_the_asset_that_names_it()
    {
        FlagReport report = FlagPairs.Read(Game);
        FlagPair pair = Assert.Single(report.Pairs, item => item.Name == "STR_000_Intro");

        Assert.True(pair.InSave);
        Assert.Contains("BP_STR_000_Intro", pair.Assets);
        Assert.Contains("GM_Main", pair.Assets);
    }

    [Fact]
    public void A_flag_the_save_holds_and_no_asset_names_is_shown_as_such()
    {
        FlagReport report = FlagPairs.Read(Game);
        FlagPair pair = Assert.Single(report.Pairs, item => item.Name == "FIRST_GAME_START");

        Assert.True(pair.InSave);
        Assert.Empty(pair.Assets);
        Assert.Contains("no event asset or game mode names it", pair.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_flag_the_save_never_set_is_shown_as_such()
    {
        FlagReport report = FlagPairs.Read(Game);
        FlagPair pair = Assert.Single(report.Pairs, item => item.Name == "END_002_Dracula");

        Assert.False(pair.InSave);
        Assert.Contains("BP_END_002_Dracula", pair.Assets);
        Assert.Contains("the save does not hold it", pair.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_inside_a_longer_name_is_not_a_pair()
    {
        FlagReport report = FlagPairs.Read(Game);
        FlagPair stone = Assert.Single(report.Pairs, item => item.Name == "DraculaStone");

        Assert.Equal(new[] { "BP_DraculaStone" }, stone.Assets.ToArray());
    }

    [Fact]
    public void The_logic_table_names_no_flag_and_the_row_says_how_many_rows_it_checked()
    {
        FlagReport report = FlagPairs.Read(Game);

        Assert.Equal(229, report.LogicRows);
        Assert.Equal(0, report.LogicFlagFields);
        Assert.Contains("The save holds 3 flag(s)", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_save_is_refused_with_a_sentence()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-flags-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            FlagException error = Assert.Throws<FlagException>(() => FlagPairs.Read(folder));

            Assert.Contains("there is no save at", error.Message, StringComparison.Ordinal);
            Assert.Contains("Data0.sav", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
