# CVR Modding Toolkit

Tools for making mods for **Castlevania Remembrance**, a UE 5.4 fangame.

One set of tools, three ways in: a browser UI for people, a command line for
scripts, and an MCP server for agents. All of them call the same commands, so
they validate the same way and produce the same files.

The plan is in [docs/ROADMAP.md](docs/ROADMAP.md). The file format is written
down in [docs/FORMATS.md](docs/FORMATS.md).

## What it does today

Read a run layout file, print its rooms, write it back, turn it into a project
you can read and edit as JSON, and check any of it for problems.

```
cvr layout info "C:/Games/CVR/Maps/MAP_000.cvr"
cvr layout write "C:/Games/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.cvr"
cvr layout export "C:/Games/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.json"
cvr layout import "C:/work/MAP_000.json" --out "C:/work/MAP_000.cvr"
cvr layout move "C:/work/MAP_000.json" --room STR_000 --to 0,40 --out "C:/work/MAP_000.json"
cvr layout add "C:/work/MAP_000.json" --area DAC --at 40,40 --out "C:/work/MAP_000.json"
cvr layout validate "C:/Games/CVR/Maps/MAP_000.cvr"
cvr layout validate "C:/work/MAP_000.json" --json
cvr layout validate "C:/Games/CVR/Maps/MAP_000.cvr" --game "C:/Games/CVR"
cvr index build "C:/Games/CVR"
cvr areas
```

```
rooms      : 118
save rooms : 11
areas      : MET 49, UMZ 32, DAC 27, Transition 6, END 3, STR 1
first room : STR_000 at (0, 0)
```

The project file is one readable JSON document: every room with its position and
save flag, plus what the base map knows about it, which is size, doors, music,
time limit and flags. The format is in [docs/FORMATS.md](docs/FORMATS.md).

A round trip through it changes nothing:

```
MAP_000.cvr -> MAP_000.json -> MAP_000.cvr
sha256 8d5edc7ad567129852beb095f745bb485554c8657f2fabe00296bf982d337815 both times
```

`layout write` and `layout import` write the path you name and nothing else, so
they never change a file in a game folder unless you name that file.

## Validate

`layout validate` reads a `.cvr` layout or a project document and reports what is
wrong with it. It changes nothing. Every finding has a code, a level, the room it
is about and, when it came from a file, the byte offset of the room record.

```
file        : C:\Games\CVR\Maps\MAP_001.cvr
kind        : layout
rooms       : 122
errors      : 0
warnings    : 9
result      : 9 warning(s), no errors

warning DOOR_UNMATCHED         DAC_012 offset 227
        the Left door faces Transition.8 at offset 2084, which has no base map
        data, so a door back cannot be checked
```

An error means the game would break or lose a room, so the command exits 1. A
warning means the layout still loads. `--json` prints the same report as one
JSON document.

| Code | Level | Meaning |
| --- | --- | --- |
| `NAME_INVALID` | error | the name is not in the grammar of [docs/FORMATS.md](docs/FORMATS.md) |
| `DUPLICATE_NAME` | error | two rooms with one name, so one replaces the other |
| `DUPLICATE_CELL` | error | two rooms start on the same cell |
| `ROOM_OVERLAP` | error | two room footprints share a cell |
| `DOOR_NO_ROOM` | error | a door opens into a cell where no room is |
| `TOO_MANY_DOORS` | error | more doors than the room perimeter fits |
| `START_ROOM_MISSING` | error | no `STR_000` start room |
| `ROOM_PACKAGE_MISSING` | error | with `--game`: the game folder has no package for the room |
| `EMPTY_LAYOUT` | warning | the layout has no rooms |
| `AREA_RESERVED` | warning | an area code the game ships no rooms for, with the count |
| `AREA_ROOM_COUNT` | warning | the room count for an area differs from the game, with both counts |
| `NO_BASE_DATA` | warning | the base map has no data for the room |
| `DOOR_UNMATCHED` | warning | the room next door has no door back at that place |
| `DOOR_OUTSIDE_ROOM` | warning | a door sits outside the room |
| `TRANSITION_NEIGHBOURS` | warning | a transition room does not join two rooms |
| `SAVE_ROOM_NOT_NORMAL` | warning | the save flag is on a boss or transition room |

On the shipped data `MAP_000` has no findings. `MAP_001` has 9 warnings: three
transition rooms (`Transition.7`, `.8`, `.9`) that the base map has no data for,
and the six rooms with a door facing them. `MAP_Base` has the empty-layout
warning. That is the base map being ahead of the game, reported as warnings with
the counts, not as errors.

## Edit a layout

Four commands change a project document: `layout move`, `layout add`,
`layout remove` and `layout save`. Each one needs `--out`, writes JSON, prints
what changed, and then runs the validator on the result.

```
change     : STR_000 moved from (0, 0) to (0, 40)
rooms      : 118
result     : 2 error(s), 1 warning(s)
note       : the project was written; layout import will refuse it until the errors are fixed, or with --force.
```

`layout import` turns the project back into a `.cvr`. It validates first and
writes nothing when there are errors, unless you add `--force`. When the output
already exists it copies it to `<file>.bak` and prints the hash of that copy, so
you can prove what was there before.

[docs/RUNNING.md](docs/RUNNING.md) walks from the export to a running game: edit,
import, copy the file into `Maps`, start the game, and look at the castle map.

## Content index

`index build` reads a game folder and says what is in it: every level package
under `Content/Level`, the areas and their room counts, data tables, structs and
music. It reads file names only and never opens a package, so it stays fast.

```
game        : C:\Games\CVR
build stamp : 0.5.1.0 (UE 5.4)
packages    : 116
rooms       : 113
areas       : DAC 27, END 3, MET 49, STR 1, Transition 1, UMZ 32
data tables : 25
structs     : 43
music       : 70
rooms with no package : none
packages no room uses : Content/Level/PersistentLevel.umap, Content/Level/Splash.umap, Content/Level/Title/Title.umap
time        : 32 ms (built)
cache       : C:\Users\you\AppData\Local\CvrModdingToolkit\index\content-index-aa7ccc3ffab1e69f.json (16.3 KB)
```

A room package is `Content/Level/<ARE>/<ARE>_<nnn>.umap`. Every transition room
uses the one `Content/Level/Transition/Transition.umap`.

`layout validate --game <folder>` uses the index, so a layout room with no
package in the game folder is an error, `ROOM_PACKAGE_MISSING`.

### The cache

The index is kept at
`%LOCALAPPDATA%\CvrModdingToolkit\index\content-index-<hash>.json`, one file per
game folder, never inside the game folder. A cached index is used only while its
stored fingerprint still matches the folder. The fingerprint covers the file
count, the total size and the newest write time in each indexed folder, plus
`Config/DefaultGame.ini`. Add, remove or replace a package and the next command
builds the index again. `--refresh` builds it now.

Timings on one machine: this project's game folder has 116 packages and takes
32 ms to build, 16 ms from the cache. A folder with 10,000 packages takes 72 to
75 ms, 67 ms from the cache, and a 1.0 MB cache file.

## What it will do

- Move rooms in the castle layout, add and remove them, with undo and a diff
  before a file changes.
- Add sprites, enemies, items, audio and text through the same commands.
- Show all of it in a browser UI, and serve the same commands over MCP.

## How it is put together

```
tools/Cvr.Core        formats, model, validation and commands
tools/Cvr.Cli         `cvr ...` for scripts and agents
tools/Cvr.Core.Tests  unit tests
ui/                   React app, same API (later)
ue/CVRModBridge       Unreal 5.4 editor plugin, for the work only the editor can do
```

The core is C# on .NET 8. The game is a wall of `.uasset` packages, and reading
them outside the editor needs a package library that actually works. `UAssetAPI`
does, and it is C#, so the core is C# too. That one library then carries the CLI,
the server and the MCP host.

The UI is React, TypeScript, Vite, Tailwind and PixiJS. Colours, spacing and type
live in one tokens file, so the look can change without touching components.

## Build and test

```
dotnet build tools/Cvr.sln
dotnet test tools/Cvr.sln
```

## Requirements

- .NET 8 SDK on your `PATH`. If you installed it into your user folder, also set
  `DOTNET_ROOT` to that folder.
- Node 20 or newer, for the UI
- Unreal Engine 5.4.4 and Visual Studio 2022, only for the editor plugin
- Your own copy of Castlevania Remembrance 0.5.1, to test against real data

## Licence

MIT. See [LICENSE](LICENSE).

This repository contains no game content and no Konami assets. You point the
tools at your own copy of the game. Castlevania Remembrance is the work of
Lakifume and the people credited in its own repository; this toolkit is a
separate, unofficial project.

The map format and its editing rules were worked out in the [CVR Map
Builder](https://github.com/Lakifume/CVR-Map-Builder), which is also MIT. Its
data files are used here, with the notice in [tools/data/NOTICE.md](tools/data/NOTICE.md).
