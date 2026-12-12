using System.Text;
using Cvr.Core.Seeding;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The seed pick and the save check, on real folders made by the test. The seed
/// rule itself is tested in <see cref="GameRandomizerTests"/>.
/// </summary>
public class SeedPickTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-seed-" + Guid.NewGuid().ToString("n"));

    public SeedPickTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Maps"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Theory]
    [InlineData("MAP_000.CVR")]
    [InlineData("castle")]
    [InlineData("")]
    public void The_same_text_always_picks_the_same_index_and_file(string text)
    {
        Files("MAP_000.cvr", "MAP_001.cvr", "MAP_Base.cvr");

        SeedPick first = SeedPicks.Pick(text, Maps);
        SeedPick second = SeedPicks.Pick(text, Maps);

        Assert.Equal(GameSeed.FromText(text), first.Seed);
        Assert.Equal(first.Index, second.Index);
        Assert.Equal(first.File, second.File);
        Assert.Equal(first.Pool, second.Pool);
        Assert.Equal(first.Pool[first.Index], first.File);
        Assert.InRange(first.Index, 0, first.Pool.Count - 1);
    }

    [Fact]
    public void The_pool_is_exactly_the_folder_listing_in_the_order_it_came_back()
    {
        Files("MAP_Base.cvr", "MAP_000.cvr", "MAP_009.cvr", "MAP_001.cvr");

        string[] listing = Directory.EnumerateFiles(Maps, "*.cvr").Select(Path.GetFileName).ToArray()!;
        SeedPick pick = SeedPicks.Pick("MAP_000.CVR", Maps);

        Assert.Equal(listing, pick.Pool);
        Assert.Equal(pick.Pool[pick.Index], pick.File);
        Assert.False(pick.OrderProven);
        Assert.Contains("unproven", pick.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_pool_order_can_pick_another_file_from_the_same_text()
    {
        string[] one = { "A.cvr", "B.cvr", "C.cvr" };
        string[] other = { "C.cvr", "B.cvr", "A.cvr" };

        LayoutChoice first = GameRandomizer.ChooseLayout(one, "MAP_000.CVR");
        LayoutChoice second = GameRandomizer.ChooseLayout(other, "MAP_000.CVR");

        Assert.Equal(first.Index, second.Index);
        Assert.Equal(other[first.Index], second.File);
    }

    [Fact]
    public void A_Maps_folder_with_no_layout_is_refused()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => SeedPicks.Pick("MAP_000.CVR", Maps));

        Assert.Contains("holds no .cvr file", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_holding_a_pool_name_reports_that_name_and_where_it_is()
    {
        Files("MAP_000.cvr", "MAP_001.cvr");
        string save = Path.Combine(_root, "Data0.sav");

        byte[] head = Encoding.ASCII.GetBytes("GVAS" + new string('\0', 40));
        File.WriteAllBytes(save, head.Concat(Encoding.ASCII.GetBytes("MAP_001.cvr")).Concat(new byte[64]).ToArray());

        SaveName found = SaveNames.Find(save, SeedPicks.Pool(Maps));

        Assert.Equal("MAP_001.cvr", found.Name);
        Assert.Equal(head.Length, found.Offset);
        Assert.Contains("plain text", found.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_holding_the_name_as_UTF16_reports_it_too()
    {
        Files("MAP_000.cvr");
        string save = Path.Combine(_root, "Data0.sav");

        File.WriteAllBytes(save, new byte[16].Concat(Encoding.Unicode.GetBytes("MAP_000.cvr")).ToArray());

        SaveName found = SaveNames.Find(save, SeedPicks.Pool(Maps));

        Assert.Equal("MAP_000.cvr", found.Name);
        Assert.Contains("UTF-16", found.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_with_no_pool_name_says_so_and_does_not_guess()
    {
        Files("MAP_000.cvr");
        string save = Path.Combine(_root, "Data0.sav");

        File.WriteAllBytes(save, Encoding.ASCII.GetBytes("a save with no layout name in it"));

        SaveName found = SaveNames.Find(save, SeedPicks.Pool(Maps));

        Assert.Null(found.Name);
        Assert.Equal(-1, found.Offset);
        Assert.Contains("will not guess", found.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pick_and_the_save_name_are_compared_as_two_answers()
    {
        Files("MAP_000.cvr", "MAP_001.cvr", "MAP_Base.cvr");
        string save = Path.Combine(_root, "Data0.sav");
        File.WriteAllBytes(save, Encoding.ASCII.GetBytes("MAP_000.cvr"));

        SeedPick pick = SeedPicks.Pick("MAP_000.CVR", Maps);
        SaveName found = SaveNames.Find(save, pick.Pool);

        // The comparison is the caller's job: here it only has to be possible.
        Assert.NotNull(found.Name);
        Assert.Contains(found.Name!, pick.Pool);
    }

    private string Maps => Path.Combine(_root, "Maps");

    private void Files(params string[] names)
    {
        foreach (string name in names)
        {
            File.WriteAllBytes(Path.Combine(Maps, name), new byte[6]);
        }
    }
}
