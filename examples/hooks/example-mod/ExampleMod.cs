using Cvr.Core.Hooks;

namespace Cvr.ExampleHooks;

/// <summary>
/// The one example mod: five small hooks, one for each event, so the toolkit can
/// show that an event reaches a mod and that the mod's change reaches the game.
/// </summary>
/// <remarks>
/// Copy this file as the start of a real mod. Change the numbers and the items to
/// what the mod is for, keep the class public, and name the built DLL in
/// <c>mod.json</c>.
/// </remarks>
public sealed class ExampleMod : ICvrMod
{
    public string Name => "example-hooks";

    public void Load(IHookSink hooks)
    {
        // Damage is halved, so a run with this mod is easier. The game reads the
        // smaller number back from the call.
        hooks.On(GameEvent.Damage, call =>
        {
            // One test room makes the hook fail on purpose, to show that a hook
            // which throws loses only its own change: the error is reported and
            // the damage stays what the game said.
            if (string.Equals(call.Room, "ERR_000", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("the example mod cannot read ERR_000");
            }

            call.Amount = Math.Round(call.Amount / 2, 3);
            call.Note = "example: damage halved";
        });

        // A potion is counted twice: the amount a pickup gives goes up by one.
        hooks.On(GameEvent.ItemPickup, call =>
        {
            if (!call.Item.StartsWith("Potion", StringComparison.Ordinal)) return;

            call.Amount += 1;
            call.Note = "example: potion gives one more";
        });

        // A door stays shut in one test room, to show that a hook can stop an
        // outcome where that is safe. A door in any other room is left alone.
        hooks.On(GameEvent.Door, call =>
        {
            if (!string.Equals(call.Room, "TST_000", StringComparison.Ordinal)) return;

            call.Allowed = false;
            call.Note = "example: doors stay shut in TST_000";
        });

        // A chest gives Gold instead of what it held, three times.
        hooks.On(GameEvent.ChestOpened, call =>
        {
            call.Item = "Gold";
            call.Amount = 3;
            call.Note = "example: every chest gives 3 Gold";
        });

        // A kill is watched, not changed: this proves a hook sees the event even
        // when the outcome stays the game's.
        hooks.On(GameEvent.EnemyKilled, call =>
        {
            call.Note = $"example: saw {call.Subject} die";
        });
    }
}
