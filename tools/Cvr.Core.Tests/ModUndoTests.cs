using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Install with a keeper, and undo in one step. Counts and bytes are the numbers a
/// person sees, so they are checked here.
/// </summary>
public sealed class ModUndoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-undo-" + Guid.NewGuid().ToString("n"));

    public ModUndoTests()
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
    public void Install_from_a_folder_packs_it_first_and_reports_the_bytes_before_and_after()
    {
        string game = Game("Layout.cvr", 100);
        string mod = Mod("box", "Maps/Layout.cvr", new string('n', 400));

        ModInstallReport report = ModInstall.InstallPath(mod, game, force: false);

        Assert.False(report.Unchanged);
        Assert.Equal(1, report.FilesWritten);
        Assert.Equal(100, report.BytesBefore);
        Assert.Equal(400, report.BytesAfter);
        Assert.Equal(400, new FileInfo(Path.Combine(game, "Maps", "Layout.cvr")).Length);
        Assert.True(File.Exists(Path.Combine(game, "Maps", "Layout.cvr.bak")));
    }

    [Fact]
    public void An_undo_puts_the_previous_file_back_with_the_counts_it_saw()
    {
        string game = Game("Layout.cvr", 100);
        string mod = Mod("box", "Maps/Layout.cvr", new string('n', 400));

        ModInstall.InstallPath(mod, game, force: false);

        ModUndoReport undo = ModInstall.Undo(game, "box");

        Assert.Equal(1, undo.FilesRestored);
        Assert.Equal(0, undo.FilesRemoved);
        Assert.Equal(1, undo.FilesBefore);
        Assert.Equal(400, undo.BytesBefore);
        Assert.Equal(1, undo.FilesAfter);
        Assert.Equal(100, undo.BytesAfter);
        Assert.Equal(100, new FileInfo(Path.Combine(game, "Maps", "Layout.cvr")).Length);
        Assert.False(Directory.Exists(Path.Combine(game, "Mods", "box")));
        Assert.Contains("400 bytes before", undo.Summary(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_undo_takes_away_a_file_the_install_added()
    {
        string game = Game("Layout.cvr", 10);
        string mod = Mod("fresh", "Maps/NEW.cvr", new string('n', 25));

        ModInstall.InstallPath(mod, game, force: false);

        ModUndoReport undo = ModInstall.Undo(game, "fresh");

        Assert.Equal(0, undo.FilesRestored);
        Assert.Equal(1, undo.FilesRemoved);
        Assert.Equal(25, undo.BytesBefore);
        Assert.Equal(0, undo.BytesAfter);
        Assert.False(File.Exists(Path.Combine(game, "Maps", "NEW.cvr")));
    }

    [Fact]
    public void An_undo_of_a_mod_that_is_not_installed_says_so()
    {
        string game = Game("Layout.cvr", 10);

        DirectoryNotFoundException error = Assert.Throws<DirectoryNotFoundException>(() => ModInstall.Undo(game, "ghost"));

        Assert.Contains("is not installed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_install_undone_gives_the_file_the_game_started_with()
    {
        // One game file holds the only keeper there is. A second install does not
        // replace it, so an undo goes back to what the game shipped with, never to
        // another mod. That is the safer of the two, and the page says so.
        string game = Game("Layout.cvr", 10);
        string first = Mod("twice", "Maps/Layout.cvr", new string('a', 50), version: "1.0.0");
        string second = Mod("twice", "Maps/Layout.cvr", new string('b', 70), version: "2.0.0");

        ModInstall.InstallPath(first, game, force: false);
        ModInstall.InstallPath(second, game, force: true);

        ModUndoReport undo = ModInstall.Undo(game, "twice");

        Assert.Equal(70, undo.BytesBefore);
        Assert.Equal(10, undo.BytesAfter);
        Assert.Equal(new string('o', 10), File.ReadAllText(Path.Combine(game, "Maps", "Layout.cvr")));
    }

    /// <summary>A game folder with one layout in Maps and a size that can be checked.</summary>
    private string Game(string layout, int bytes)
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content"));
        File.WriteAllText(Path.Combine(game, "Maps", layout), new string('o', bytes));
        return game;
    }

    /// <summary>A mod folder with one file and a manifest, ready to pack.</summary>
    private string Mod(string name, string target, string text, string version = "1.0.0")
    {
        string folder = Path.Combine(_root, "mod-" + name + "-" + version);
        string file = Path.Combine(folder, target.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        File.WriteAllText(
            Path.Combine(folder, ModPack.ManifestName),
            $$"""
            {
              "name": "{{name}}",
              "version": "{{version}}",
              "author": "tests",
              "description": "a test mod",
              "loadOrder": 0,
              "files": [ { "path": "{{target}}" } ]
            }
            """);

        return folder;
    }
}
