using Cvr.Core.Sound;
using Cvr.Core.Tables;

namespace Cvr.Server;

/// <summary>
/// Which track each room plays, and one room's track set in a copy of the room
/// table. This is phase 47 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every room row with its track, plus the tracks and where they are used.</summary>
    public object Sound()
    {
        string game = RequireGame();

        try
        {
            return Assignments.Read(game);
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("table_missing", error.Message, 404);
        }
        catch (TableException error)
        {
            throw new SessionException("table_unreadable", error.Message);
        }
    }

    /// <summary>Set one room's track in a copy of the room table.</summary>
    public object SoundSet(string room, string track, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(track))
        {
            throw new SessionException("sound_missing", "a room and a track are needed.", 400);
        }

        string target = output ?? EditPath("DT_RoomParameter");

        try
        {
            return Assignments.Set(game, room, track, target, dryRun);
        }
        catch (SoundException error)
        {
            throw new SessionException("bad_sound_edit", error.Message);
        }
    }
}
