using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The B install on a temp game folder: one patch pak in <c>Content/Paks</c>, read back,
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

    /// <summary>A real pak that holds one small file, made the way the toolkit makes one.</summary>
    private string Pak(string name = "proof")
    {
        string archive = Path.Combine(_root, name + ".pak");
        PakFile.Build(archive, new[] { new PakSource("CVR/Content/DataTable/DT_EnemyParameter.uasset", "the edited table"u8.ToArray()) });
        return archive;
    }

    private Dictionary<string, string> Prints()
    {
        return Directory
            .EnumerateFiles(Paks)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(path => (Name: Path.GetFileName(path)!, Hash: ModHash(File.ReadAllBytes(path))))
            .ToDictionary(file => file.Name, file => file.Hash, StringComparer.OrdinalIgnoreCase);
    }

    private static string ModHash(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public void A_pak_goes_in_as_one_new_file_and_reads_back_the_same()
    {
        Dictionary<string, string> before = Prints();
        string pak = Pak();

        PakInstallReport report = PakInstall.Install(pak, Game);
        byte[] pakBytes = File.ReadAllBytes(pak);

        Assert.False(report.Unchanged);
        Assert.Equal("ZZZ_toolkit_proof_P.pak", report.Name);
        Assert.Equal(Path.Combine(Paks, report.Name), report.Path);
        Assert.Equal(11, report.Version);
        Assert.Equal("../../../", report.MountPoint);
        Assert.Single(report.Entries);
        Assert.Equal("CVR/Content/DataTable/DT_EnemyParameter.uasset", report.Entries[0].Path);
        Assert.Equal(pakBytes.Length, report.Bytes);
        Assert.Equal(ModHash(pakBytes), report.Sha256);

        // The file is there, it reads back as a pak with the same entry, and the folder
        // holds one file more than it did.
        Assert.True(File.Exists(report.Path));
        Assert.Equal(pakBytes, File.ReadAllBytes(report.Path));
        Assert.Equal(report.Entries[0].Sha256, PakFile.Read(report.Path).Entries[0].Sha256);

        Dictionary<string, string> after = Prints();
        Assert.Equal(before.Count + 1, after.Count);

        foreach (var pair in before) Assert.Equal(pair.Value, after[pair.Key]);
    }

    [Fact]
    public void A_name_the_game_uses_is_refused_and_nothing_is_written()
    {
        string pak = Pak();
        string target = Path.Combine(Paks, "ZZZ_toolkit_proof_P.pak");

        // A file of the game's own already sits under the name this pak would take.
        File.WriteAllText(target, "a file the game shipped");
        Dictionary<string, string> before = Prints();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => PakInstall.Install(pak, Game));

        Assert.Contains("already holds", error.Message, StringComparison.Ordinal);
        Assert.Contains("not written over", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, Prints());
        Assert.Equal("a file the game shipped", File.ReadAllText(target));
    }

    [Fact]
    public void The_same_pak_twice_writes_nothing_the_second_time()
    {
        string pak = Pak();

        PakInstallReport first = PakInstall.Install(pak, Game);
        DateTime written = File.GetLastWriteTimeUtc(first.Path);
        Dictionary<string, string> after = Prints();

        PakInstallReport second = PakInstall.Install(pak, Game);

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
        string pak = Pak();
        PakInstallReport installed = PakInstall.Install(pak, Game);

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
        ArgumentException plain = Assert.Throws<ArgumentException>(() => PakInstall.Undo(Game, "ZZZ_toolkit_notes.pak"));
        ArgumentException path = Assert.Throws<ArgumentException>(() => PakInstall.Undo(Game, "ZZZ_toolkit_../CVR-Windows_P.pak"));

        Assert.Contains("will not touch it", pak.Message, StringComparison.Ordinal);
        Assert.Contains("does not end in", plain.Message, StringComparison.Ordinal);
        Assert.Contains("is a path", path.Message, StringComparison.Ordinal);
        Assert.Equal(before, Prints());
    }

    [Fact]
    public void A_file_that_is_not_a_pak_is_refused_and_nothing_is_installed()
    {
        string notAPak = Path.Combine(_root, "not-a-pak.pak");
        File.WriteAllText(notAPak, "this is not a pak");
        Dictionary<string, string> before = Prints();

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => PakInstall.Install(notAPak, Game));

        Assert.Contains("magic", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, Prints());
    }
}
