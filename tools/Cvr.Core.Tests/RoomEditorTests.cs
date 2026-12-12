using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The room editor without Unreal: one actor moved, one copied, one deleted, on
/// copies of a real room package. The package comes from the machine's game folder
/// when there is one, so the tests that need it say why they step aside when there
/// is none.
/// </summary>
public class RoomEditorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-room-edit-" + Guid.NewGuid().ToString("n"));

    public RoomEditorTests()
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
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public void A_move_of_a_package_that_is_not_there_says_so()
    {
        RoomEditException error = Assert.Throws<RoomEditException>(() =>
            RoomEditor.Move("DAC_000", Path.Combine(_root, "none.umap"), "Any", new ActorPlace(0, 0, 0, 0, 0, 0), Path.Combine(_root, "out.umap")));

        Assert.Contains("no room package at", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "out.umap")));
    }

    [Fact]
    public void An_actor_that_is_not_there_is_refused_and_nothing_is_written()
    {
        string? package = Copy();

        if (package is null) return;

        string output = Path.Combine(_root, "refused.umap");

        RoomEditException error = Assert.Throws<RoomEditException>(() => RoomEditor.Delete("DAC_000", package, "NoSuchActor", output));

        Assert.Contains("no actor named 'NoSuchActor'", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_write_into_the_game_folder_is_refused()
    {
        string game = Path.Combine(_root, "game");
        string inside = Path.Combine(game, "Content", "Level", "DAC", "DAC_000.umap");

        RoomEditException error = Assert.Throws<RoomEditException>(() => RoomEditor.RefuseGameWrite(game, inside));

        Assert.Contains("install step", error.Message, StringComparison.Ordinal);

        // A copy anywhere else is allowed.
        RoomEditor.RefuseGameWrite(game, Path.Combine(_root, "edits", "DAC_000.umap"));
    }

    [Fact]
    public void An_actor_moves_turns_is_copied_and_deleted_on_copies_of_the_package()
    {
        string? package = Copy();

        if (package is null)
        {
            // The machine has no room package to read; the refusals above still ran.
            return;
        }

        string hash = Hash(package);
        IReadOnlyList<RoomActor> before = RoomPackage.Read("DAC_000", package).Actors;
        Assert.NotEmpty(before);

        string name = before.First(actor => actor.Class.Contains("Candle", StringComparison.Ordinal)).Name;

        // Move one actor a small distance.
        string moved = Path.Combine(_root, "moved.umap");
        RoomEditResult move = RoomEditor.Move("DAC_000", package, name, new ActorPlace(682, 0, 128, 0, 0, 0), moved);

        Assert.True(move.ActorsMatch);
        Assert.True(move.OthersUnchanged);
        Assert.True(move.Parses);
        double originalX = before.First(actor => actor.Name == name).X;

        Assert.Equal(before.Count, move.ActorsAfter.Count);
        Assert.Equal(1, move.Changed);
        Assert.Contains(move.ActorsAfter, actor => actor.Name == name && actor.X == 682);
        Assert.NotEqual(move.Sha256Before, move.Sha256After);
        Assert.True(move.ChangedBytes > 0 && move.ChangedBytes < move.BytesBefore);

        // Copy one actor beside itself.
        string copied = Path.Combine(_root, "copied.umap");
        RoomEditResult copy = RoomEditor.Duplicate("DAC_000", package, name, 0, 0, 200, copied);

        Assert.True(copy.ActorsMatch);
        Assert.True(copy.OthersUnchanged);
        Assert.Equal(1, copy.Added);
        Assert.Equal(before.Count + 1, copy.ActorsAfter.Count);
        Assert.Contains(copy.ActorsAfter, actor => actor.Name == name + "_copy");
        Assert.Contains(copy.ActorsAfter, actor => actor.Name == name && actor.X == originalX);

        // Delete one actor and the parts it owns.
        string deleted = Path.Combine(_root, "deleted.umap");
        RoomEditResult delete = RoomEditor.Delete("DAC_000", package, name, deleted);

        Assert.True(delete.ActorsMatch);
        Assert.True(delete.OthersUnchanged);
        Assert.Equal(1, delete.Removed);
        Assert.Equal(before.Count - 1, delete.ActorsAfter.Count);
        Assert.DoesNotContain(delete.ActorsAfter, actor => actor.Name == name);

        // The package that was read is exactly where it was, with the same bytes.
        Assert.Equal(hash, Hash(package));
        Assert.Equal(before, RoomPackage.Read("DAC_000", package).Actors);

        // An output that is already there is kept as .bak.
        RoomEditResult again = RoomEditor.Move("DAC_000", package, name, new ActorPlace(700, 0, 128, 0, 0, 0), moved);
        Assert.Equal(moved + ".bak", again.Backup);
        Assert.True(File.Exists(moved + ".bak"));
    }

    [Fact]
    public void An_edited_copy_installs_with_a_backup_and_reads_back()
    {
        string? package = Copy();

        if (package is null) return;

        string game = Path.Combine(_root, "game");
        string target = RoomPackage.PathOf(game, "DAC_000");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(package, target);

        string edited = Path.Combine(_root, "edited.umap");
        RoomActor first = RoomPackage.Read("DAC_000", package).Actors[0];
        RoomEditor.Move("DAC_000", package, first.Name, new ActorPlace(1, 2, 3, 0, 0, 0), edited);

        RoomInstallResult install = RoomEditor.Install("DAC_000", game, edited);

        Assert.Equal(target, install.Target);
        Assert.Equal(target + ".bak", install.Backup);
        Assert.True(File.Exists(install.Backup));
        Assert.Contains(RoomPackage.Read("DAC_000", target).Actors, actor => actor.Name == first.Name && actor.X == 1);
    }

    /// <summary>Copy the game's own DAC_000 package into the test folder, when there is one.</summary>
    private string? Copy()
    {
        string? source = Find();

        if (source is null) return null;

        string copy = Path.Combine(_root, "DAC_000.umap");
        File.Copy(source, copy, overwrite: true);

        return copy;
    }

    /// <summary>
    /// A room package to read: the environment variable first, then the two game
    /// folders this project is developed against.
    /// </summary>
    private static string? Find()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_ROOM_PACKAGE");

        if (named is not null && File.Exists(named)) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR\Content\Level\DAC\DAC_000.umap",
            @"C:\Games\CVR\CVR\Content\Level\DAC\DAC_000.umap",
        })
        {
            if (File.Exists(folder)) return folder;
        }

        return null;
    }

    private static string Hash(string path) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
