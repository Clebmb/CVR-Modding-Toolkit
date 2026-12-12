using Cvr.Core.Seeding;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>The seeds a person keeps, in one small file.</summary>
public sealed class SeedShelfTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-seeds-" + Guid.NewGuid().ToString("n"));

    public SeedShelfTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public void A_shelf_that_has_never_been_written_is_empty()
    {
        var shelf = new SeedShelf(Path.Combine(_root, "seeds.json"));

        Assert.Empty(shelf.List());
        Assert.False(File.Exists(shelf.Path));
    }

    [Fact]
    public void Two_kept_seeds_are_listed_newest_last_with_their_layouts()
    {
        var shelf = new SeedShelf(Path.Combine(_root, "seeds.json"));

        shelf.Keep("run-one", "MAP_000.cvr", 11, orderProven: false);
        shelf.Keep("run-two", "MAP_003.cvr", 22, orderProven: false);

        IReadOnlyList<KeptSeed> seeds = shelf.List();

        Assert.Equal(2, seeds.Count);
        Assert.Equal("run-one", seeds[0].Text);
        Assert.Equal("MAP_000.cvr", seeds[0].Layout);
        Assert.Equal(11, seeds[0].Seed);
        Assert.False(seeds[0].OrderProven);
        Assert.Equal("run-two", seeds[1].Text);
    }

    [Fact]
    public void A_text_kept_twice_is_held_once_with_the_new_layout()
    {
        var shelf = new SeedShelf(Path.Combine(_root, "seeds.json"));

        shelf.Keep("same", "MAP_001.cvr", 5, orderProven: false);
        shelf.Keep("same", "MAP_007.cvr", 5, orderProven: false);

        KeptSeed seed = Assert.Single(shelf.List());
        Assert.Equal("MAP_007.cvr", seed.Layout);
    }

    [Fact]
    public void A_forgotten_seed_is_gone_and_a_second_forget_says_so()
    {
        var shelf = new SeedShelf(Path.Combine(_root, "seeds.json"));

        shelf.Keep("gone", "MAP_002.cvr", 9, orderProven: false);

        Assert.True(shelf.Forget("gone"));
        Assert.Empty(shelf.List());
        Assert.False(shelf.Forget("gone"));
    }

    [Fact]
    public void A_list_that_will_not_read_is_an_empty_list_not_a_crash()
    {
        string path = Path.Combine(_root, "seeds.json");
        File.WriteAllText(path, "this is not json");

        Assert.Empty(new SeedShelf(path).List());
    }
}
