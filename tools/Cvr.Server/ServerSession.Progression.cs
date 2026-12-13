using Cvr.Core.Progression;

namespace Cvr.Server;

/// <summary>
/// The progression graph: the unlocks of the game, the requirement gates they open,
/// and the save's word on each. This is phase 44 of the roadmap; nothing here writes.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The unlock, the gates and the save in one graph.</summary>
    public object Progression(string? save)
    {
        string game = RequireGame();

        try
        {
            return ProgressionGraph.Read(game, string.IsNullOrWhiteSpace(save) ? null : save);
        }
        catch (ProgressionException error)
        {
            throw new SessionException("progression_unreadable", error.Message);
        }
    }
}
