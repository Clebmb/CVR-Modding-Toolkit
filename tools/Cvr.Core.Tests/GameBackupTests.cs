using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The backup and the restore on a temp game folder: one file saved, changed and put
/// back, and the files beside it left alone.
/// </summary>
public sealed class GameBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-backup-" + Guid.NewGuid().ToString("n"));

    [Fact]
    public void A_saved_file_is_put_back_and_the_files_beside_it_are_not_touched()
    {
        string game = Game();
        string backup = Path.Combine(_root, "backup");
        BackupResult saved = GameBackup.Save(game, backup, new[] { "CVR/Content/Paks/Test.txt" });

        Assert.Equal(1, saved.Files);
        Assert.True(File.Exists(saved.ManifestPath));

        string target = Path.Combine(game, "CVR", "Content", "Paks", "Test.txt");
        File.WriteAllText(target, "this is not the file that was saved");
        string neighbour = Path.Combine(game, "CVR", "Content", "Paks", "Keep.pak");
        string neighbourBefore = File.ReadAllText(neighbour);

        RestoreResult restored = GameBackup.Restore(game, backup);

        Assert.Equal(1, restored.Restored);
        Assert.Equal(0, restored.Missing);
        Assert.Equal("a saved file", File.ReadAllText(target));
        Assert.Equal(neighbourBefore, File.ReadAllText(neighbour));
    }

    [Fact]
    public void A_file_that_is_already_the_same_is_reported_as_such()
    {
        string game = Game();
        string backup = Path.Combine(_root, "backup");
        GameBackup.Save(game, backup, new[] { "CVR/Content/Paks/Test.txt" });

        RestoreResult restored = GameBackup.Restore(game, backup);

        Assert.Equal(0, restored.Restored);
        Assert.Equal(1, restored.Same);
    }

    [Fact]
    public void A_file_that_is_not_in_the_game_is_refused_with_a_sentence()
    {
        string game = Game();

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => GameBackup.Save(game, Path.Combine(_root, "backup"), new[] { "CVR/Nowhere.txt" }));

        Assert.Contains("is not a file in", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_path_outside_the_game_is_refused_with_a_sentence()
    {
        string game = Game();

        ArgumentException error = Assert.Throws<ArgumentException>(() => GameBackup.Save(game, Path.Combine(_root, "backup"), new[] { "../elsewhere.txt" }));

        Assert.Contains("is outside", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restore_with_no_manifest_is_refused_with_a_sentence()
    {
        string game = Game();

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => GameBackup.Restore(game, Path.Combine(_root, "empty")));

        Assert.Contains("there is no backup.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_backup_whose_copy_is_gone_reports_the_file_missing()
    {
        string game = Game();
        string backup = Path.Combine(_root, "backup");
        GameBackup.Save(game, backup, new[] { "CVR/Content/Paks/Test.txt" });
        File.Delete(Path.Combine(backup, "files", "CVR", "Content", "Paks", "Test.txt"));

        RestoreResult restored = GameBackup.Restore(game, backup);

        Assert.Equal(1, restored.Missing);
        Assert.False(restored.Ok);
    }

    [Fact]
    public void A_game_folder_that_is_not_there_is_refused_with_a_sentence()
    {
        DirectoryNotFoundException error = Assert.Throws<DirectoryNotFoundException>(() => GameBackup.Save(Path.Combine(_root, "nothing"), Path.Combine(_root, "backup"), new[] { "a.txt" }));

        Assert.Contains("there is no folder at", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A temp game folder with a pak folder of two files.</summary>
    private string Game()
    {
        string game = Path.Combine(_root, "game");
        string paks = Path.Combine(game, "CVR", "Content", "Paks");
        Directory.CreateDirectory(paks);
        File.WriteAllText(Path.Combine(paks, "Test.txt"), "a saved file");
        File.WriteAllText(Path.Combine(paks, "Keep.pak"), "a file beside it");

        return game;
    }
}
