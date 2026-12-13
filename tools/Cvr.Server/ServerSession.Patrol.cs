using Cvr.Core.Patrol;

namespace Cvr.Server;

/// <summary>
/// The patrol tasks of the game's behaviour trees, read from the packages. This is
/// phase 37 of the roadmap: read only, because the numbers sit in a blueprint.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every tree that holds a patrol task, with the numbers of the task.</summary>
    public object Patrol()
    {
        string game = RequireGame();

        try
        {
            return PatrolTrees.Read(game);
        }
        catch (PatrolException error)
        {
            throw new SessionException("patrol_unreadable", error.Message);
        }
    }
}
