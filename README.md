# CVR Modding Toolkit

Build mods for **Castlevania Remembrance** in a browser, in a shell, or from an agent — no Unreal Engine, no editor, no waiting.

The game: [Castlevania Remembrance](https://github.com/Lakifume/CVR) — a roguelike DSVania fangame for PC.

This toolkit reads and writes the game's own files in C#: the castle map the shipped game loads, the room packages your editor saves, the data tables behind rooms, enemies, drops and saves. You get a browser page with a zoomable castle, a command line for scripts, and an MCP server so an agent can do the same work with the same checks.

**It has three ways in and one core.** Every button, command and tool ends in the same code, so they agree on what is valid and write the same bytes.

Screenshots of every panel are in [`docs/shots/`](docs/shots) — [the map editor with the tab bar](docs/shots/01-tabs-and-map.png), [game data](docs/shots/11-game-data-rooms.png), [text](docs/shots/29-text.png), [mods](docs/shots/10-mods-undo.png).

## Contents

- [Start here](#start-here)
- [Move and reshape the castle](#move-and-reshape-the-castle)
- [Make a map from nothing](#make-a-map-from-nothing)
- [Look inside a room](#look-inside-a-room)
- [Read and change the game's data](#read-and-change-the-games-data)
- [Edit a save](#edit-a-save)
- [Change the game's text](#change-the-games-text)
- [Packs and mods](#packs-and-mods)
- [Art and textures](#art-and-textures)
- [Seeds](#seeds)
- [Script mods in C#](#script-mods-in-c)
- [Check before you ship](#check-before-you-ship)
- [The browser page](#the-browser-page)
- [For agents](#for-agents)
- [Planned features](#planned-features)
- [What does not land yet](#what-does-not-land-yet)
- [How it is put together](#how-it-is-put-together)
- [Build, test, requirements](#build-test-requirements)
- [Licence](#licence)

## Start here

You need the .NET 8 SDK. Build once, then start the page on your own copy of the game:

```sh
git clone https://github.com/Clebmb/CVR-Modding-Toolkit
cd CVR-Modding-Toolkit
dotnet build tools/Cvr.sln
tools/Cvr.Cli/bin/Debug/net8.0/cvr serve --game "C:/Games/CVR/CVR"
```

1. **Build** — `dotnet build tools/Cvr.sln` takes about a minute.
2. **Start** — `cvr serve` opens the page for you.
3. **Point it at the game** — pass `--game`, or type the folder in the box at the top. Two known folders are offered beside it.

The page opens at **http://127.0.0.1:1747/**. The server listens on `127.0.0.1` only, so nothing on your network can reach it.

Put `tools/Cvr.Cli/bin/Debug/net8.0` on your `PATH` to type `cvr` on its own. `--port` changes the port, `--no-open` keeps your browser closed, `--state <folder>` moves the toolkit's own files.

The **game folder** is the shipped build — the one with `Maps` and `Content` beside `Castlevania Remembrance.exe`. The **source project** is the folder your editor saves. The page lists both under **Known folders** and works on whichever you pick.

The page is already built into the CLI in `ui/dist`, so `npm` is not needed to run anything. You need Node 20 only to change the page.

## Move and reshape the castle

The castle map is a `.cvr` file in `Maps`, and it is the one file the shipped game reads loose. Move a room here and the game shows it on the next run. No cook, no pak.

```sh
cvr layout info "C:/Games/CVR/CVR/Maps/MAP_000.cvr"
cvr layout set  "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --room DAC_000 --x 5 --z 5 --out "C:/work/MAP_000.cvr"
cvr layout install "C:/work/MAP_000.cvr" --game "C:/Games/CVR/CVR"
```

```
rooms      : 118
save rooms : 11
areas      : MET 49, UMZ 32, DAC 27, Transition 6, END 3, STR 1
first room : STR_000 at (0, 0)
```

`layout install` keeps the file that was there as `.cvr.bak` and prints both hashes, so you can prove what you replaced. `--dry-run` says what it would do and writes nothing.

In the page: **Map editor**. Drag to pan, wheel to zoom, click a room to select it. Move, duplicate, add, remove, set a save room. `Ctrl+Z` and `Ctrl+Y` step a hundred changes deep. `Ctrl+D` duplicates, `Delete` removes, the arrow keys move one cell (`Shift` for ten). **Install to game** is the only button that writes into `Maps`, and it tells you every file it added, replaced or kept.

| You want to | Command | Page button |
| --- | --- | --- |
| Read a layout | `cvr layout info <file.cvr>` | **Layouts** |
| Move a room | `cvr layout set <file.cvr> --room … --x … --z …` | drag a room |
| Turn a room into JSON | `cvr layout export <file.cvr> --out <project.json>` | — |
| Turn JSON back | `cvr layout import <project.json> --out <file.cvr>` | — |
| Put it in the game | `cvr layout install <file.cvr> --game <folder>` | **Install to game** |
| Drop a room | `cvr layout remove <project.json> --room <name> --out …` | **Remove** |
| Mark a save room | `cvr layout save <project.json> --room <name> --on --out …` | save switch |
| Compare two maps | `cvr layout diff <a> <b>` | **Compare with disk** |

The project document is one readable JSON file: every room with its cell, save flag, size, doors, music, time limit and flags. It round trips without losing a byte — `MAP_000` and `MAP_001` both write back to their original sha256.

## Make a map from nothing

A map does not have to start from one that ships. `layout new` writes an empty project, `layout add` places the first room, and `layout pair` puts each later room beside one that is there and pairs their doors in the same step:

```sh
cvr layout new  --name NEW_000.cvr --out NEW_000.json --game "C:/Games/CVR/CVR"
cvr layout add  NEW_000.json --area STR --at 0,0 --door right:0,0 --out NEW_000.json
cvr layout pair NEW_000.json --room STR_000 --side right --area DAC --door left:0,0 --door up:0,0 --out NEW_000.json
cvr layout save NEW_000.json --room STR_000 --on --out NEW_000.json
```

`layout pair` refuses a side with no door, a room that is not there, and a cell that is taken. It never leaves a door that faces nothing. A map built this way is proved end to end: 6 rooms chained from nothing, clean validate, a 108-byte `.cvr`, and a clean install.

## Look inside a room

A room is a package: `Content/Level/<area>/<area>_<nnn>.umap`. Read one, list its actors, and change a property in a copy:

```sh
cvr room actors "C:/Games/CVR/CVR" --room DAC_000
cvr room props  --game "C:/Users/User/Documents/CVR" --room DAC_000 --actor BP_ItemChest_C_1
cvr room set    --game "C:/Users/User/Documents/CVR" --room DAC_000 --actor BP_EnemyPlaceholder_C_6 \
                --name DefaultWeight --value 3 --out "C:/work/DAC_000.umap"
cvr room check  "C:/Games/CVR/CVR" --room DAC_000
```

- **`room actors`** lists every object in the package with its class, its name and its place.
- **`room props`** shows every property with the game's own name and a plain label beside it. A chest's `EventFlag` reads as "Chest event flag". A property this build cannot write is listed and marked read only, so nothing is written blind.
- **`room set`** writes one value into a copy and reads it back.
- **`room check`** writes a copy, compares it byte for byte and reads it again, so you know a write would lose nothing.
- **`room move`**, **`room duplicate`**, **`room delete`**, **`room place`** — move one actor, copy it beside itself, delete it, or place a copy of it at a point.

A room's floor, walls and ledges are **tile cells**, one number per cell, so a cell is the smallest part of a room you can change:

```sh
cvr room tiles --game "C:/Users/User/Documents/CVR" --room DAC_000 --layer FG
cvr room tile  --game "C:/Users/User/Documents/CVR" --room DAC_000 --layer FG \
               --x 3 --y 4 --tile 5 --out "C:/work/DAC_000_FG.uasset"
cvr room tile  --game "C:/Users/User/Documents/CVR" --room DAC_000 --layer FG \
               --x 3 --y 4 --erase --out "C:/work/DAC_000_FG_erased.uasset"
```

```
grid 0     : 48 x 28, 1344 cells, 327 with a tile
grid 1     : 48 x 28, 1344 cells, 351 with a tile
```

On `DAC_000_FG` a paint keeps the package at **320,469 bytes** and changes **1 cell of 1,344**; the copy is read back and every other cell must be unchanged, or nothing is written. In the page, **Game data → Tile grid** draws the grid and paints on a click.

In the page, **Actors** on the map draws a dot per actor at its own x and z, with class, name and place on hover. Pick an actor and press **Properties** to see all of it and set the values this build can write.

Room packages live loose in the source project; the shipped build keeps its rooms inside `Content/Paks`. So room edits show up in your editor project. See [what does not land yet](#what-does-not-land-yet).

## Read and change the game's data

Every table under `Content/DataTable` is readable, and the ones with a sheet are laid out as rows and columns with plain names:

```sh
cvr table list --game "C:/Games/CVR/CVR"
cvr table show --game "C:/Games/CVR/CVR" --table DT_RoomParameter --row DAC_000
cvr table set  --game "C:/Games/CVR/CVR" --table DT_RoomParameter --row DAC_000 \
               --field RoomWidth --value 3 --out "C:/work/DT_RoomParameter.uasset"
```

A set writes a copy, reads it back, and compares every other value in the table. `--dry-run` shows the change without writing.

A whole new row starts as a copy of one that is there, so it keeps that row's class and every value you do not change:

```sh
cvr table add --game "C:/Users/User/Documents/CVR" --table DT_EnemyParameter \
              --from Skeleton --row MySkeleton --set MinHealth=40 --set MaxHealth=400 \
              --out "C:/work/DT_EnemyParameter.uasset"
```

```
rows       : 73 -> 74
bytes      : 58734 -> 59424
  MinHealth            5 -> 40
  MaxHealth            500 -> 400
checks     : other rows unchanged True
```

The new row names the template's own `SpawnClass`, so it points at a class the game already has. A name the table holds, a read-only value and a write inside `Content/DataTable` are each refused. In the page, **Game data → Tables → Copy this row into a new row**.

```sh
cvr drop list --game "C:/Games/CVR/CVR" --table enemy
cvr drop set  --game "C:/Games/CVR/CVR" --table enemy --row Potion --field DropRatio --value 30 \
              --out "C:/work/DT_EnemyDropParameter.uasset"
```

Three drop tables are ready to read: `enemy`, `candle`, and `candle-group`. A build suffix in a column name is stripped, so `DropRatio_3_D48368B5…` shows as `DropRatio`.

The page's **Game data** tab has 18 views over the same files:

| View | What it shows | Writes |
| --- | --- | --- |
| **Saves** | The game's own saves, read only, with every value it did not read named | no |
| **Gate** | The install gate: every rule, a dry run, and what stays unproven | no |
| **Tables** | Every DataTable, with a sheet for rooms, enemies, items, weapons and containers | a copy |
| **Chests** | The chests of one room: the flag a chest sets, its facing, its mimic chance | a copy |
| **Sound** | Which track each room plays, from the room's `MusicId` | a copy |
| **Collision** | The tile collision of one room, and the map's thickness | a copy |
| **Items** | One item's card: what it is, what it points at, where it can drop | no |
| **Drops** | The three drop tables, one row per item, with a **Set** button | a copy |
| **Layers** | The layers of one room, and the place of each tile map | a copy |
| **Tile grid** | One room's tile cells, drawn, with a click to paint or erase a cell | a copy |
| **Starts** | The player starts of one room, and the door links the logic table names | a copy |
| **Placements** | The enemy placeholders of one room, and the palette of enemy names | a copy |
| **Progression** | What unlocks what, in the save's own order | no |
| **Patrol** | The patrol tasks of the game's behaviour trees | no |
| **Flipbooks** | The frames of one PaperFlipbook, and why no picture draws | no |
| **Flags** | One row per flag: the save's word on it, and the assets that name it | no |
| **Text** | The three string tables, every key with its text | a copy |
| **Save** | One save in full: header, 23 properties, and the four edits | a copy |

Every write goes to a copy and is read back before the page says it worked. A panel that only reads says so.

## Edit a save

The game keeps its saves under `%LOCALAPPDATA%\CVR\Saved\SaveGames`.

```sh
cvr save info --file "C:/Users/you/AppData/Local/CVR/Saved/SaveGames/Data0.sav"
```

```
file       : ...\Data0.sav
bytes      : 38760
save class : /Game/System/Save/BP_GameSave.BP_GameSave_C
engine     : 5.4.4 (++UE5+Release-5.4)
properties : 23, 2 not read
     CurrentRoom              NameProperty                12  DAC_002
     RoomDiscovery            MapProperty(NameProperty, Int64Property)   456  22 pair(s)
```

The **Save** view offers four writes on a **copy**: a death count, a flag set or cleared, an item added or removed, and a progression entry. The panel names the source and the copy. Your save file is never written.

## Change the game's text

Find a line and change it, then pack the change:

```sh
cvr text list --project "C:/Users/User/Documents/CVR" --like "Press any"
cvr text pak  --project "C:/Users/User/Documents/CVR" --key "SystemText.MenuText_Intro" \
              --value "MOD WORKS - PRESS A BUTTON" --pak "C:/work/ZZZ_cvr_text_P.pak"
```

```
texts      : 11
  SystemText.MenuText_Intro: Press any button
```

`text pak` writes a real version 11 pak with one entry, the game's `Game.locres`, and reads it back byte for byte. `cvr paks install` puts it beside `CVR-Windows.pak`; `cvr paks undo` takes it away again.

This one is built, installed, and **waiting on one game run** to prove the game mounts it. Until that run happens, treat it as unproven. Everything else in this README is measured.

## Packs and mods

Two ways to ship your work: a `.cvrmod` archive, or a pak.

**A `.cvrmod`** is a folder with a `mod.json` and the files it installs, packed into one archive with a size and sha256 for every file:

```sh
cvr mod pack "C:/work/my-mod" --out "C:/work/my-mod.cvrmod"
cvr mod verify "C:/work/my-mod.cvrmod"
cvr mod install "C:/work/my-mod.cvrmod" --game "C:/Games/CVR/CVR"
cvr mod list --game "C:/Games/CVR/CVR"
cvr mod uninstall my-mod --game "C:/Games/CVR/CVR"
```

An install checks the archive first, keeps what was there as `.bak`, and writes a record under `Mods/<name>/mod.json`. An uninstall puts the old files back. A game file keeps one `.bak`, so the undo always restores the file the game shipped with. This build installs layout mods — a `.cvr` under `Maps/` — and refuses a path outside `Maps/`, a path with `..`, and a file that is not a layout, and prints the reason.

**A pak** goes into `Content/Paks`:

```sh
cvr paks build  --file "C:/work/Game.locres" --as "CVR/Content/Localization/Game/en/Game.locres" --out "C:/work/ZZZ_cvr_text_P.pak"
cvr paks show   "C:/work/ZZZ_cvr_text_P.pak"
cvr paks install "C:/work/ZZZ_cvr_text_P.pak" --game "C:/Games/CVR/CVR"
cvr mods list   --game "C:/Games/CVR/CVR"
cvr mods remove ZZZ_cvr_text_P.pak --game "C:/Games/CVR/CVR" --confirm
```

`mods remove` refuses a name this build did not write, so the game's own `CVR-Windows.pak` is never touched. On a real game folder with six paks in it, the list names exactly the one that came from here. In the page, **Mods** shows a row per installed pack with a two-step remove and the undo sentence beside it.

`cvr stored list --install "C:/Games/CVR/CVR"` counts what a pak could override: 24,563 files listed, 22,985 cooked, 1,578 stored. The stored pictures and fonts all belong to the Unreal editor, not the game, so the text table, the configs and the project file are the real targets.

## Art and textures

```sh
cvr art list    --game "C:/Users/User/Documents/CVR"
cvr art show    --game "C:/Users/User/Documents/CVR" \
                --file "Character/Enemy/BoneArcher/Texture/TEX_BoneArcher_Arrow.uasset" \
                --out "C:/work/arrow.png"
cvr art replace --game "C:/Users/User/Documents/CVR" \
                --file "Character/Enemy/BoneArcher/Texture/TEX_BoneArcher_Arrow.uasset" \
                --png "C:/work/arrow.png" --out "C:/work/TEX_BoneArcher_Arrow.uasset"
cvr room art    --game "C:/Users/User/Documents/CVR" --room DAC_000 --out "C:/work/art"
```

```
textures   : 744
with a PNG : 27
no PNG     : 717
```

27 of the project's 744 textures keep the artist's PNG inside the package. `art show` cuts it out — the arrow above comes out at 32 × 6 pixels and 232 bytes — and `art replace` puts a same-size PNG back into a copy, checked three ways. The other 717 are compressed with a codec that lives inside the game's own executable, so their pixels cannot be read here. The page's **Textures** tab browses all 27.

## Seeds

The game never asks for a number. A seed is a piece of text, hashed with MD5, and the same text always gives the same run.

```sh
cvr seed "hello world" --game "C:/Games/CVR/CVR"
cvr seed save "hello world" --game "C:/Games/CVR/CVR" --save "Data0.sav"
```

The page's **Seeds** tab: type a seed, press **Pick**, open the map it chose, and **Keep this one** to save it. One thing is not yet proved against a run: the order of the pool of layouts. The page says so at the top of the tab, and every kept seed is marked `order unproven`.

## Script mods in C#

A mod does not have to be a file. A C# mod can look at five things the game is about to do and change the outcome where that is safe: damage, an item pickup, a door, a chest, and an enemy death.

```sh
cvr hook list examples/hooks/example-mod
cvr hook test examples/hooks/example-mod
cvr hook fire examples/hooks/example-mod --event damage --room DAC_000 --amount 10
```

```
event      : damage
call       : DAC_000 BP_EnemyPlaceholder_C_1
result     : allowed, changed
  hook     : example-hooks: amount 10 -> 5, example: damage halved
```

A hook that throws loses only its own change, and the report names the error. Read [docs/HOOKS.md](docs/HOOKS.md) for the five events and the rules. The game does not call the host yet — a hook is proved in the toolkit, not in a run.

## Check before you ship

`layout validate` reads a `.cvr` or a project document and reports what is wrong. It changes nothing. Every finding has a code, a level, the room it is about, and the byte offset of the room record.

```sh
cvr layout validate "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --game "C:/Games/CVR/CVR"
cvr layout validate "C:/work/MAP_000.json" --json
```

An error exits 1 because the game would break or lose a room. A warning still loads.

| Code | Level | Meaning |
| --- | --- | --- |
| `NAME_INVALID` | error | the name is not in the layout grammar |
| `DUPLICATE_NAME` | error | two rooms share one name |
| `DUPLICATE_CELL` | error | two rooms start on one cell |
| `ROOM_OVERLAP` | error | two room footprints share a cell |
| `DOOR_NO_ROOM` | error | a door opens into a cell with no room |
| `TOO_MANY_DOORS` | error | more doors than the room perimeter fits |
| `START_ROOM_MISSING` | error | no `STR_000` start room |
| `ROOM_PACKAGE_MISSING` | error | with `--game`: no package for the room |
| `EMPTY_LAYOUT` | warning | the layout has no rooms |
| `AREA_RESERVED` | warning | an area code the game ships no rooms for |
| `AREA_ROOM_COUNT` | warning | the room count differs from the game |
| `NO_BASE_DATA` | warning | the base map has no data for the room |
| `DOOR_UNMATCHED` | warning | the room next door has no door back |
| `DOOR_OUTSIDE_ROOM` | warning | a door sits outside the room |
| `TRANSITION_NEIGHBOURS` | warning | a transition room does not join two rooms |
| `SAVE_ROOM_NOT_NORMAL` | warning | a save flag on a boss or transition room |

On the shipped data `MAP_000` is clean. `MAP_001` has 9 warnings, all from three transition rooms the base map has no data for. `MAP_Base` reports an empty layout. Those are the base map being ahead of the game, and they are reported as warnings with counts.

`cvr index build <folder>` reads the game folder and lists its room packages, data tables, structs and music from file names only, so it stays fast. The result is cached per folder under `%LOCALAPPDATA%\CvrModdingToolkit\index`, never in the game. Any package change rebuilds it.

## The browser page

`cvr serve --game <folder>` gives you eight tabs:

| Tab | What is there |
| --- | --- |
| **Map editor** | The castle to scale in area colours, room panel, findings, actors, room art, install |
| **Game data** | 18 views over tables, saves, gate, chests, drops, the tile grid and more |
| **Packs** | Your own content packs, on a shelf |
| **Mods** | Every pak this build put in the game folder, with remove and undo |
| **Textures** | The 27 readable textures, one file each |
| **Scripts** | Hook mods and scripts, on a shelf |
| **Changes** | The edited layout beside its file, with a revert for each room |
| **Seeds** | Pick a seed, see the map, keep the good ones |

Shelves live in the toolkit's own folder (`%LOCALAPPDATA%\CvrModdingToolkit\content`), never in the game. A remove keeps the file in a `.removed` folder inside the shelf.

Everything the page needs is on disk, in the toolkit's own folder, and nothing of it goes into the game. Undo history is the one thing not kept across a reload, and the page says so.

The API under the page is documented at `/api/openapi.json`, with server-sent events on `/api/events`. Errors share one shape, with the request id:

```json
{ "error": { "code": "layout_has_errors", "message": "the layout has 4 error(s); tick force to write it anyway.", "requestId": "5f0c1a2e" } }
```

## For agents

`cvr mcp` serves the same commands over the Model Context Protocol. Without a flag it talks JSON-RPC on standard input and output; `cvr mcp --http` listens on `http://127.0.0.1:1748/mcp`.

**37 tools**, one CLI command behind each: `layout_info`, `layout_validate`, `layout_export`, `layout_import`, `layout_move`, `layout_add`, `layout_new`, `layout_pair`, `layout_duplicate`, `layout_remove`, `layout_save`, `layout_diff`, `layout_install`, `pak_list`, `pak_install`, `pak_remove`, `room_actors`, `room_move`, `room_duplicate`, `room_delete`, `room_install`, `room_place`, `room_grid_read`, `room_tile_paint`, `room_tile_erase`, `seed_pick`, `seed_compare`, `index_build`, `areas`, `table_list`, `table_show`, `table_set`, `row_enemy_new`, `row_weapon_new`, `row_ability_new`, `music_track_check`, `save_read`.

**7 resources**: `cvr://format`, `cvr://areas`, `cvr://layout`, `cvr://index`, `cvr://rooms`, `cvr://tables`, `cvr://save`. **3 prompts**: `plan_layout_change`, `audit_layout`, `read_game_data`.

A write needs `confirm: true`, lands only inside the edit folder (`CVR_EDIT_ROOT`, or the folder the server started in), and adds a line to `.cvr-audit.jsonl` with the tool, the file, its size and its hash.

The full guide, with a working session, is in [docs/AGENTS.md](docs/AGENTS.md).

## Planned features

**The roadmap is 40 of 55 phases built, 73 %.** What follows is the rest of it, grouped by what it touches. No dates: a piece lands when it is built and proved, and this line moves with it.

### Rooms

- **Platforms and ledges.** Paint the cells a player stands on, so a new floor holds weight. No cook is needed to build it; a cell's tile set has to change with its tile number.
- **A placeable palette.** Pick a real actor from a room and stamp copies where you click. `cvr room place` already puts a copy at any point you give; the palette page comes next.
- **A room's inside in the shipped game.** Your painted grid is proved in the source project today. The shipped build reads its own cooked rooms, so seeing it in the game needs a cook.

### Game data

- **Item and equipment rows.** The row engine is proved on enemies (73 → 74 rows, every other row equal). Next are the item table and a check that an icon slot is free.
- **Room logic.** A room flag and a logic row, with the room event named but not written. The event itself is a cooked blueprint.

### Shipping a change

- **The cook handoff.** Collect every file you changed into one folder, write the cook list in order, then pack the cooked result. `cvr paks build` already writes the pak.
- **A cooked-package probe.** A read-only study of one real cooked file: what this build can copy, and the first thing it cannot. It records that fact instead of guessing.
- **The mount proof with cooked content.** Needs a cooked file to put in the pak. That needs the game's author.

### Art and sound

- **The other 717 textures.** Character, boss and tile sheets. Needs the game's author to ship a mod folder, or a build that reads pixels without the game's own decoder.
- **New classes.** A custom character, enemy, weapon or ability. A new **row** is built; a new **class** needs a cooked asset, and that needs the author.
- **Music.** A track is measured and the swap refused with its numbers today. A real swap needs the game's own encoder.

### Waiting on you

- **The text pak.** Built and installed on your game folder. Start the game once: if the title line reads `MOD WORKS - PRESS A BUTTON`, the pak path is proved.

Every limit, with the one step that lifts it, is in [`BLOCKED.md`](BLOCKED.md).

## What does not land yet

| Thing | State | Why |
| --- | --- | --- |
| Castle map edits | **lands** | `Maps/*.cvr` is read loose by the shipped game |
| Layout install with backup | **lands** | proved on a real folder, prior file kept and hashed |
| Save edits | copy only | the page writes a copy and never your save |
| Room actors and properties | source project | the shipped build keeps cooked rooms in `Content/Paks` |
| Table and drop edits | copy only | a table copy needs a cook to be read |
| Text pak | **built, installs, one run pending** | a stored-file override is the only path that changes shipped text |
| 27 textures | source project | the other 717 are compressed with the game's own codec |
| Room art | 0 of 112 rooms | all 11 tile sheets keep no PNG |
| Tile grid paint | source project | a painted cell is proved by a read-back, and the game reads its cooked rooms |
| New table row | copy only | a table copy needs a cook to be read |
| Seed pool order | unproven | needs one run with a known seed |

The full record, phase by phase, with the numbers behind each claim, is in [`BLOCKED.md`](BLOCKED.md) and [`docs/ROADMAP-PART-3.md`](docs/ROADMAP-PART-3.md).

## How it is put together

```
tools/Cvr.Core        formats, model, validation and commands
tools/Cvr.Cli         `cvr …` for scripts and agents
tools/Cvr.Server      the local HTTP API `cvr serve` runs
tools/Cvr.Mcp         the MCP server `cvr mcp` runs, stdio and HTTP
ui/                   React app over that API; ui/dist is built into the CLI
ui/e2e                Playwright page tests and the screenshot run
tools/Cvr.Core.Tests  unit tests
tools/Cvr.Server.Tests HTTP contract tests
Plugins/CvrModding    Unreal 5.4 editor plugin (source only), unbuilt
```

The core is C# on .NET 8, because reading `.uasset` and `.umap` packages outside the editor needs a package library that works, and `UAssetAPI` does. That one library carries the CLI, the server and the MCP host.

The UI is React, TypeScript and Vite, drawn with plain SVG and CSS. Colours, spacing and type live in `ui/src/styles/tokens.css`; no component holds a hex colour.

## Build, test, requirements

```sh
dotnet build tools/Cvr.sln
dotnet test tools/Cvr.sln          # 643 tests

cd ui
npm install
npm run build                      # typecheck and build the page
npm test                           # map maths and shortcuts
npm run test:e2e                   # page tests, on a test game folder
npm run shots                      # retake docs/shots
```

The 643 are 537 in `Cvr.Core.Tests`, 87 HTTP contract tests in `Cvr.Server.Tests` and 19 MCP harness tests in `Cvr.Mcp.Tests`. The page tests and the screenshot run start the built `cvr.exe` against a copy made from the repo's fixture, then delete it. They never read or write your game folder.

You need:

- .NET 8 SDK on your `PATH` (if you installed it into your user folder, set `DOTNET_ROOT` to that folder).
- Node 20 or newer, for the UI only.
- Your own copy of Castlevania Remembrance 0.5.1, to work on real data.
- Unreal Engine 5.4.4 and Visual Studio 2022, only if you want to build the editor plugin.

**No Unreal Engine install is needed for anything else.** The toolkit reads and writes in C#. The plugin in `Plugins/CvrModding` is source and unbuilt; it is only better for the four jobs only the engine can do. See [docs/PLUGIN.md](docs/PLUGIN.md).

More reading: [docs/RUNNING.md](docs/RUNNING.md) walks from an export to a running game, [docs/FORMATS.md](docs/FORMATS.md) writes down the file formats, [docs/DECISIONS.md](docs/DECISIONS.md) says why each library was picked.

## Licence

MIT. See [LICENSE](LICENSE).

This repository holds no game content and no Konami assets. You point the tools at your own copy of the game. Castlevania Remembrance is the work of Lakifume and the people credited in its own repository.

The map format and its editing rules were worked out in the [CVR Map Builder](https://github.com/Lakifume/CVR-Map-Builder), which is also MIT. Its data files are used here, with the notice in [tools/data/NOTICE.md](tools/data/NOTICE.md).
