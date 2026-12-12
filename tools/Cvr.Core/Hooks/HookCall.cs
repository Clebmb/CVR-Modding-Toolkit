namespace Cvr.Core.Hooks;

/// <summary>
/// One event on its way through the hooks: what happened, and what the game will
/// do about it. A hook changes the outcome by changing a field here.
/// </summary>
/// <remarks>
/// A hook may change <see cref="Item"/>, <see cref="Amount"/>, <see cref="Allowed"/>
/// and <see cref="Note"/>. Everything else is the game's fact about the event and
/// is read only, so a mod cannot move the event to another room.
/// </remarks>
public sealed class HookCall
{
    public HookCall(GameEvent kind, string room, string subject, string item = "", double amount = 0)
    {
        Event = kind;
        Room = room ?? string.Empty;
        Subject = subject ?? string.Empty;
        Item = item ?? string.Empty;
        Amount = amount;
    }

    /// <summary>The event this call is about.</summary>
    public GameEvent Event { get; }

    /// <summary>Room the event happened in, such as <c>DAC_000</c>. Empty when the game does not say.</summary>
    public string Room { get; }

    /// <summary>What the event is about: an enemy class, a chest actor or a door side.</summary>
    public string Subject { get; }

    /// <summary>The item the game would give or take. Empty when the event has no item.</summary>
    public string Item { get; set; }

    /// <summary>Damage, count or chance, as the game gave it. The event says what it means.</summary>
    public double Amount { get; set; }

    /// <summary>False stops the outcome: no damage, no pickup, no door, no drop.</summary>
    public bool Allowed { get; set; } = true;

    /// <summary>One plain sentence about what a hook did, for the report.</summary>
    public string Note { get; set; } = string.Empty;
}
