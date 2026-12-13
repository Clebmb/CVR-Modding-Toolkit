using Cvr.Core.Drops;

namespace Cvr.Server;

/// <summary>
/// The enemy drop pool: the items an enemy can drop, the weight of each, and the two
/// rates that decide whether a drop happens. This is phase 40 of the roadmap: read
/// only, because the pick itself is bytecode.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The pool, the shares, the rates and the ratios that are not a percent.</summary>
    public object DropPool()
    {
        string game = RequireGame();

        try
        {
            return EnemyDropPool.Read(game);
        }
        catch (DropPoolException error)
        {
            throw new SessionException("drop_pool_unreadable", error.Message);
        }
    }
}
