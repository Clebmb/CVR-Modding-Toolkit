# Agents: the MCP server

`cvr mcp` serves this toolkit over the Model Context Protocol, so an agent can
read and edit a castle layout with no editor running. It uses the official C#
SDK (`ModelContextProtocol.AspNetCore` 2.4.1) and the same core code as the CLI
and the page.

## Start it

```
cvr mcp                  # stdio: JSON-RPC on stdin and stdout
cvr mcp --http           # HTTP on 127.0.0.1:1748 at /mcp
cvr mcp --http --port 1750
```

stdio is the usual shape: the agent starts the process and talks to it. Logs go
to stderr, so stdout carries the protocol only.

For an agent that reads a configuration file, the entry looks like this:

```json
{
  "command": "C:/path/to/cvr.exe",
  "args": ["mcp"]
}
```

For a client that speaks HTTP, point it at `http://127.0.0.1:1748/mcp`. The
endpoint binds to `127.0.0.1` only.

## Tools

Every tool has one CLI command behind it. Nothing is implemented twice.

| Tool | CLI command | What it does |
| --- | --- | --- |
| `layout_info` | `layout info` | rooms, save rooms, areas, first room |
| `layout_validate` | `layout validate` | findings with code, level, room and offset |
| `layout_export` | `layout export` | `.cvr` to a JSON project |
| `layout_import` | `layout import` | JSON project to `.cvr`, with `.bak`, force rule |
| `layout_move` | `layout move` | move a room to a cell |
| `layout_add` | `layout add` | add a room to an area, with a size and doors you give or the base map's |
| `layout_new` | `layout new` | make an empty layout with a file name |
| `layout_pair` | `layout pair` | put a room beside one and pair their doors in one step |
| `layout_duplicate` | `layout duplicate` | copy a room to the next free name |
| `layout_remove` | `layout remove` | remove a room |
| `layout_save` | `layout save` | set or clear the save flag |
| `layout_diff` | `layout diff` | added, removed, moved and changed rooms |
| `room_actors` | `room actors` | every actor in one room package, with class, place and rotation |
| `room_move` | `room move` | move an actor in a copy, and turn it |
| `room_duplicate` | `room duplicate` | copy an actor and its parts into a copy |
| `room_delete` | `room delete` | delete an actor from a copy |
| `room_install` | `room install` | put an edited copy in the game folder, keeping `.bak` |
| `room_place` | `room place` | put a copy of an actor at a place you give, into a copy |
| `room_grid_read` | `room tiles` | the tile grid of one room layer: its size, its used cells and every cell |
| `room_tile_paint` | `room tile --tile` | paint one cell with one tile, into a copy |
| `room_tile_erase` | `room tile --erase` | take the tile away from one cell, into a copy |
| `seed_pick` | `seed` | the layout a seed text picks, the seed number and the pool |
| `seed_compare` | `seed save` | what a save names, against what the seed picks |
| `index_build` | `index build` | what the game folder holds |
| `areas` | `areas` | the 14 area codes and their colours |
| `table_list` | `table list` | every DataTable in the game folder |
| `table_show` | `table show` | one table, every row and every value |
| `table_set` | `table set` | set one value of one row, in a copy |
| `row_enemy_new` | `table add DT_EnemyParameter` | add an enemy row as a copy of one that is there |
| `row_weapon_new` | `table add Item/DT_WeaponParameter` | add a weapon row as a copy of one that is there |
| `row_ability_new` | `table add Item/DT_SpecialParameter` | add an ability row as a copy of one that is there |
| `music_track_check` | `music check` | measure one music track and say why its audio cannot be replaced |

Paths are full paths. Every edit tool takes an `output` path and writes a new
file; nothing is edited in place. `layout_import` refuses a layout with errors
unless `force` is true, and keeps an existing file at the output path as `.bak`.

## Build a map from nothing

A layout does not have to start from one that ships. `layout_new` writes an empty
project, `layout_add` puts the start room on a cell, and `layout_pair` puts each
later room beside a room that is already there and pairs the two doors in the
same step. That is how an agent builds a map where no door faces nothing:

```
cvr layout new  --name NEW_000.cvr --out NEW_000.json --game "C:/Games/CVR/CVR"
cvr layout add  NEW_000.json --area STR --at 0,0 --width 1 --height 1 --door right:0,0 --out NEW_000.json
cvr layout pair NEW_000.json --room STR_000 --side right --area DAC --width 1 --height 1 --door left:0,0 --door right:0,0 --out NEW_000.json
cvr layout save NEW_000.json --room STR_000 --on --out NEW_000.json
cvr layout validate NEW_000.json --game "C:/Games/CVR/CVR"
cvr layout import   NEW_000.json --out NEW_000.cvr
```

- `layout new` writes no rooms. With `--game` it refuses a name that is already
  in that game's `Maps` folder, so a shipped file is never replaced.
- `layout add` without `--width`, `--height` or `--door` fills the size and the
  doors from the base map, as the page's own add does. Give any of them and the
  room has exactly what you gave.
- `layout pair` reads the room named, finds the first free cell beside it on that
  side, and gives the new room a door facing the room named. Name the outward
  doors yourself to continue a chain; leave them out and the room holds one door
  only, so the map stays clean.
- `layout pair` refuses, using the validator's own rules: a side of the room that
  has no door, a room that is not there, a cell that is already taken, and a door
  that would open into a cell with no room. The refused run writes nothing and
  exits 1.

## Room packages, without Unreal

No Unreal Engine is needed. `room_actors` reads a room, and the three edit tools
write a copy of the package, read it back, and check that the actor list is what
was asked and every other actor is unchanged. They refuse rather than guess when
the package holds a field that cannot be moved safely.

```
cvr room actors --game "C:/Games/CVR/CVR" --room DAC_000
cvr room move --game "C:/Games/CVR/CVR" --room DAC_000 --actor BP_CandleSmall_DarkChapel_C_1 --to 682,0.0075,128 --out "C:/work/DAC_000.umap"
cvr room duplicate --game "C:/Games/CVR/CVR" --room DAC_000 --actor BP_CandleSmall_DarkChapel_C_1 --by 0,0,200 --out "C:/work/DAC_000.copy.umap"
cvr room delete --game "C:/Games/CVR/CVR" --room DAC_000 --actor BP_CandleSmall_DarkChapel_C_2 --out "C:/work/DAC_000.smaller.umap"
cvr room install --game "C:/Games/CVR/CVR" --room DAC_000 --file "C:/work/DAC_000.umap"
```

`room_move`, `room_duplicate` and `room_delete` refuse an `--out` inside the
game's own `Content/Level` folder. Only `room_install` writes there, and it keeps
the package that was there as `.bak`. Every result gives the byte counts, the
sha256 before and after, the runs of bytes that changed, and the checks.

## Seeds

One seed text, one answer: the layout the game would pick from `Maps`, the seed
number, and the index of the one draw. `seed_pick` also returns the pool in the
order the folder reader gave it, which is the order the game uses and is not
sorted. That order is unproven, so another order can pick another file; one game
run with a known seed is the check. `seed_compare` reads a save, reports a layout
name only when it is one of the pool names, and says it compared nothing when it
finds no name.

```
cvr seed "MAP_000.CVR" --game "C:/Games/CVR/CVR"
cvr seed save "MAP_000.CVR" --game "C:/Games/CVR/CVR" --save "C:/…/Data0.sav"
```

## Resources

| URI | What it holds |
| --- | --- |
| `cvr://format` | `docs/FORMATS.md`, the file format and its rules |
| `cvr://areas` | the area codes with colours and shipped counts |
| `cvr://layout` | the last layout a tool touched in this session |
| `cvr://index` | the last content index a tool built |
| `cvr://rooms` | every room of the last layout read: name, area, cell, save flag, details |
| `cvr://tables` | the tables of the last game folder read, and the last table's rows |
| `cvr://save` | the last save read: class, engine, property count, round trip |

## Prompts

- `plan_layout_change` — the steps for a change, from reading the layout to
  showing the diff.
- `audit_layout` — read one layout and report what is wrong, errors first.
- `read_game_data` — read the rooms, the tables and the save through the
  resources, and write nothing.

## Writes

A writing tool needs `confirm: true`. Without it the tool refuses, names the file it
would have written, and leaves nothing behind. A write also lands only inside the
edit folder: `CVR_EDIT_ROOT` when it is set, and the folder the server started in
otherwise. Every write that happens adds one JSON line to `.cvr-audit.jsonl` in that
folder, with the time, the tool, the file, its byte count and its SHA-256. A table
`table_set` that keeps nothing is a dry run and needs no confirm.

## A session that works

```
1. layout_info     path=C:/work/MAP_000.cvr
2. layout_export   path=C:/work/MAP_000.cvr  output=C:/work/MAP_000.json
3. layout_validate path=C:/work/MAP_000.cvr
4. layout_move     path=C:/work/MAP_000.json room=DAC_005 x=24 z=-6 output=C:/work/step1.json
5. layout_validate path=C:/work/step1.json
6. layout_diff     before=C:/work/MAP_000.json after=C:/work/step1.json
7. layout_import   path=C:/work/step1.json output=C:/work/MAP_000.cvr force=false
```

Step 5 is the one to read: a room moved out of the castle leaves its doors
facing no room, which is `DOOR_NO_ROOM`, an error. Fix that before step 7, or
name a different cell.

## Rules for an agent

- Never write into a game's `Maps` folder unless the person names that file.
  Write to a work folder and let them copy it.
- Run `layout_validate` after every edit, and read the findings.
- Do not use `force` to get past an error you do not understand. Say what the
  error is and what would fix it.
- Keep the base map untouched: `layout_export` reads it, nothing writes it.
- Say which file each step wrote, with its full path.

## Tests

`dotnet test tools/Cvr.sln` runs the MCP harness in `tools/Cvr.Mcp.Tests`: a real
MCP client over HTTP and over stdio, every tool called, the resources and
prompts listed, and a ten-step agent run whose file is read back and checked.
