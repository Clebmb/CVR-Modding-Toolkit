using Cvr.Core.Seeding;
using Xunit;

namespace Cvr.Core.Tests;

public class GameRandomizerTests
{
    // md5sum of these texts, run outside the toolkit:
    //   printf 'MAP_000.CVR' | md5sum  -> a71a7ad7f105191a475023827a3e96e8
    //   printf 'MAP_000'     | md5sum  -> bfe75379c53e1485b0934eb1cbb4b8e4
    [Theory]
    [InlineData("MAP_000.CVR", -1491436841)]     // 0xA71A7AD7
    [InlineData("MAP_Base.CVR", -1332627961)]    // 0xB091B607
    [InlineData("MAP_000", -1075358855)]         // 0xBFE75379
    public void The_seed_is_the_first_four_md5_bytes_read_big_endian(string text, int expected)
    {
        Assert.Equal(expected, GameSeed.FromText(text));
    }

    [Fact]
    public void The_seed_of_a_text_matches_its_md5_digest()
    {
        // 0xBFE75379 = 3219608441, which is -1075358855 as a signed 32-bit number.
        Assert.Equal(-1075358855, GameSeed.FromText("MAP_000"));
    }

    [Fact]
    public void An_empty_text_still_gives_a_seed()
    {
        // md5("") = d41d8cd98f00b204e9800998ecf8427e, so 0xD41D8CD9 = -736260903.
        Assert.Equal(-736260903, GameSeed.FromText(string.Empty));
    }

    [Fact]
    public void A_room_seed_is_the_file_name_and_the_room_name_with_nothing_between_them()
    {
        Assert.Equal("MAP_000.CVRSTR_000", GameSeed.RoomText("MAP_000.CVR", "STR_000"));
        Assert.Equal(GameSeed.FromText("MAP_000.CVRSTR_000"), GameRandomizer.RoomSeed("MAP_000.CVR", "STR_000"));
    }

    [Fact]
    public void The_same_seed_gives_the_same_choice_and_the_pool_keeps_its_order()
    {
        string[] pool = { "MAP_001.CVR", "MAP_000.CVR", "MAP_Base.CVR" };

        LayoutChoice first = GameRandomizer.ChooseLayout(pool, "MAP_000.CVR");
        LayoutChoice second = GameRandomizer.ChooseLayout(pool, "MAP_000.CVR");

        Assert.Equal(first.Index, second.Index);
        Assert.Equal(first.File, second.File);
        Assert.Equal(pool, first.Pool);
        Assert.Equal(pool[first.Index], first.File);
        Assert.InRange(first.Index, 0, pool.Length - 1);
    }

    [Fact]
    public void The_pool_order_is_not_sorted_before_the_draw()
    {
        string[] sorted = { "MAP_000.CVR", "MAP_001.CVR" };
        string[] reversed = { "MAP_001.CVR", "MAP_000.CVR" };

        LayoutChoice a = GameRandomizer.ChooseLayout(sorted, "same seed");
        LayoutChoice b = GameRandomizer.ChooseLayout(reversed, "same seed");

        Assert.Equal(a.Index, b.Index);
        Assert.NotEqual(a.File, b.File);
    }

    [Fact]
    public void A_one_file_pool_always_picks_that_file()
    {
        for (int seed = -3; seed <= 3; seed++)
        {
            LayoutChoice choice = GameRandomizer.ChooseLayout(new[] { "MAP_000.CVR" }, $"seed {seed}");

            Assert.Equal(0, choice.Index);
            Assert.Equal("MAP_000.CVR", choice.File);
        }
    }

    [Fact]
    public void An_empty_pool_is_refused()
    {
        Assert.Throws<ArgumentException>(() => GameRandomizer.ChooseLayout(Array.Empty<string>(), "seed"));
    }

    [Fact]
    public void The_stream_moves_forward_and_resets_to_its_seed()
    {
        var stream = new RandomStream(12345);

        float first = stream.Fraction();
        float second = stream.Fraction();

        stream.Reset();
        float again = stream.Fraction();

        Assert.NotEqual(first, second);
        Assert.Equal(first, again);
        Assert.InRange(first, 0f, 1f);
    }

    [Fact]
    public void A_draw_stays_inside_the_pool_for_every_seed()
    {
        string[] pool = { "a", "b", "c", "d", "e" };

        for (int seed = -5000; seed <= 5000; seed++)
        {
            // The record is built from text, so walk the stream the same way the choice does.
            var stream = new RandomStream(seed);
            int index = stream.Range(0, pool.Length - 1);

            Assert.InRange(index, 0, pool.Length - 1);
        }
    }

    [Fact]
    public void The_layout_is_fixed_after_one_draw()
    {
        Assert.Equal(1, GameRandomizer.DrawsBeforeLayoutIsFixed);
    }

    [Fact]
    public void A_pinned_choice_stays_the_same()
    {
        // A lock on the arithmetic, not proof of a match with the game: no game run
        // with a known seed exists to compare against yet.
        string[] pool = { "MAP_000.CVR", "MAP_001.CVR", "MAP_Base.CVR" };
        LayoutChoice choice = GameRandomizer.ChooseLayout(pool, "MAP_000.CVR");

        Assert.Equal(-1491436841, choice.Seed);
        Assert.Equal(1, choice.Index);
        Assert.Equal("MAP_001.CVR", choice.File);
    }
}
