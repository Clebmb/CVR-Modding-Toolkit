using Cvr.Core.Deploy;
using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The B install on a temp game folder: one new file in <c>Content/Paks</c>, read back,
/// refused when the name is a game file, written once for the same bytes, and taken away
/// again with the folder as it was. The game's own package is checked around every step.
/// </summary>
public sealed class PakInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-paks-tests", Guid.NewGuid().ToString("n"));

    public PakInstallTests()
    {
        Directory.CreateDirectory(_root);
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

    private string Game
    {
        get
        {
            string game = Path.Combine(_root, "game");
            Directory.CreateDirectory(Path.Combine(game, "Maps"));
            Directory.CreateDirectory(Path.Combine(game, "Content", "Paks"));

            string pak = Path.Combine(game, "Content", "Paks", "CVR-Windows.pak");
            if (!File.Exists(pak)) File.WriteAllText(pak, "the game's own package");

            return game;
        }
    }

    private string Paks => Path.Combine(Game, "Content", "Paks");

    /// <summary>A pack that holds one small layout, made the way a person makes one.</summary>
    private string Pack(string name = "paks-demo")
    {
        string folder = Path.Combine(_root, "mod-" + name);
        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        File.WriteAllText(Path.Combine(folder, "Maps", "PROOF.cvr"), "a small harmless file");
        File.WriteAllText(
            Path.Combine(folder, ModPack.ManifestName),
            $$"""
            {
              "name": "{{name}}",
              "version": "1.0.0",
              "author": "tests",
              "description": "one file, to show the B install",
              "loadOrder": 0,
              "files": [ { "path": "Maps/PROOF.cvr" } ]
            }
            """);

        string archive = Path.Combine(_root, name + ModPack.Extension);
        ModPack.Pack(folder, archive);
        return archive;
    }

    private Dictionary<string, string> Prints()
    {
        return Directory
            .EnumerateFiles(Paks)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(path => (Name: Path.GetFileName(path)!, Hash: ModPack.Hash(File.ReadAllBytes(path))))
            .ToDictionary(file => file.Name, file => file.Hash, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_pack_goes_in_as_one_new_file_and_reads_back_with_the_same_bytes()
    {
        Dictionary<string, string> before = Prints();
        string pack = Pack();

        PakInstallReport report = PakInstall.Install(pack, Game);
        byte[] packBytes = File.ReadAllBytes(pack);

        Assert.False(report.Unchanged);
        Assert.Equal("~~toolkit-paks-demo-1.0.0.cvrmod", report.Name);
        Assert.Equal(Path.Combine(Paks, report.Name), report.Path);
        Assert.Equal(packBytes.Length, report.Bytes);
        Assert.Equal(ModPack.Hash(packBytes), report.Sha256);

        // The file is there, it reads back the pack's bytes, and the folder holds one
        // file more than it did.
        Assert.True(File.Exists(report.Path));
        Assert.Equal(packBytes, File.ReadAllBytes(report.Path));
        Assert.Equal(ModPack.Hash(packBytes), ModPack.Hash(File.ReadAllBytes(report.Path)));

        Dictionary<string, string> after = Prints();
        Assert.Equal(before.Count + 1, after.Count);

        // Every file of the game's own holds the hash it had.
        foreach (var pair in before) Assert.Equal(pair.Value, after[pair.Key]);
    }

    [Fact]
    public void A_name_the_game_uses_is_refused_and_nothing_is_written()
    {
        string pack = Pack();
        string name = PakInstall.TargetName(ModPack.Check(pack).Manifest);
        string target = Path.Combine(Paks, name);

        // A file of the game's own already sits under the name this pack would take.
        File.WriteAllText(target, "a file the game shipped");
        Dictionary<string, string> before = Prints();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => PakInstall.Install(pack, Game));

        Assert.Contains("already holds", error.Message, StringComparison.Ordinal);
        Assert.Contains("not written over", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, Prints());
        Assert.Equal("a file the game shipped", File.ReadAllText(target));
    }

    [Fact]
    public void The_same_pack_twice_writes_nothing_the_second_time()
    {
        string pack = Pack();

        PakInstallReport first = PakInstall.Install(pack, Game);
        DateTime written = File.GetLastWriteTimeUtc(first.Path);
        Dictionary<string, string> after = Prints();

        PakInstallReport second = PakInstall.Install(pack, Game);

        Assert.False(first.Unchanged);
        Assert.True(second.Unchanged);
        Assert.Equal(after, Prints());
        Assert.Equal(written, File.GetLastWriteTimeUtc(second.Path));
        Assert.Contains("Nothing was written", second.Summary(), StringComparison.Ordinal);
    }

    [Fact]
    public void Undo_takes_away_the_one_file_and_leaves_the_folder_as_it_was()
    {
        Dictionary<string, string> before = Prints();
        string pack = Pack();
        PakInstallReport installed = PakInstall.Install(pack, Game);

        PakUndoReport undo = PakInstall.Undo(Game, installed.Name);

        Assert.Equal(installed.Name, undo.Name);
        Assert.Equal(installed.Bytes, undo.Bytes);
        Assert.Equal(before.Count + 1, undo.FilesBefore);
        Assert.Equal(before.Count, undo.FilesAfter);
        Assert.False(File.Exists(installed.Path));
        Assert.Equal(before, Prints());
        Assert.Contains("removed", undo.Summary(), StringComparison.Ordinal);

        // A second undo has nothing to remove, and says so.
        FileNotFoundException again = Assert.Throws<FileNotFoundException>(() => PakInstall.Undo(Game, installed.Name));
        Assert.Contains("nothing to remove", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_this_build_did_not_write_is_refused_before_anything_is_deleted()
    {
        Dictionary<string, string> before = Prints();

        ArgumentException pak = Assert.Throws<ArgumentException>(() => PakInstall.Undo(Game, "CVR-Windows.pak"));
        ArgumentException plain = Assert.Throws<ArgumentException>(() => PakInstall.Undo(Game, "~~toolkit-notes.txt"));
        ArgumentException path = Assert.Throws<ArgumentException>(() => PakInstall.Undo(Game, "~~toolkit-../CVR-Windows.pak"));

        Assert.Contains("will not touch it", pak.Message, StringComparison.Ordinal);
        Assert.Contains("does not end in", plain.Message, StringComparison.Ordinal);
        Assert.Contains("is a path", path.Message, StringComparison.Ordinal);
        Assert.Equal(before, Prints());
    }
}
