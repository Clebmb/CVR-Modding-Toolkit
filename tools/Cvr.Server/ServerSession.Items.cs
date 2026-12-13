using Cvr.Core.Items;

namespace Cvr.Server;

/// <summary>
/// One item with everything that points at it: its row, its kind row, the class it
/// names, the pools that drop it and the save lists that hold it. This is phase 45 of
/// the roadmap; nothing here writes.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The card of one item, and the names that have no row.</summary>
    public object ItemGraph(string? name, string? save)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SessionException("item_missing", "an item name is needed, for example Potion.", 400);
        }

        try
        {
            return Cvr.Core.Items.ItemGraph.Read(game, name.Trim(), string.IsNullOrWhiteSpace(save) ? null : save);
        }
        catch (ItemException error)
        {
            throw new SessionException("item_unreadable", error.Message);
        }
    }
}
