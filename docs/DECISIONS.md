# Decisions

One page per decision that shapes the toolkit, newest last. Each says what was
chosen, what was measured, and what is still unproven.

## D1 — Room assets: the editor plugin writes, UAssetAPI reads (phase 12)

**Chosen:** an Unreal editor plugin will be the only thing that writes a room
package (`.umap`). Everything that reads a room — the CLI, the API, the page, the
agent tools and CI — reads it in-process with UAssetAPI. The two paths share one
reader in `Cvr.Core.Rooms`, so an actor list from the page and one from the CLI
are the same code.

**Why:** three routes were on the table.

- An editor Python script: writes through the engine, but every run needs an open
  editor, a project and a long startup, and it cannot run in CI.
- An editor plugin: writes through the engine, keeps the package's own
  serialisation, can report what the engine normalised, and is the only route
  that can cook. Needs the editor, so phases 13–14 stay human-in-the-loop.
- `UAssetAPI` writes: no editor, works in CI, but it re-serialises the whole
  package with a third-party writer, and nothing guarantees the engine reads it
  back the same way.

Reads do not have that risk, so they live in core. Writes keep the engine as the
authority, which is what "if writes are not safe, room editing stays
editor-only" in the roadmap protects.

**Measured, 11 December 2026, game 0.5.1, `UAssetAPI` 1.1.0:**

| What | Result |
| --- | --- |
| `DAC_000.umap` | 68,461 bytes, 109 exports, 133 imports, 390 names |
| Actors found | 16, from the objects with a `RootComponent` |
| Classes | 9 kinds: 4 small candles, 3 enemies, 3 room layers, 1 large candle, 1 chest, 1 moving platform, 1 player start, 1 save station, 1 brush |
| Example | `BP_SaveStation_C_1` at (1088, 0, 128) |
| Read time | 19–55 ms in the page, 213–318 ms in the CLI (cold start) |
| Write back + byte compare | **identical, 68,461 bytes, same actors** |
| Write time | 24–66 ms |

So a UAssetAPI read then write of this package is byte-for-byte lossless. That is
one small room package, not the whole game: the check runs on every room on
request (`cvr room check`, `POST /api/room/check`), so a package that does not
survive will say so before anyone edits it.

**What this does not prove:**

- That the engine loads a package written by UAssetAPI. The check compares bytes,
  which cannot show whether the engine accepts them; only a launch can, and no
  Unreal editor is installed on this machine (`C:\Program Files\Epic Games` is
  empty).
- That a package edited (not merely rewritten) keeps working: changing an actor's
  transform or adding one exercises table and name changes the identical-write
  path does not.
- That every room package is this well behaved. 16 actors in one package is a
  small sample; larger packages with blueprints, sublevels or cooked data may
  differ.
- Cooking and packaging: only the editor can do that, which is the other reason
  writes stay there.

**How the actor is found:** an actor is an export with a `RootComponent` object
property. Its place comes from that component's `RelativeLocation` and
`RelativeRotation`, which `UAssetAPI` 1.1.0 keeps inside `StructPropertyData.Value`
as `VectorPropertyData` and `RotatorPropertyData`. The `BP_RoomLayer` and
`Brush` exports are actors too and are listed, because a room edit has to know
about them.

## D2 — The saved import is used only when it is the cheaper side (phase 11)

**Chosen:** keep the saved copy of each open layout, and at open take the cheaper
of the two: read the layout fresh, or read the saved copy. The copy is used when
the layout is 64 KB or more, or when the times measured at import say the copy is
no slower. Otherwise the file is read. The page says which one was used and why
in one line.

**Why:** at the sizes measured the copy was slower (24–30 ms cached against
22–35 ms fresh, plus 91.8 KB of workspace), so the original rule "always use the
copy" made a normal open slower. The times are measured at import, where both
sides are paid anyway: the conversion is the read, and the copy is parsed once to
time it. The numbers are kept in the import stamp, so a restart still knows them.

**Unproven:** no layout in this game is 64 KB or larger (the biggest is 2,128
bytes, `MAP_001` with 122 rooms), so the large-layout branch has only been tested
with a synthetic size, not a real file. If a bigger layout appears, the rule
already covers it.
