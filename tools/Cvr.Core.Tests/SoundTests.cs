using Cvr.Core.Tables;
using Cvr.Core.Sound;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 47: which track each room plays. The real room row DAC_000 names
/// BGM_DarkChapel; a copy gets BGM_LostVillage and reads it back, and the game's own
/// row keeps its track.
/// </summary>
public class SoundTests
{
    [Fact]
    public void Every_real_room_is_listed_with_the_track_it_plays()
    {
        string? game = Game();

        if (game is null) return;

        SoundReport report = Assignments.Read(game);

        Assert.Equal(119, report.Rooms.Count);
        Assert.Equal(69, report.Tracks.Count);
        Assert.Equal("BGM_DarkChapel", report.Rooms.Single(room => room.Room == "DAC_000").Music);
        Assert.Contains("DAC_000", report.Uses.Single(use => use.Track == "BGM_DarkChapel").Rooms);
    }

    [Fact]
    public void A_room_track_is_set_in_a_copy_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string copyGame = Path.Combine(folder.Path, "game");
        Directory.CreateDirectory(Path.Combine(copyGame, "Content", "DataTable"));
        string output = Path.Combine(copyGame, "Content", "DataTable", "DT_RoomParameter.uasset");

        SoundWriteResult result = Assignments.Set(game, "DAC_000", "BGM_LostVillage", output);

        Assert.True(result.Proved, result.Summary);
        Assert.Contains("now plays BGM_LostVillage", result.Summary, StringComparison.Ordinal);

        SoundReport copy = CopyReport(game, copyGame);
        Assert.Equal("BGM_LostVillage", copy.Rooms.Single(room => room.Room == "DAC_000").Music);
        Assert.Equal("BGM_DarkChapel", copy.Rooms.Single(room => room.Room == "DAC_001").Music);
        Assert.Equal(119, copy.Rooms.Count);

        Assert.Equal("BGM_DarkChapel", Assignments.Read(game).Rooms.Single(room => room.Room == "DAC_000").Music);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, "Content", "DataTable"));
        string output = Path.Combine(folder.Path, "Content", "DataTable", "DT_RoomParameter.uasset");

        SoundWriteResult result = Assignments.Set(game, "DAC_000", "BGM_LostVillage", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.Combine(folder.Path, "Content", "DataTable")));
    }

    [Fact]
    public void A_track_the_game_does_not_know_is_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, "Content", "DataTable"));
        string output = Path.Combine(folder.Path, "Content", "DataTable", "DT_RoomParameter.uasset");

        SoundException error = Assert.Throws<SoundException>(() => Assignments.Set(game, "DAC_000", "BGM_NoSuchTrack", output));

        Assert.Contains("BGM_NoSuchTrack", error.Message, StringComparison.Ordinal);
        Assert.Contains("no row named", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));

        SoundException room = Assert.Throws<SoundException>(() => Assignments.Set(game, "NO_000", "BGM_LostVillage", output));
        Assert.Contains("NO_000", room.Message, StringComparison.Ordinal);
    }

    // The copy game folder holds only the room table, so it reads that and takes the
    // track list from the game it was made from.
    private static SoundReport CopyReport(string game, string copyGame)
    {
        GameTableReport rooms = GameTables.Read(copyGame, Assignments.RoomTable);
        SoundReport tracks = Assignments.Read(game);
        var roomTracks = rooms.Rows.Select(row => new RoomTrack(row.Name, row.Fields.FirstOrDefault(field => field.Name == "MusicId")?.Value ?? string.Empty)).ToArray();

        return new SoundReport(Assignments.RoomTable, Assignments.MusicTable, roomTracks, tracks.Tracks, tracks.Uses, string.Empty);
    }

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_MusicParameter.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-sound-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
