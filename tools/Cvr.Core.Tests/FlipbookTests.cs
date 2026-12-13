using Cvr.Core.Art;
using Xunit;

namespace Cvr.Core.Tests;

public class FlipbookTests
{
    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    [Fact]
    public void The_game_lists_its_flipbooks()
    {
        IReadOnlyList<string> names = Flipbooks.Names(Game);

        Assert.True(names.Count > 800, $"the game holds {names.Count} flipbooks");
        Assert.Contains("FB_DeathSigil", names);
    }

    [Fact]
    public void One_flipbook_gives_its_frames_and_their_run()
    {
        FlipbookReport report = Flipbooks.Read(Game, "FB_DeathSigil");

        Assert.Equal(5, report.Frames.Count);
        Assert.Equal("SP_DeathSigil_0", report.Frames[0].Sprite);
        Assert.Equal(1, report.Frames[0].FrameRun);
        Assert.Equal("/Game/Character/Boss/Death/Sprite/SP_DeathSigil_0", report.Frames[0].SpritePath);
        Assert.Equal("SP_DeathSigil_4", report.Frames[4].Sprite);
    }

    [Fact]
    public void A_flipbook_says_that_its_pixels_are_compressed_and_names_the_library()
    {
        FlipbookReport report = Flipbooks.Read(Game, "FB_DeathSigil");

        Assert.Contains("Oodle", report.Pixels, StringComparison.Ordinal);
        Assert.Contains("keeps that decoder inside its own executable", report.Pixels, StringComparison.Ordinal);
        Assert.DoesNotContain("oo2core", report.Pixels, StringComparison.OrdinalIgnoreCase);
        Assert.False(report.Pixels.Contains("reachable", StringComparison.Ordinal));
    }

    [Fact]
    public void A_name_that_is_not_there_is_refused_with_a_sentence()
    {
        FlipbookException error = Assert.Throws<FlipbookException>(() => Flipbooks.Read(Game, "FB_NoSuchBook"));

        Assert.Contains("no flipbook named 'FB_NoSuchBook'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_content_folder_is_refused_with_a_sentence()
    {
        FlipbookException error = Assert.Throws<FlipbookException>(() => Flipbooks.Names(@"C:\no\such\folder"));

        Assert.Contains("no Content folder", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_frame_count_that_is_not_a_structure_is_refused_with_a_sentence()
    {
        // A name that exists but is not a flipbook: the package is a sprite, not a book.
        FlipbookException? error = null;

        try
        {
            Flipbooks.Read(Game, "SP_DeathSigil_0");
        }
        catch (FlipbookException problem)
        {
            error = problem;
        }

        Assert.NotNull(error);
        Assert.Contains("SP_DeathSigil_0.uasset", error!.Message, StringComparison.Ordinal);
    }
}
