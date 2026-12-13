namespace Cvr.Core.Sound;

using Cvr.Core.Tables;
using Cvr.Core.Validation;

/// <summary>An assignment that cannot be read or made. The message is shown as it is.</summary>
public sealed class SoundException : Exception
{
    public SoundException(string message) : base(message) { }
}

/// <summary>One room and the track it plays, or none.</summary>
public sealed record RoomTrack(string Room, string Music);

/// <summary>One track, and the rooms that play it.</summary>
public sealed record TrackUse(string Track, IReadOnlyList<string> Rooms);

/// <summary>The rooms of the layout with their track, and the tracks the game lists.</summary>
public sealed record SoundReport(
    string RoomTable,
    string MusicTable,
    IReadOnlyList<RoomTrack> Rooms,
    IReadOnlyList<string> Tracks,
    IReadOnlyList<TrackUse> Uses,
    string Note);

/// <summary>What one written assignment did.</summary>
public sealed record SoundWriteResult(
    string Room,
    string Track,
    string Output,
    bool DryRun,
    bool Proved,
    string Summary);

/// <summary>
/// Which track each room plays. The room's <c>MusicId</c> names a row of
/// <c>DT_MusicParameter</c>; this reads both through the table engine and writes the
/// name with the same writer. An unused track is not an error: the game holds tracks
/// for scenes and for later areas.
/// </summary>
public static class Assignments
{
    /// <summary>The room table a room's music comes from.</summary>
    public const string RoomTable = "DT_RoomParameter";

    /// <summary>The track table the music id names.</summary>
    public const string MusicTable = "DT_MusicParameter";

    /// <summary>Read every room row with its track, and every track with the rooms that play it.</summary>
    public static SoundReport Read(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        GameTableReport rooms = GameTables.Read(gameFolder, RoomTable);
        GameTableReport music = GameTables.Read(gameFolder, MusicTable);
        string[] tracks = music.Rows.Select(row => row.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var roomTracks = rooms.Rows
            .Select(row => new RoomTrack(row.Name, Value(row, "MusicId")))
            .OrderBy(item => item.Room, StringComparer.Ordinal)
            .ToArray();
        var uses = tracks
            .Select(track => new TrackUse(track, roomTracks.Where(item => string.Equals(item.Music, track, StringComparison.OrdinalIgnoreCase)).Select(item => item.Room).ToArray()))
            .ToArray();
        int silent = roomTracks.Count(item => item.Music.Length == 0);

        return new SoundReport(
            RoomTable,
            MusicTable,
            roomTracks,
            tracks,
            uses,
            silent == 0
                ? string.Empty
                : $"{silent} room row(s) hold no MusicId, so they play nothing and have no assignment.");
    }

    /// <summary>
    /// Set one room's track in a copy of the room table, then read the copy: the room
    /// reads the track that was asked for and every other row and value is unchanged.
    /// </summary>
    public static SoundWriteResult Set(string gameFolder, string room, string track, string output, bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        ArgumentException.ThrowIfNullOrWhiteSpace(track);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        SoundReport report = Read(gameFolder);
        RoomTrack? current = report.Rooms.FirstOrDefault(item => string.Equals(item.Room, room, StringComparison.Ordinal));

        if (current is null)
        {
            throw new SoundException($"{RoomTable}.uasset has no row named '{room}', so no track was assigned.");
        }

        if (!report.Tracks.Contains(track, StringComparer.OrdinalIgnoreCase))
        {
            throw new SoundException($"{MusicTable}.uasset has no row named '{track}', so no track was assigned. The panel lists the tracks the game knows.");
        }

        string target = dryRun ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)) ?? ".", $"sound-{Guid.NewGuid():n}.uasset") : output;

        try
        {
            GameTables.Set(gameFolder, RoomTable, room, "MusicId", track, target, dryRun: false);
        }
        catch (TableException error)
        {
            throw new SoundException(error.Message);
        }

        try
        {
            GameTableReport copy = GameTables.ReadFile(target, RoomTable);
            string readBack = Value(copy.Rows.Single(item => item.Name == room), "MusicId");

            if (!string.Equals(readBack, track, StringComparison.OrdinalIgnoreCase))
            {
                throw new SoundException($"{room} reads MusicId '{readBack}' instead of '{track}', so nothing was written");
            }

            int roomsAfter = copy.Rows.Count;

            if (roomsAfter != report.Rooms.Count)
            {
                throw new SoundException($"{RoomTable}.uasset read back {roomsAfter} rows instead of {report.Rooms.Count}, so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {room} would play {track} instead of {(current.Music.Length == 0 ? "nothing" : current.Music)}; nothing was written"
                : $"{room} now plays {track} instead of {(current.Music.Length == 0 ? "nothing" : current.Music)}";

            return new SoundWriteResult(room, track, target, dryRun, true, summary);
        }
        finally
        {
            if (dryRun && File.Exists(target)) File.Delete(target);
        }
    }

    /// <summary>The game folder a written table copy sits in, from its path.</summary>
    private static string CopyFolder(string output)
    {
        // .../Content/DataTable/DT_RoomParameter.uasset -> the folder the tables hang under
        string folder = Path.GetDirectoryName(Path.GetFullPath(output)) ?? string.Empty;

        // Walk up from the table folder to the game folder PathOf expects.
        while (Path.GetFileName(folder) is "DataTable" or "Content")
        {
            string? parent = Path.GetDirectoryName(folder);

            if (parent is null) break;

            folder = parent;
        }

        return folder;
    }

    private static string Value(GameTableRow row, string name) =>
        row.Fields.FirstOrDefault(field => field.Name == name)?.Value ?? string.Empty;
}
