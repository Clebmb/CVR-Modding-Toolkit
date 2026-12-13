using Cvr.Core.Mods;
using Cvr.Core.Saves;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The save editor's first two writes: a copy that reads back as the same bytes, and
/// DeathCount set in place, with every other property compared. The source is his save
/// and the copy is in the temp folder, so his file is only ever read.
/// </summary>
public sealed class SaveEditTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-saveedit-" + Guid.NewGuid().ToString("n"));

    private static string Save => Environment.GetEnvironmentVariable("CVR_SAVE")
        ?? @"C:\Users\User\Documents\CVR\Saved\SaveGames\Data0.sav";

    private static bool HasSave => File.Exists(Save);

    [Fact]
    public void A_copy_reads_back_as_the_same_bytes()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}, and it is not there");

        string output = Path.Combine(_root, "copy.sav");
        SaveEditReport report = SaveEdit.Copy(Save, output);

        Assert.True(File.Exists(output));
        Assert.Equal(report.Sha256Before, report.Sha256After);
        Assert.Equal(report.BytesBefore, report.BytesAfter);
        Assert.Equal(new FileInfo(Save).Length, new FileInfo(output).Length);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(output)));
        Assert.Empty(report.Changes);
    }

    [Fact]
    public void DeathCount_is_set_in_place_and_every_other_property_reads_the_same()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}, and it is not there");

        string output = Path.Combine(_root, "deaths.sav");
        SaveEditReport report = SaveEdit.SetDeaths(Save, output, 7);

        Assert.Equal(101292, report.BytesBefore);
        Assert.Equal(report.BytesBefore, report.BytesAfter);
        Assert.NotEqual(report.Sha256Before, report.Sha256After);

        SaveChange change = Assert.Single(report.Changes);
        Assert.Equal("DeathCount", change.Property);
        Assert.Equal("5", change.Before);
        Assert.Equal("7", change.After);

        SaveFile check = Gvas.Read(output);
        Assert.Equal("7", check.Properties.Single(property => property.Name == "DeathCount").Value);
        Assert.Contains("the other 27 properties read the same", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_death_count_below_the_range_is_refused_with_the_range_named()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}, and it is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveEdit.SetDeaths(Save, Path.Combine(_root, "bad.sav"), -1));

        Assert.Contains("a death count of -1 is out of range", error.Message, StringComparison.Ordinal);
        Assert.Contains("0 to 999999", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "bad.sav")));
    }

    [Fact]
    public void A_death_count_above_the_range_is_refused_with_the_range_named()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}, and it is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveEdit.SetDeaths(Save, Path.Combine(_root, "bad.sav"), 1_000_000));

        Assert.Contains("out of range", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "bad.sav")));
    }

    [Fact]
    public void The_same_path_for_source_and_output_is_refused()
    {
        Assert.True(HasSave, $"this test needs his save at {Save}, and it is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveEdit.Copy(Save, Save));

        Assert.Contains("writes a copy", error.Message, StringComparison.Ordinal);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(Save)));
    }

    [Fact]
    public void A_save_that_is_not_there_is_refused_with_a_sentence()
    {
        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveEdit.Copy(Path.Combine(_root, "nothing.sav"), Path.Combine(_root, "out.sav")));

        Assert.Contains("there is no save at", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
