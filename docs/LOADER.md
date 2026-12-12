# The loader: one decision, four choices

A layout mod works today with no change to the game. The game lists the files in
`Maps` that end in `.cvr` and reads one. Drop a file in that folder and the game
picks it up.

Everything else a mod could hold — a texture, an item, an enemy, a line of text, a
sound — needs a small amount of code in the game. That code is the **loader**. This
page says what it would be, what it costs, and what happens if you say no.

## What the game would gain, hook by hook

| Hook | Where it runs | What it needs | What it gives |
| --- | --- | --- | --- |
| Read `Mods` at start | once, when the game boots | read `Mods/<name>/mod.json`; add each layout file it names to the pool of layouts | several mods at once, with a load order and a way to switch each one off without renaming files |
| Mount a mod's content | once, at boot, for each mod that has content | `FPackageName::RegisterMountPoint` for a loose folder (editor and dev builds), or mount a `.pak` with `FPakPlatformFile` (shipped build) | assets a mod adds, such as textures, materials and new data assets |
| Read mod data | where the game reads items, enemies, text and audio | the game reads one JSON or CSV file per kind of thing, and a mod adds rows | a mod can add an item, an enemy, a line of text or a sound |
| `cvr.mods` console command | any time, in a development build | one command handler that lists the mounted mods and reloads them | find a broken mod in a minute, with no restart |

None of this changes the engine. It is game code: a few functions in the game
module, called once at start, plus one console command.

## What happens with no hooks at all

- Layouts keep working: `cvr install` puts a file in `Maps`, and the game reads it.
- Everything else stays impossible: no new texture, item, enemy, text or sound can
  reach the game. The toolkit will still pack such a mod, and the install will
  refuse it, because the file has nowhere to go.
- The editor plugin, the page, the validator and the command line all keep
  working. They only ever read the game's own files.

## The choices

Pick one. Each line is the cost to you, in game code.

**A — Layouts only. No hook.**
Cost: nothing. Do nothing. What a person gets: layout mods, today, for ever.
What they never get: anything that is not a layout.

**B — Read `Mods` at start, plus `cvr.mods`.**
Cost: about one small file in the game module, roughly 80 lines, one rebuild,
plus a console command. One call at start, after the game lists `Maps`. What a
person gets: several layout mods at once, a load order, and an on/off switch.
Still layouts only. **This is the cheapest step that makes the mod folder mean
something.**

**C — B, plus mounting a mod's content.**
Cost: about 150 to 250 lines, and a way to pack a `.pak` for the shipped build
(the engine's `UnrealPak`, which the toolkit can call). Loose content works in the
editor and a development build; a shipped build needs the `.pak`. What a person
gets: a mod can add assets. New maps and textures become possible. New items and
enemies still need the game to look for them.

**D — C, plus data rows for items, enemies, text and audio.**
Cost: a schema, a loader in each place the game reads that data, and a decision
about what a mod may change. This is a design job, not a hook: expect days, not
hours. What a person gets: real content mods, the kind the roadmap's later phases
describe.

## What I would do

**B now, C when a real asset mod exists, D only if you want content mods.**
B is one file and one rebuild, and it turns `Mods/` into a real folder with a
switch. C is worth it the day someone has a texture to add; until then it is code
kept alive for nothing. D changes how the game reads its own data, so it needs a
design pass with you, not a patch.

You do not have to answer today. Phases 14 to 16 are the editor plugin, and they
need no loader: they open the project, move actors and save packages. The loader
only becomes urgent when someone wants to change more than a layout.

## If you say B

These are the changes, in plain words. The file names are proposals; the game
module may name them differently.

1. A new file in the game module, `Source/CVR/CVRModLoader.cpp` and `.h`, with two
   functions: `ReadMods()` and `ListMods()`.
2. One call to `ReadMods()` at start, in the same place the game reads `Maps`.
   `ReadMods()` looks at `Mods/*/mod.json`, reads the name, the load order and the
   layout files, and adds each layout file to the list the game already keeps.
3. One console command, `cvr.mods`, which prints each mod, its load order and the
   files it added. A second form, `cvr.mods reload`, reads the folder again.
4. Nothing else. No change to how a layout is read, no change to items, enemies,
   text or audio, and no change to a save file.

The toolkit already writes `Mods/<name>/mod.json`, so the format is fixed and
tested: name, version, author, description, load order, files with a size and a
sha256. The loader reads that file and nothing else it invents.
