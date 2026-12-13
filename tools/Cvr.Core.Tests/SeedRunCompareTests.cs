using Cvr.Core.Mods;
using Cvr.Core.Runs;
using Cvr.Core.Saves;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Two runs, on copies: the same seed and inputs match in one sentence; a changed input is
/// named with its byte offset; two seeds say so before anything else is compared; and two
/// saves are compared by the flag, the count and the list entry that differ.
/// </summary>
public sealed class SeedRunCompareTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-runcompare-" + Guid.NewGuid().ToString("n"));

    private static string Save => @"C:\Users\User\Documents\CVR\Saved\SaveGames\Data0.sav";
    private static bool HasSave => File.Exists(Save);

    private string Copy(string name)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "save.sav");
        File.Copy(Save, path);

        return path;
    }

    [Fact]
    public void Two_runs_with_the_same_seed_and_inputs_match_in_one_sentence()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Copy("two");
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(game);
        SeedRun a = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, game, new[] { one });
        SeedRun b = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, game, new[] { two });

        SeedRunCompare compare = SeedRuns.Compare(a.Folder, b.Folder);

        Assert.True(compare.SameSeed);
        Assert.True(compare.SameInputs);
        Assert.Equal($"both runs used seed 7 and the same {compare.Left.Inputs.Count} input hash(es)", compare.Sum);
        Assert.Empty(compare.Differences);
    }

    [Fact]
    public void One_changed_input_names_the_file_and_the_byte_offset()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Copy("two");
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(game);
        SeedRun a = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, game, new[] { one });
        byte[] bytes = File.ReadAllBytes(two);
        bytes[100] ^= 0x01;
        File.WriteAllBytes(two, bytes);

        SeedRun b = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, game, new[] { two });

        SeedRunCompare compare = SeedRuns.Compare(a.Folder, b.Folder);
        string line = Assert.Single(compare.Differences);

        Assert.Contains("save.sav has hash", line, StringComparison.Ordinal);
        Assert.Contains("first differing byte at offset 100: 0x", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_seeds_say_so_before_anything_else_is_compared()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Copy("two");
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(game);
        SeedRun a = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, game, new[] { one });
        byte[] bytes = File.ReadAllBytes(two);
        bytes[100] ^= 0x02;
        File.WriteAllBytes(two, bytes);

        SeedRun b = SeedRuns.Prepare(Path.Combine(_root, "runs"), 8, game, new[] { two });

        SeedRunCompare compare = SeedRuns.Compare(a.Folder, b.Folder);

        Assert.False(compare.SameSeed);
        string line = Assert.Single(compare.Differences);
        Assert.Equal("the seeds differ: 7 and 8", line);
        Assert.Contains("The inputs were not compared, so nothing here says the content changed.", compare.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_saves_with_only_the_death_count_differing_name_the_count()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Path.Combine(_root, "two");
        Directory.CreateDirectory(two);
        string other = Path.Combine(two, "save.sav");
        SaveEditReport report = SaveEdit.SetDeaths(one, other, 7);
        Assert.Equal(report.BytesBefore, report.BytesAfter);

        IReadOnlyList<string> lines = SeedRuns.CompareSaves(one, other);

        Assert.Contains(lines, line => line.StartsWith("DeathCount is 5 in the first run and 7 in the second", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_saves_with_a_list_entry_difference_name_the_entry()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Path.Combine(_root, "two");
        Directory.CreateDirectory(two);
        string other = Path.Combine(two, "save.sav");
        SaveSplice.SetListItem(one, other, "ConsumableList", "Potion", false, null);

        IReadOnlyList<string> lines = SeedRuns.CompareSaves(one, other);

        Assert.Contains(lines, line => line.Contains("ConsumableList holds", StringComparison.Ordinal) && line.Contains("Potion", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_saves_that_hold_the_same_values_give_no_line()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}");

        string one = Copy("one");
        string two = Path.Combine(_root, "two");
        Directory.CreateDirectory(two);
        string other = Path.Combine(two, "save.sav");
        File.Copy(one, other);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(one)), ModPack.Hash(File.ReadAllBytes(other)));

        Assert.Empty(SeedRuns.CompareSaves(one, other));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
