using Cvr.Core.Text;
using Xunit;

namespace Cvr.Core.Tests;

public class TextShowsTests
{
    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    [Fact]
    public void A_key_that_the_widgets_name_shows_where_it_shows()
    {
        TextShowsReport report = TextShows.Look(Game, "MenuText_Save");

        Assert.Equal("ST_SystemText", report.Table);
        Assert.Equal(new[] { "UW_GuideEntry", "UW_SelectableAction" }, report.Shows.Select(show => show.Asset).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.All(report.Shows, show => Assert.Contains("ST_SystemText", show.Tables));
        Assert.Contains("shows in 2 widget package(s)", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_that_no_widget_names_says_so_and_does_not_guess()
    {
        // A real key of ST_GameText, named by the game's code and by no widget package.
        TextShowsReport report = TextShows.Look(Game, "ItemName_QuickSlide");

        Assert.Equal("ST_GameText", report.Table);
        Assert.Empty(report.Shows);
        Assert.Contains("No widget package names the key 'ItemName_QuickSlide'", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rich_text_style_table_holds_no_text()
    {
        TextShowsReport report = TextShows.Look(Game, "MenuText_Save");

        RichTextTable style = Assert.Single(report.RichText, table => table.Name == "DT_RichTextStyle");
        Assert.Equal(1, style.Rows);
        Assert.False(style.HoldsText);
        Assert.Contains("Font", style.Fields);
        Assert.Contains("ColorAndOpacity", style.Fields);
    }

    [Fact]
    public void A_key_no_table_holds_is_refused_with_a_sentence()
    {
        TextShowException error = Assert.Throws<TextShowException>(() => TextShows.Look(Game, "NoSuchKey_AtAll"));

        Assert.Contains("no string table holds the key 'NoSuchKey_AtAll'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_content_folder_is_refused_with_a_sentence()
    {
        TextShowException error = Assert.Throws<TextShowException>(() => TextShows.Look(@"C:\no\such\folder", "MenuText_Save"));

        Assert.Contains("no Content folder", error.Message, StringComparison.Ordinal);
    }
}
