using Cvr.Core.Formats;
using Cvr.Core.Install;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class GameInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-install-" + Guid.NewGuid().ToString("n"));

    private string Game => Path.Combine(_root, "game");

    private string Maps => Path.Combine(Game, "Maps");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void A_game_folder_has_maps_and_content()
    {
        GameFolderCheck check = GameInstall.CheckGameFolder(MakeGame());

        Assert.True(check.IsGame);
        Assert.Equal(Maps, check.MapsFolder);
    }

    [Fact]
    public void A_folder_without_maps_is_not_a_game()
    {
        Directory.CreateDirectory(Path.Combine(_root, "plain", "Content"));

        GameFolderCheck check = GameInstall.CheckGameFolder(Path.Combine(_root, "plain"));

        Assert.False(check.IsGame);
        Assert.Contains("has no Maps folder", check.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_is_not_there_is_not_a_game()
    {
        GameFolderCheck check = GameInstall.CheckGameFolder(Path.Combine(_root, "missing"));

        Assert.False(check.IsGame);
        Assert.Contains("there is no folder at", check.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_maps_folder_without_content_or_an_exe_is_not_a_game()
    {
        Directory.CreateDirectory(Maps);

        GameFolderCheck check = GameInstall.CheckGameFolder(Game);

        Assert.False(check.IsGame);
        Assert.Contains("no Content folder, CVR.uproject or .exe", check.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void An_install_adds_the_file_and_leaves_the_other_files_identical()
    {
        MakeGame("MAP_000.cvr", "MAP_001.cvr");
        byte[] other = File.ReadAllBytes(Path.Combine(Maps, "MAP_001.cvr"));
        byte[] probe = File.ReadAllBytes(TestData.Fixture("MAP_000.cvr"));

        InstallReport report = GameInstall.Install(Game, probe, "PROBE-A.cvr", 118);

        Assert.False(report.Unchanged);
        Assert.Null(report.Backup);
        Assert.Equal("PROBE-A.cvr", report.FileName);
        Assert.Equal(Path.Combine(Maps, "PROBE-A.cvr"), report.Path);
        Assert.Equal(probe, File.ReadAllBytes(report.Path));
        Assert.Equal(other, File.ReadAllBytes(Path.Combine(Maps, "MAP_001.cvr")));
        Assert.Equal(new[] { "MAP_000.cvr", "MAP_001.cvr", "PROBE-A.cvr" }, report.Maps.Select(file => file.Name).ToArray());
        Assert.Equal("added", Assert.Single(report.Changes).Action);
    }

    [Fact]
    public void An_install_keeps_the_file_that_was_there()
    {
        MakeGame("MAP_000.cvr");
        byte[] original = File.ReadAllBytes(Path.Combine(Maps, "MAP_000.cvr"));
        byte[] replacement = File.ReadAllBytes(TestData.Fixture("MAP_001.cvr"));

        InstallReport report = GameInstall.Install(Game, replacement, "MAP_000.cvr", 122);

        Assert.Equal(replacement, File.ReadAllBytes(report.Path));
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(Maps, "MAP_000.cvr.bak")));
        Assert.NotNull(report.Backup);
        Assert.Contains("kept as MAP_000.cvr.bak", report.Summary(), StringComparison.Ordinal);
        Assert.Equal(new[] { "replaced", "kept" }, report.Changes.Select(change => change.Action).ToArray());
    }

    [Fact]
    public void An_install_of_the_same_bytes_writes_nothing()
    {
        MakeGame("MAP_000.cvr");
        string target = Path.Combine(Maps, "MAP_000.cvr");
        DateTime before = File.GetLastWriteTimeUtc(target);

        InstallReport report = GameInstall.Install(Game, File.ReadAllBytes(target), "MAP_000.cvr", 118);

        Assert.True(report.Unchanged);
        Assert.Null(report.Backup);
        Assert.Empty(report.Changes);
        Assert.False(File.Exists(target + ".bak"));
        Assert.Equal(before, File.GetLastWriteTimeUtc(target));
    }

    [Fact]
    public void An_install_into_another_folder_leaves_the_game_folder_alone()
    {
        MakeGame("MAP_000.cvr");
        string elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);

        InstallReport report = GameInstall.Install(Game, File.ReadAllBytes(TestData.Fixture("MAP_000.cvr")), "PROBE-A.cvr", 118, elsewhere);

        Assert.Equal(elsewhere, report.MapsFolder);
        Assert.True(File.Exists(Path.Combine(elsewhere, "PROBE-A.cvr")));
        Assert.False(File.Exists(Path.Combine(Maps, "PROBE-A.cvr")));
    }

    [Fact]
    public void A_folder_that_is_not_a_game_is_refused_before_anything_is_written()
    {
        Directory.CreateDirectory(Path.Combine(_root, "plain"));

        ArgumentException error = Assert.Throws<ArgumentException>(() =>
            GameInstall.Install(Path.Combine(_root, "plain"), new byte[4], "PROBE-A.cvr", 1));

        Assert.Contains("no Maps folder", error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "plain")));
    }

    [Theory]
    [InlineData("Maps/PROBE-A.cvr")]
    [InlineData("C:\\Maps\\PROBE-A.cvr")]
    [InlineData("PROBE-A.txt")]
    [InlineData(".cvr")]
    public void A_name_must_be_a_file_name_that_ends_in_cvr(string name)
    {
        Assert.Throws<ArgumentException>(() => GameInstall.CheckName(name));
    }

    [Fact]
    public void A_plain_name_is_kept_as_it_is()
    {
        Assert.Equal("PROBE-A.cvr", GameInstall.CheckName("  PROBE-A.cvr  "));
        Assert.Equal("probe.cvr", GameInstall.CheckName("probe.cvr"));
    }

    [Fact]
    public void A_bad_name_does_not_touch_the_game_folder()
    {
        MakeGame();

        Assert.Throws<ArgumentException>(() => GameInstall.Install(Game, new byte[4], "..\\PROBE-A.cvr", 1));
        Assert.False(File.Exists(Path.Combine(_root, "PROBE-A.cvr")));
    }

    /// <summary>Make a game folder with the fixtures named in it, and return its path.</summary>
    private string MakeGame(params string[] maps)
    {
        Directory.CreateDirectory(Maps);
        Directory.CreateDirectory(Path.Combine(Game, "Content", "Level", "DAC"));

        foreach (string map in maps)
        {
            File.Copy(TestData.Fixture(map), Path.Combine(Maps, map), overwrite: true);
        }

        return Game;
    }
}
