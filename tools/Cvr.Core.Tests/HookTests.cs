using Cvr.Core.Hooks;
using Xunit;

namespace Cvr.Core.Tests;

public sealed class HookTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-hook-tests", Guid.NewGuid().ToString("n"));

    public HookTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Windows may still hold the loaded assembly; the system cleans the temp folder later.
        }
    }

    /// <summary>A mod folder made from the example the repository ships.</summary>
    private string ModFolder()
    {
        string folder = Path.Combine(_root, "example-hooks");
        string source = Path.Combine(AppContext.BaseDirectory, "hooks", "example");
        Directory.CreateDirectory(folder);

        File.Copy(Path.Combine(source, "ExampleMod.dll"), Path.Combine(folder, "ExampleMod.dll"));
        File.Copy(Path.Combine(source, "mod.json"), Path.Combine(folder, "mod.json"));

        return folder;
    }

    private string Folder(string name)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void The_example_mod_loads_one_hook_for_each_event()
    {
        using HookHost host = HookHost.Load(ModFolder());

        LoadedHookMod mod = Assert.Single(host.Mods);

        Assert.Equal("example-hooks", mod.Name);
        Assert.Equal("1.0.0", mod.Version);
        Assert.Equal("ExampleMod.dll", mod.File);
        Assert.Equal(5, mod.Handlers);
        Assert.Equal(5, mod.Events.Count);
        Assert.Equal(5, host.Handlers);
    }

    [Fact]
    public void A_damage_hook_changes_the_number_the_game_would_deal()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome outcome = host.Fire(new HookCall(GameEvent.Damage, "DAC_000", "BP_EnemyPlaceholder_C_1", amount: 10));

        Assert.True(outcome.Allowed);
        Assert.Equal(5, outcome.Amount);
        Assert.True(outcome.Changed);
        Assert.Contains("amount 10 -> 5", Assert.Single(outcome.Steps));
        Assert.Contains("example: damage halved", outcome.Steps[0]);
        Assert.Empty(outcome.Errors);
    }

    [Fact]
    public void A_chest_hook_replaces_what_the_chest_gives()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome outcome = host.Fire(new HookCall(GameEvent.ChestOpened, "DAC_000", "BP_Chest_C_1", amount: 1));

        Assert.Equal(string.Empty, outcome.ItemIn);
        Assert.Equal("Gold", outcome.Item);
        Assert.Equal(3, outcome.Amount);
        Assert.Contains("item '' -> 'Gold'", Assert.Single(outcome.Steps));
    }

    [Fact]
    public void A_pickup_hook_leaves_an_item_it_does_not_know_alone()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome potion = host.Fire(new HookCall(GameEvent.ItemPickup, "DAC_000", "BP_Chest_C_1", item: "Potion", amount: 1));
        HookOutcome bone = host.Fire(new HookCall(GameEvent.ItemPickup, "DAC_000", "BP_Chest_C_1", item: "Bone", amount: 1));

        Assert.Equal(2, potion.Amount);
        Assert.True(potion.Changed);

        Assert.Equal(1, bone.Amount);
        Assert.False(bone.Changed);
        Assert.Contains("changed nothing", Assert.Single(bone.Steps));
    }

    [Fact]
    public void A_hook_can_stop_one_door_and_leave_the_others_alone()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome shut = host.Fire(new HookCall(GameEvent.Door, "TST_000", "right"));
        HookOutcome open = host.Fire(new HookCall(GameEvent.Door, "DAC_000", "right"));

        Assert.False(shut.Allowed);
        Assert.True(shut.Changed);
        Assert.True(open.Allowed);
        Assert.False(open.Changed);
    }

    [Fact]
    public void A_hook_that_throws_loses_only_its_own_change()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome outcome = host.Fire(new HookCall(GameEvent.Damage, "ERR_000", "BP_EnemyPlaceholder_C_1", amount: 10));

        Assert.Equal(10, outcome.Amount);
        Assert.True(outcome.Allowed);
        Assert.Empty(outcome.Steps);
        Assert.Contains("cannot read ERR_000", Assert.Single(outcome.Errors));
    }

    [Fact]
    public void Every_event_fires_once_through_the_example_mod()
    {
        using HookHost host = HookHost.Load(ModFolder());

        IReadOnlyList<HookOutcome> outcomes = host.FireAll();

        Assert.Equal(5, outcomes.Count);
        Assert.Equal(GameEvents.All, outcomes.Select(outcome => outcome.Event));
    }

    [Fact]
    public void An_event_no_hook_asked_for_passes_through_unchanged()
    {
        using HookHost host = HookHost.Load(ModFolder());

        HookOutcome outcome = host.Fire(new HookCall(GameEvent.EnemyKilled, "DAC_000", "BP_EnemyPlaceholder_C_1", amount: 1));

        Assert.True(outcome.Allowed);
        Assert.Equal(1, outcome.AmountIn);
        Assert.Equal(1, outcome.Amount);
        Assert.False(outcome.Changed);
        Assert.Contains("saw BP_EnemyPlaceholder_C_1 die", Assert.Single(outcome.Steps));
    }

    [Fact]
    public void A_folder_with_no_manifest_and_no_dll_is_refused()
    {
        HookException error = Assert.Throws<HookException>(() => HookHost.Load(Folder("empty")));

        Assert.Contains("not a hook mod", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manifest_may_not_name_a_file_outside_the_mod_folder()
    {
        string folder = Folder("escape");
        File.WriteAllText(Path.Combine(folder, "mod.json"), """{ "name": "escape", "hooks": [ "../outside.dll" ] }""");

        HookException error = Assert.Throws<HookException>(() => HookHost.Load(folder));

        Assert.Contains("inside the mod folder", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_manifest_may_not_name_a_file_that_is_not_there()
    {
        string folder = Folder("missing");
        File.WriteAllText(Path.Combine(folder, "mod.json"), """{ "name": "missing", "hooks": [ "NotHere.dll" ] }""");

        HookException error = Assert.Throws<HookException>(() => HookHost.Load(folder));

        Assert.Contains("NotHere.dll", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_event_names_are_stable_and_read_back()
    {
        Assert.Equal("damage", GameEvents.Name(GameEvent.Damage));
        Assert.Equal("item-pickup", GameEvents.Name(GameEvent.ItemPickup));
        Assert.Equal("chest-opened", GameEvents.Name(GameEvent.ChestOpened));
        Assert.True(GameEvents.TryParse("Enemy-Killed", out GameEvent killed));
        Assert.Equal(GameEvent.EnemyKilled, killed);
        Assert.False(GameEvents.TryParse("nope", out _));
    }
}
