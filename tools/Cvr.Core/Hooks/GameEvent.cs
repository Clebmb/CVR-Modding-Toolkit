namespace Cvr.Core.Hooks;

/// <summary>One thing the game does that a mod can see, and sometimes change.</summary>
public enum GameEvent
{
    /// <summary>Damage is about to be dealt. <c>Amount</c> is the damage.</summary>
    Damage,

    /// <summary>An item is about to be picked up. <c>Item</c> is its id, <c>Amount</c> the count.</summary>
    ItemPickup,

    /// <summary>A door is about to open. <c>Subject</c> is the side: left, right, up or down.</summary>
    Door,

    /// <summary>A chest is about to open. <c>Item</c> is what it would give.</summary>
    ChestOpened,

    /// <summary>An enemy has died. <c>Subject</c> is its class, <c>Amount</c> how many died.</summary>
    EnemyKilled,
}

/// <summary>The stable names of the events, as a manifest and a command line spell them.</summary>
public static class GameEvents
{
    private static readonly GameEvent[] Every = { GameEvent.Damage, GameEvent.ItemPickup, GameEvent.Door, GameEvent.ChestOpened, GameEvent.EnemyKilled };

    /// <summary>Every event, in the order this toolkit lists them.</summary>
    public static IReadOnlyList<GameEvent> All => Every;

    /// <summary>The name of one event, such as <c>item-pickup</c>.</summary>
    public static string Name(GameEvent kind) => kind switch
    {
        GameEvent.Damage => "damage",
        GameEvent.ItemPickup => "item-pickup",
        GameEvent.Door => "door",
        GameEvent.ChestOpened => "chest-opened",
        GameEvent.EnemyKilled => "enemy-killed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "this event has no name"),
    };

    /// <summary>Read an event name, ignoring case. False when the text names no event.</summary>
    public static bool TryParse(string? text, out GameEvent kind)
    {
        foreach (GameEvent candidate in Every)
        {
            if (!string.Equals(Name(candidate), text?.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

            kind = candidate;
            return true;
        }

        kind = default;
        return false;
    }
}
