using Cvr.Core.Runs;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// A run is a folder that holds the seed, the folder, the time and a hash of every input.
/// The tests make their own fixture files, so no game folder and no game start are needed.
/// </summary>
public sealed class SeedRunTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-seedrun-" + Guid.NewGuid().ToString("n"));

    private string Fixture(string name, string text)
    {
        string path = Path.Combine(_root, "game", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);

        return path;
    }

    [Fact]
    public void A_run_records_its_seed_and_the_hash_of_every_input_and_reads_back_the_same()
    {
        string one = Fixture("save.sav", "one");
        string two = Fixture("table.uasset", "two");
        SeedRun run = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, Path.Combine(_root, "game"), new[] { one, two });

        Assert.Equal(7, run.Seed);
        Assert.Equal(2, run.Inputs.Count);
        Assert.True(File.Exists(run.File), $"the run must write '{run.File}'");

        SeedRun back = SeedRuns.Read(run.Folder);

        Assert.Equal(7, back.Seed);
        Assert.Equal(run.GameFolder, back.GameFolder);
        Assert.Equal(run.PreparedUtc, back.PreparedUtc);
        Assert.Equal(run.Inputs.Select(item => item.Sha256), back.Inputs.Select(item => item.Sha256));
    }

    [Fact]
    public void A_run_with_no_input_changed_compares_the_same()
    {
        string one = Fixture("save.sav", "one");
        SeedRun run = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, Path.Combine(_root, "game"), new[] { one });
        SeedRunCheck check = SeedRuns.Verify(run.Folder);

        Assert.True(check.Same);
        Assert.Contains("every one of the 1 input(s) holds the hash it had", check.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void One_changed_byte_in_one_input_is_caught_and_named()
    {
        string one = Fixture("save.sav", "one");
        string two = Fixture("table.uasset", "two");
        SeedRun run = SeedRuns.Prepare(Path.Combine(_root, "runs"), 7, Path.Combine(_root, "game"), new[] { one, two });

        byte[] bytes = File.ReadAllBytes(two);
        bytes[1] ^= 0x01;
        File.WriteAllBytes(two, bytes);

        SeedRunCheck check = SeedRuns.Verify(run.Folder);

        Assert.False(check.Same);
        SeedRunChange change = Assert.Single(check.Changes);
        Assert.Equal(two, change.Path, ignoreCase: true);
        Assert.Equal(change.Bytes, change.BytesNow);
        Assert.NotEqual(change.Sha256, change.Sha256Now);
        Assert.Contains("1 of the 2 input(s) changed after the run", check.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_runs_with_the_same_seed_and_inputs_compare_the_same_and_a_different_seed_is_named()
    {
        string one = Fixture("save.sav", "one");
        string game = Path.Combine(_root, "game");
        string root = Path.Combine(_root, "runs");
        SeedRun first = SeedRuns.Prepare(root, 7, game, new[] { one });
        SeedRun second = SeedRuns.Prepare(root, 7, game, new[] { one });
        SeedRun other = SeedRuns.Prepare(root, 8, game, new[] { one });

        SeedRunCompare same = SeedRuns.Compare(first.Folder, second.Folder);

        Assert.True(same.SameSeed);
        Assert.True(same.SameInputs);
        Assert.Contains("both runs used seed 7", same.Sum, StringComparison.Ordinal);

        SeedRunCompare differ = SeedRuns.Compare(first.Folder, other.Folder);

        Assert.False(differ.SameSeed);
        Assert.Contains("the seeds differ: 7 and 8", differ.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_seed_below_minus_one_is_refused_with_its_range()
    {
        string one = Fixture("save.sav", "one");
        ArgumentException error = Assert.Throws<ArgumentException>(() => SeedRuns.Prepare(Path.Combine(_root, "runs"), -2, Path.Combine(_root, "game"), new[] { one }));

        Assert.Contains("a seed of -2 is out of range", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_with_no_run_is_refused_with_a_sentence()
    {
        Directory.CreateDirectory(_root);
        ArgumentException error = Assert.Throws<ArgumentException>(() => SeedRuns.Read(Path.Combine(_root, "nothing")));

        Assert.Contains("there is no run at", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
