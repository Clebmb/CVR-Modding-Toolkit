using Cvr.Core.Flags;

namespace Cvr.Server;

/// <summary>
/// The event flags of a save, paired with the room event assets that name them and the
/// logic table. This is phase 43 of the roadmap; nothing here writes.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every flag with the save's word on it and the assets that name it.</summary>
    public object Flags(string? save)
    {
        string game = RequireGame();

        try
        {
            return FlagPairs.Read(game, string.IsNullOrWhiteSpace(save) ? null : save);
        }
        catch (FlagException error)
        {
            throw new SessionException("flags_unreadable", error.Message);
        }
    }
}
