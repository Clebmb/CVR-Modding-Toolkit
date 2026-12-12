# Hooks for C# mods

A hook is a place in the game where a mod may look at what is about to happen,
and change it when that is safe. This page says what a hook is, what a mod looks
like, and how to prove one fires. No Unreal editor and no game are needed to build
or test a mod.

## What a hook can see

There are five events. Each one carries a room, a subject and, when it has one, an
item and a number.

| Event | Subject | Amount means | A hook may change |
| --- | --- | --- | --- |
| `damage` | the enemy class | the damage | the amount, or stop it |
| `item-pickup` | where it came from | how many | the item, the count, or stop it |
| `door` | the side: left, right, up, down | nothing | open or stop it |
| `chest-opened` | the chest actor | how many | what it gives, or stop it |
| `enemy-killed` | the enemy class | how many died | the count; a kill cannot be undone |

A hook may also write one plain sentence in `Note`, which the report shows.

## A mod

A mod is a folder with a `mod.json` and the DLL it names:

```json
{
  "name": "example-hooks",
  "version": "1.0.0",
  "loadOrder": 1,
  "hooks": [ "ExampleMod.dll" ]
}
```

The DLL holds one public class with a parameterless constructor that implements
`ICvrMod`:

```csharp
using Cvr.Core.Hooks;

public sealed class MyMod : ICvrMod
{
    public string Name => "my-mod";

    public void Load(IHookSink hooks)
    {
        hooks.On(GameEvent.Damage, call =>
        {
            call.Amount /= 2;          // the game deals half
            call.Note = "my mod: half damage";
        });
    }
}
```

Build it against `tools/Cvr.Core` and the types are the same ones the host uses,
so one `HookCall` type is shared. A mod is loaded into its own context, so it can
be unloaded again.

## Run it

```
cvr hook list examples/hooks/example-mod
cvr hook test examples/hooks/example-mod
cvr hook fire examples/hooks/example-mod --event damage --room DAC_000 --subject BP_EnemyPlaceholder_C_1 --amount 10
```

`hook test` fires one event of each kind and prints what every hook did:

```
folder     : C:\Users\User\Documents\CVR-Modding-Toolkit\examples\hooks\example-mod
mods       : 1, 5 handler(s)

event      : damage
call       : DAC_000 BP_EnemyPlaceholder_C_1
result     : allowed, changed
  hook     : example-hooks: amount 10 -> 5, example: damage halved
...
summary    : 5 event(s) fired, 4 changed, 0 error(s)
```

`--json` prints the same report as one document.

## The example mod

`examples/hooks/example-mod` is the proof that a hook fires. It asks for all five
events and does one small thing with each:

- damage is halved: 10 becomes 5;
- a `Potion` pickup pays one more;
- every chest gives 3 `Gold`;
- a door stays shut in the test room `TST_000` and nowhere else;
- a kill is counted and left alone.

It also throws on purpose in one room, `ERR_000`, to show the guard.

## What a hook may not do

- It cannot read or write a file in the game folder. Hooks change the call they
  are given; file writes go through the install commands, which keep a `.bak`.
- It cannot move an event to another room or change its subject.
- A hook that throws loses only its own change. The error is named in the report
  and the next hook still runs. The example mod does this on purpose.

## What is not wired yet

The game does not call the host. The toolkit fires the events; the game would have
to call the same five places from its own Blueprint or C++ code. That call is the
loader, and [LOADER.md](LOADER.md) lists what it costs. Until then a hook is
proven in the toolkit and nowhere else: `cvr hook test` is the proof, and there is
no claim that a run of the game used it.

Nothing in a hook can open a door or give an item that the game does not already
know. A hook changes an outcome the game was about to produce.
