using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The one list of installed packs and the one remove, on a temp game folder that holds
/// three files: a pak this build wrote, the game's own package, and a stray file. The list
/// names only the first, and the remove takes only the first.
/// </summary>
public sealed class ModsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-mods-tests", Guid.NewGuid().ToString("n"));
    private readonly string _game;

    public ModsTests()
    {
        Directory.CreateDirectory(_root);
        _game = Build();
    }

    /// <summary>The game folder is built once, so a remove in one step stays removed.</summary>
    private string Build()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content", "Paks"));

        File.WriteAllText(Path.Combine(game, "Content", "Paks", "CVR-Windows.pak"), "the game's own package");
        File.WriteAllText(Path.Combine(game, "Content", "Paks", "notes.txt"), "not a pack");

        string archive = Path.Combine(_root, "proof.pak");
        PakFile.Build(archive, new[] { new PakSource("CVR/Content/Localization/Game/en/Game.locres", "the edited text"u8.ToArray()) });
        PakInstall.Install(archive, game);

        return game;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A reader may still hold the temp folder; the system cleans it later.
        }
    }

    private string Game => _game;

    private string Paks => Path.Combine(_game, "Content", "Paks");

    [Fact]
    public void The_list_names_only_the_pack_this_build_wrote()
    {
        InstalledPaksReport report = InstalledPaks.List(Game);

        Assert.Equal(3, report.Files);
        InstalledPak pack = Assert.Single(report.Packs);
        Assert.Equal("ZZZ_toolkit_proof_P.pak", pack.Name);
        Assert.True(pack.Readable);
        Assert.Equal(11, pack.Version);
        Assert.Equal(1, pack.Entries);
        Assert.Equal(64, pack.Sha256.Length);
        Assert.Contains("1 file(s)", pack.Summary());
        Assert.Contains("2 file(s)", report.Summary());
    }

    [Fact]
    public void A_remove_takes_the_one_pack_and_leaves_the_others()
    {
        InstalledPaksReport before = InstalledPaks.List(Game);
        PakUndoReport undo = InstalledPaks.Remove(Game, "ZZZ_toolkit_proof_P.pak");

        Assert.Equal(before.Packs[0].Bytes, undo.Bytes);
        Assert.Equal(3, undo.FilesBefore);
        Assert.Equal(2, undo.FilesAfter);
        Assert.Empty(InstalledPaks.List(Game).Packs);
        Assert.True(File.Exists(Path.Combine(Paks, "CVR-Windows.pak")));
        Assert.True(File.Exists(Path.Combine(Paks, "notes.txt")));
        Assert.Equal(2, InstalledPaks.List(Game).Files);
    }

    [Fact]
    public void A_name_this_build_did_not_write_is_refused()
    {
        Assert.Throws<ArgumentException>(() => InstalledPaks.Remove(Game, "CVR-Windows.pak"));
        Assert.Throws<ArgumentException>(() => InstalledPaks.Remove(Game, "notes.txt"));
        Assert.Throws<ArgumentException>(() => InstalledPaks.Remove(Game, "ZZZ_toolkit_proof.pak"));

        // Both files are still there, and the one pack is still listed.
        Assert.True(File.Exists(Path.Combine(Paks, "CVR-Windows.pak")));
        Assert.Single(InstalledPaks.List(Game).Packs);
    }

    [Fact]
    public void A_second_remove_of_the_same_name_says_there_is_nothing_to_remove()
    {
        InstalledPaks.Remove(Game, "ZZZ_toolkit_proof_P.pak");

        Assert.Throws<FileNotFoundException>(() => InstalledPaks.Remove(Game, "ZZZ_toolkit_proof_P.pak"));
    }

    [Fact]
    public void The_undo_sentence_names_the_install_that_puts_a_pack_back()
    {
        string sentence = InstalledPaks.Undo(Game);

        Assert.Contains("cvr paks install", sentence);
        Assert.Contains("--game", sentence);
    }
}
