namespace Cvr.Core.Hooks;

/// <summary>What a mod gets when it loads: it asks for the events it wants to see.</summary>
public interface IHookSink
{
    /// <summary>Ask for one event. The handler runs in the order the mods loaded.</summary>
    void On(GameEvent kind, Action<HookCall> handler);
}

/// <summary>
/// A C# mod: one public class with a parameterless constructor that implements
/// this interface, in the assembly the mod's <c>mod.json</c> names.
/// </summary>
public interface ICvrMod
{
    /// <summary>The name the report shows.</summary>
    string Name { get; }

    /// <summary>Called once, when the host loads the mod.</summary>
    void Load(IHookSink hooks);
}
