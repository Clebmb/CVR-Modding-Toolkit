# CVR Modding Toolkit

Tools for making mods for **Castlevania Remembrance**, a UE 5.4 fangame.

The game it mods: [Castlevania Remembrance](https://github.com/Lakifume/CVR), a roguelike DSVania fangame built from the ground up.

One set of tools, three ways in: a browser UI for people, a command line for
scripts, and an MCP server for agents. All of them call the same commands, so
they validate the same way and produce the same files.

The plan is in [docs/ROADMAP.md](docs/ROADMAP.md): part one is built, and part two
lists the next tools, phases 29 to 67. The file format is written down in [docs/FORMATS.md](docs/FORMATS.md), and
C# mods that react to the game are in [docs/HOOKS.md](docs/HOOKS.md).

**No Unreal Engine install is needed.** The toolkit reads and writes layouts and
room packages in C# with `UAssetAPI`. An Unreal editor and the optional plugin in
`Plugins/CvrModding` are only better for four things: seeing a room in the engine
viewport while you move an actor, changing an engine-only default the toolkit
refuses to guess at, cooking a package for a build, and opening a blueprint. The
plugin is not compiled and nothing waits for it. See
[docs/PLUGIN.md](docs/PLUGIN.md).

## Run it

You need the .NET 8 SDK on your `PATH`. Clone the repo, build it once, then
start the page against your own copy of the game:

```
git clone https://github.com/Clebmb/CVR-Modding-Toolkit
cd CVR-Modding-Toolkit
dotnet build tools/Cvr.sln
tools/Cvr.Cli/bin/Debug/net8.0/cvr serve --game "C:/Games/CVR/CVR"
```

Then open **http://127.0.0.1:1747/** in a browser. The server binds to
`127.0.0.1` only, so nothing on your network can reach it. Add
`tools/Cvr.Cli/bin/Debug/net8.0` to your `PATH` if you want to type `cvr` on its
own. `--port` changes the port, `--no-open` does not open a browser for you, and
`--game` can be left off: the page has a box for the game folder, with
**Known folders** beside it.

The page is already built into the CLI in `ui/dist`, so `npm` is not needed to
run the toolkit. You need Node 20 and `npm` only to change the page:

```
cd ui
npm install
npm run build                     # writes ui/dist, which the next dotnet build copies
```

## What it does today

Read a run layout file, print its rooms, write it back, turn it into a project
you can read and edit as JSON, check any of it for problems, edit it in a
browser, and give an agent the same commands over MCP. Make a map from nothing.
Read the actors in a room package, and move, copy or delete one in a copy of the
package, without the editor. Read the game's own tables, with a sheet for rooms
and one for enemies, and set a value in a copy that is read back before the page
says it worked. Load a C# mod and fire the five game events through
it, so a mod can change damage, a pickup, a door, a chest or a death.

The game folder in these examples is the **shipped build**, `C:\Games\CVR\CVR`: the
folder that holds `Maps` and `Content`, beside `Castlevania Remembrance.exe`. That
is the folder the game reads when it runs. The **source project**,
`C:\Users\User\Documents\CVR`, is what the editor saves; the page lists both
under **Known folders**. [RUNNING.md](docs/RUNNING.md) section 0 says more.

```
cvr layout info "C:/Games/CVR/CVR/Maps/MAP_000.cvr"
cvr layout write "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.cvr"
cvr layout export "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.json"
cvr layout import "C:/work/MAP_000.json" --out "C:/work/MAP_000.cvr"
cvr layout set "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --room DAC_000 --x 5 --z 5 --out "C:/work/MAP_000.cvr"
cvr layout move "C:/work/MAP_000.json" --room STR_000 --to 0,40 --out "C:/work/MAP_000.json"
cvr layout add "C:/work/MAP_000.json" --area DAC --at 40,40 --out "C:/work/MAP_000.json"
cvr room actors --game "C:/Games/CVR/CVR" --room DAC_000
cvr table list --game "C:/Games/CVR/CVR"
cvr table show --game "C:/Games/CVR/CVR" --table DT_RoomParameter --row DAC_000
cvr table set --game "C:/Games/CVR/CVR" --table DT_RoomParameter --row DAC_000 --field RoomWidth --value 3 --out "C:/work/DT_RoomParameter.uasset"
cvr room move --game "C:/Games/CVR/CVR" --room DAC_000 --actor BP_CandleSmall_DarkChapel_C_1 --to 682,0.0075,128 --out "C:/work/DAC_000.umap"
cvr seed "MAP_000.CVR" --game "C:/Games/CVR/CVR"
cvr layout duplicate "C:/work/MAP_000.json" --room DAC_005 --out "C:/work/MAP_000.json"
cvr layout diff "C:/work/MAP_000.json" "C:/work/MAP_001.json"
cvr layout validate "C:/Games/CVR/CVR/Maps/MAP_000.cvr"
cvr layout validate "C:/work/MAP_000.json" --json
cvr layout validate "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --game "C:/Games/CVR/CVR"
cvr index build "C:/Games/CVR/CVR"
cvr room actors "C:/Games/CVR/CVR" --room DAC_000
cvr room check "C:/Games/CVR/CVR" --room DAC_000
cvr install "C:/work/MAP_000.cvr" --game "C:/Games/CVR/CVR" --as MAP_000.cvr
cvr areas
cvr mcp                     # the same commands, for an agent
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

Five commands change a project document: `layout move`, `layout add`, `layout
remove`, `layout save` and `layout duplicate`. Each one needs `--out`, writes
JSON, prints what changed, and then runs the validator on the result.

## What a seed picks

`cvr seed <text> --game <folder>` shows what the game's randomizer would do with
one seed text: the seed number, the one draw's index, the layout file it would
pick, and the pool of files in `Maps` in the order the folder reader gave them.
The game does not sort that pool, and the order is unproven against a game run,
so another order can pick another file. `cvr seed save <text> --save Data0.sav`
reads a save, names the layout only when the name is one of the pool names, and
says plainly when it found no name instead of guessing.

## Make a map from nothing

A map does not have to start from one that ships. `layout new` writes an empty
project with a file name; with `--game` it refuses a name that is already in that
game's `Maps` folder. Then `layout add` places the first room (the validator
needs `STR_000`) and `layout pair` puts each later room beside a room that is
there, pairing the two doors in the same step:

```
cvr layout new  --name NEW_000.cvr --out NEW_000.json --game "C:/Games/CVR/CVR"
cvr layout add  NEW_000.json --area STR --at 0,0 --door right:0,0 --out NEW_000.json
cvr layout pair NEW_000.json --room STR_000 --side right --area DAC --door left:0,0 --door up:0,0 --out NEW_000.json
cvr layout save NEW_000.json --room STR_000 --on --out NEW_000.json
```

A room given a size or a door has exactly those; without them the base map fills
in what it knows. `layout pair` refuses a side with no door, a room that is not
there and a cell that is taken, and it never leaves a door that faces nothing.
Proven end to end: 3 DAC rooms, 2 MET rooms and 1 save room, chained from nothing,
validate clean (0 errors, 0 warnings), import to a **108-byte** `.cvr`, and the
install path puts it in a copy of the game folder with 6 rooms and 1 save room.

`layout duplicate` copies a room into the next free name of its area, on the
first free cell beside it. The new name takes its base map details when the game
knows that room, so a copy of `DAC_005` is `DAC_027`, one cell away.

`layout diff` compares two files, a `.cvr` or a project, and lists the rooms
that were added, removed, moved or changed, then the counts:

```
before     : C:\work\MAP_000.json
after      : C:\work\MAP_000.moved.json
rooms      : 118 -> 118
result     : 1 moved

moved     DAC_005 moved from (-16, 1) to (24, -6)
```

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

## Rooms

A room is a package in `Content/Level/<area>/<area>_<nnn>.umap`. Two commands
read one and change nothing:

```
cvr room actors "C:/Games/CVR/CVR" --room DAC_000
cvr room check "C:/Games/CVR/CVR" --room DAC_000
```

`room props` lists every property of one actor with the name the game has and a
plain label beside it, and `room set` writes one value into a copy and reads it
back. A chest's `EventFlag` shows as "Chest event flag"; an enemy placeholder's
`DefaultSpawn` and `DefaultWeight` are how it becomes a real enemy. A value this
build does not understand is listed and marked read only, so nothing is written
blind.

```
cvr room props --game "C:/Users/User/Documents/CVR" --room DAC_000 --actor BP_ItemChest_C_1
cvr room set   --game "C:/Users/User/Documents/CVR" --room DAC_000 --actor BP_EnemyPlaceholder_C_6 \
               --name DefaultWeight --value 3 --out "C:/work/DAC_000.umap"
```

A click can put a thing in a room. Pick an actor, press **Place a copy**, then
click a room: the copy lands at that point, with its class and every part the
original owns. **Move the picked one** does the same for the actor itself. In the
CLI it is one command:

```
cvr room place --game "C:/Users/User/Documents/CVR" --room DAC_000 \
  --actor BP_ItemChest_C_1 --at 512,0,2048 --out "C:/work/DAC_000.umap"
```

A copy of `BP_ItemChest_C_1` at `(512, 0, 2048)` took `DAC_000` from 16 actors to
17 and from 68,461 to 71,257 bytes, with the other 15 actors unchanged. Another
room gets a copy only when it already holds one of that class; the page says so
when it does not.

The loose room packages are in the **source project**; the shipped build keeps its
maps inside `Content\Paks`, so read and write a room there. `DAC_000` has 16
actors; the chest holds 23 properties and 11 of them can be changed.

`room actors` lists every object in the package that has a root component, with
its class, its name and its place. `room check` writes a copy to the temp folder,
compares it byte for byte with the package and reads the copy again, so it says
whether a write would lose anything. On `DAC_000` the answer is 16 actors and the
same 68,461 bytes.

```
room       : DAC_000
file       : C:/Games/CVR/CVR\Content\Level\DAC\DAC_000.umap
bytes      : 68461
actors     : 16
read       : 244 ms
  BP_CandleLarge_DAC BP_CandleLarge_DarkChapel_C_1 at (192, 0.01, 1024)
  ...
  BP_SaveStation BP_SaveStation_C_1 at (1088, 0, 128)
kinds      : BP_CandleSmall_DAC 4, BP_EnemyPlaceholder 3, BP_RoomLayer 3, ...
```

```
room       : DAC_000
copy       : C:\Users\...\cvr-room-check\DAC_000.umap
same bytes : yes
same actors: yes (16)
time       : read 213 ms, write 40 ms
```

Why it reads with `UAssetAPI` and writes with the editor is in
[docs/DECISIONS.md](docs/DECISIONS.md).

## Install a layout into the game

`cvr install` puts a `.cvr` into the game's `Maps` folder and keeps the file that
was there as `.bak`. It refuses a folder that is not a game, and it refuses a
name that is a path or does not end in `.cvr`.

```
cvr install "C:/work/MAP_000.cvr" --game "C:/Games/CVR/CVR" --as MAP_000.cvr
```

```
game       : C:/Games/CVR/CVR
maps       : C:/Games/CVR/CVR/Maps
file       : MAP_000.cvr
bytes      : 2040
sha256     : 8d5edc7a…
rooms      : 118
result     : MAP_000.cvr is in the game folder with 118 rooms; the file that was there is kept as MAP_000.cvr.bak.
replaced   : C:/Games/CVR/CVR/Maps/MAP_000.cvr (2040 bytes, sha256 8d5edc7a…)
kept       : C:/Games/CVR/CVR/Maps/MAP_000.cvr.bak (2040 bytes, sha256 6ad693ce…)

the Maps folder now:
  MAP_000.cvr            2040 bytes
```

`--dry-run` says what it would do and writes nothing. `--json` prints the report
as one document. A file with the same bytes is left alone: the report says it is
already there.

## Mods

A mod is a folder with a `mod.json` and the files it installs. `cvr mod pack`
turns it into one `.cvrmod` archive and writes the size and sha256 of every file
into the manifest. `cvr mod verify` reads the archive again and names a file
whose bytes changed. `cvr mod install` checks the archive first, then puts each
file in place, keeps what was there as `.bak`, and writes a record under
`Mods/<name>/mod.json`. `cvr mod list` shows what is installed in load order, and
`cvr mod uninstall` puts the old files back.

```
cvr mod pack "C:/work/my-mod" --out "C:/work/my-mod.cvrmod"
cvr mod verify "C:/work/my-mod.cvrmod"
cvr mod install "C:/work/my-mod.cvrmod" --game "C:/Games/CVR/CVR"
cvr mod list --game "C:/Games/CVR/CVR"
cvr mod uninstall my-mod --game "C:/Games/CVR/CVR"
```

```
{
  "name": "my-mod",
  "version": "1.0.0",
  "author": "you",
  "description": "one extra layout",
  "loadOrder": 1,
  "files": [ { "path": "Maps/MY_000.cvr" } ]
}
```

The page has the same four actions in its **Mods** panel: pack, verify, install
and remove, with a confirmation before anything goes into a game folder, and it
names the folder it writes into.

This build installs layout mods only: a `.cvr` under `Maps/`, which the game
reads with no change of its own. A path outside `Maps/`, a path with `..`, and a
file that is not a layout are refused, and the reason is printed. Rooms, sprites,
items, audio and text wait for the loader (phase 17 in the roadmap).

## Pictures of the page

`docs/shots/` holds ten headless screenshots: the tab bar, the three shelves, the
property panel, the drop table, a placed copy, the changes view, the seeds view
and the mods list with its undo. `npm run shots`, in `ui/`, takes them again with
Playwright's own Chromium and the source project, so no game folder is written to.
Plain Edge is never opened.

## Your own tabs

The page keeps one tab for the map editor and adds three for your own content:
**Packs**, **Textures** and **Scripts**. Each lists what is on its shelf, takes a
file or a folder, opens one to show its files, and removes one. A remove keeps a
copy in a `.removed` folder inside the shelf.

```
cvr content add    --kind textures "C:/work/tile.png"
cvr content list   --kind packs
cvr content inspect --kind packs my-pack
cvr content remove --kind packs my-pack
```

```
shelf      : packs
folder     : ...\content\packs
items      : 1 (2 file(s), 43565 bytes)
  pack-demo                      2 file(s)     43565 bytes  pack Cozy Demo 1.0.0
```

The shelves live under the toolkit's own folder (`%LOCALAPPDATA%\CvrModdingToolkit\content`,
or `--root`), never in the game folder. A png shows its own width and height, read
from the file header. There is no picture preview yet, and a pack on a shelf is not
installed into the game by itself.

## Seeds

In the **Seeds** tab: type a seed text, press **Pick**, press **Open that map** to
see it, and **Keep this one** to save it. The same answers come from
`POST /api/seed`, `POST /api/seed/keep`, `GET /api/seeds` and
`POST /api/seed/forget`.

A kept seed remembers the layout it picked and whether the pool order was proven.
It is not proven: the pool is in the order the folder reader returns, and one game
run with a known seed is needed. The page says that in words at the top of the
**Seeds** tab, and every kept seed says `order unproven` beside it.

## Undo an install

A mod can come as a folder or as a `.cvrmod`. A folder is packed first, so it is
checked the same way an archive is. The install keeps what was there as `.bak` and
says how many files and bytes it changed.

```
cvr mod install C:/work/my-mod --game "C:/Games/CVR/CVR"
cvr mod undo my-mod --game "C:/Games/CVR/CVR"
```

```
installed box 1.0.0: 1 file(s) written, 500 bytes. The same file(s) held 100 bytes before.
undid box: 1 file(s) put back, 0 taken away. 1 file(s), 500 bytes before; 1 file(s), 100 bytes after.
```

An undo goes back to the file the game shipped with. A game file keeps one `.bak`,
and a second install does not replace it, so the undo is the safe one: it always
puts the game's own file back.

## Drops

What a thing drops is a row in a data table. A row is an item, and a column keeps
a build suffix in the package, so `DropRatio_3_D48368B5…` is shown as `DropRatio`.

```
cvr drop list --game "C:/Users/User/Documents/CVR" --table enemy
cvr drop set  --game "C:/Users/User/Documents/CVR" --table enemy \
              --row Potion --field DropRatio --value 30 --out "C:/work/DT_EnemyDropParameter.uasset"
```

```
table      : Enemy drops (enemy)
file       : ...\Content\DataTable\DT_EnemyDropParameter.uasset
row struct : SEnemyDropParameter
rows       : 13
writable   : 10 value(s)
  Potion         DropRatio 27
  PotionBig      DropRatio 9
  ...
```

Setting `Potion.DropRatio` to 30 wrote a 3,000-byte copy with 13 rows before and
after, and every other row read back the same. The other two tables are
`--table candle` (11 rows: `HeartSmall`, `StrUpLarge`, … with `EffectValue`,
`TimeLimit` and a read-only `Sprite`) and `--table candle-group` (6 groups).

Two things a drop does not have yet: no table links an enemy to a drop row, so the
room view draws no marker on a dropper, and a drop copy is not installed into the
game, because only `.cvr` layouts have an install path. The page's **Drops** panel
lists all three tables and sets a value the same way.

## Hooks for C# mods

A mod does not have to be a file. A C# mod can look at five things the game is
about to do and change the outcome where that is safe: damage, an item pickup, a
door, a chest, and an enemy death.

```
cvr hook list examples/hooks/example-mod
cvr hook test examples/hooks/example-mod
cvr hook fire examples/hooks/example-mod --event damage --room DAC_000 --amount 10
```

```
folder     : ...\examples\hooks\example-mod
mods       : 1, 5 handler(s)

event      : damage
call       : DAC_000 BP_EnemyPlaceholder_C_1
result     : allowed, changed
  hook     : example-hooks: amount 10 -> 5, example: damage halved

summary    : 5 event(s) fired, 4 changed, 0 error(s)
```

The mod is a folder with a `mod.json` and one DLL that holds a class implementing
`ICvrMod`. `examples/hooks/example-mod` is the one example: it halved the damage,
paid one more `Potion`, gave 3 `Gold` from every chest, shut one door in one test
room, and counted a kill without changing it. A hook that throws loses only its
own change, and the report names the error.

Read [docs/HOOKS.md](docs/HOOKS.md) for the five events, the interface and the
rules. The game does not call the host yet: the loader in
[docs/LOADER.md](docs/LOADER.md) is the game-side half, so a hook is proved in the
toolkit and not in a run.

## The Unreal Editor plugin

`Plugins/CvrModding/` holds an editor plugin: a **CVR Modding** entry in the Window
menu opens a panel that lists layouts and rooms, opens a room package, lists and
moves actors in one undo step, saves a package and says whether the bytes changed,
and mounts a mod folder. Each action is also a Blueprint function.

The plugin is source, and **it is not compiled yet**: there is no Unreal Engine on
the machine that wrote it. [PLUGIN.md](docs/PLUGIN.md) has the build steps and the
one proof for each function. [LOADER.md](docs/LOADER.md) is the decision about what
the game must add before a mod can hold more than a layout.

## The browser UI

`cvr serve` starts a local server with the page built in. The page works on the
real game folder: it lists layouts, draws the castle, edits rooms and writes a
`.cvr`. It binds to `127.0.0.1` only, so nothing on your network can reach it.

```
cvr serve --game "C:/Games/CVR/CVR"
```

Then open **http://127.0.0.1:1747/** in a browser. The command prints both the
page and the API address, and opens the page for you. `--port` changes the port,
`--no-open` does not start a browser, `--ui` serves your own `ui/dist` folder
while you work on the page, and `--state` moves the workspace file, the imports
and the index cache to the folder you name.

What the page does:

- **Layouts** – every `.cvr` in the game folder's `Maps`, with the validator's
error and warning counts before you open it.
- **Map** – all rooms drawn to scale in their area colours (MET, UMZ, DAC,
Transition, END, STR), with names, save marks and dashed red outlines on the
rooms that have errors. Drag to pan, use the buttons or the wheel to zoom.
- **Room** – click a room to see its cell, size, music, time limit, flags and save
  state. Move it, duplicate it, set or clear the save flag, or remove it.
- **Undo and redo** – the arrows at the top right of the map, or `Ctrl+Z` and
  `Ctrl+Y`, take back and put back every change, a hundred deep. `Ctrl+D`
duplicates, `Delete` removes, the arrow keys move the selected room by one cell
  (`Shift` makes it ten), and `Escape` clears the selection.
- **Compare with disk** – lists every room that differs from the file on disk:
  added, removed, moved or changed. Press it after an edit to see exactly what
  you changed, and click a row to select that room.
- **Add a room** – pick an area, a cell and a size; the name is the area code and
the next free number, as the Map Builder does it.
- **Findings** – the validator report for the open layout, each finding with its
room, so a click selects that room.
- **Room view** – two switches on the map, **Actors** and **Room art**, both off
  at first. **Actors** draws a small dot for every actor in each room in view, at
  its own x and z, and its class, name and place on hover; a class the build
  cannot place is still drawn, marked as unknown. When an actor class keeps a real
  PNG, the sprite itself draws at the actor, and the panel shows that image and
  its size. **Room art** asks for the room's
  background and foreground layers and reports each one: the size it would draw,
  or the reason it cannot. Nothing is guessed. The rooms in view are read once
  each and kept in a cache on the server, which reports how long the first read
  took and how much it holds.
- **Tabs** – **Map editor** holds the map, **Packs**, **Textures** and **Scripts**
  are shelves for your own work, **Changes** puts the edited layout beside its
  file with a revert for each room, and **Seeds** picks a seed, shows the map it
  makes and keeps the good ones.
- **Mods** – lists what is installed, with **Undo** beside **Remove**; the undo
  shows the file count and bytes before and after.
- **Drops** – reads the three drop tables and lists one row per item, with the
  value this build may write and a **Set** button. It names what it cannot do: no
  marker, no install, no chance rule.
- **Room package** – for the selected room, **List actors** shows every actor
  with its class and place, and **Check write** says whether a written copy is the
  same bytes. Pick an actor and press **Properties** to see every property it
  holds: the game's name, a plain label beside it, the value, and a **Set** button
  on the ones this build can write. A set writes a copy in the toolkit's edits
  folder and marks the row "in the copy"; **Install** puts that copy in the game
  folder. It only ever writes a copy, never the room.
- **Import and storage** – says whether this open read the layout or the saved
  copy, and why, in one line. The copy is used when it is the cheaper side or when
  the layout is 64 KB or more.
- **Install in the game** – writes the open layout and puts it in the game's
  `Maps` folder under the name you see in **File name in Maps**. Nothing goes
  there until you press the button. It lists every file it added, replaced or
  kept, then the steps to see the change in the game.
- **Write the layout** – writes the path you name and nothing else. It refuses a
layout with errors unless you tick the box, and keeps an existing file at that
path as `.bak`, printing the size and sha256.
- **A move is refused when the cell is taken** – the page says which room is
there, in the footer, and changes nothing. This is why a layout never ends up
with two rooms on one cell from the page.

The page writes into the game's `Maps` folder only from **Install in the game**,
when you press the button and name the file. **Write the layout** still writes
only the path you type, so point it at a folder outside the game, or name a file
there yourself.

### Agents

`cvr mcp` serves the same commands over the Model Context Protocol, so an agent
can do what the page does with no editor open. Without a flag it talks JSON-RPC
on standard input and output; `cvr mcp --http` listens on
`http://127.0.0.1:1748/mcp`.

It has 29 tools (`layout_info`, `layout_validate`, `layout_export`,
`layout_import`, `layout_move`, `layout_add`, `layout_new`, `layout_pair`,
`layout_duplicate`, `layout_remove`, `layout_save`, `layout_diff`,
`layout_install`, `pak_list`, `pak_install`, `pak_remove`, `room_actors`,
`room_move`, `room_duplicate`, `room_delete`, `room_install`, `seed_pick`,
`seed_compare`, `index_build`, `areas`, `table_list`, `table_show`, `table_set`,
`save_read`), seven resources (`cvr://format`, `cvr://areas`, `cvr://layout`,
`cvr://index`, `cvr://rooms`, `cvr://tables`, `cvr://save`) and three prompts
(`plan_layout_change`, `audit_layout`, `read_game_data`). Each tool has one CLI
command behind it, and none is implemented twice.

A write needs `confirm: true`, lands only inside the edit folder (`CVR_EDIT_ROOT`,
or the folder the server started in), and adds a line to `.cvr-audit.jsonl` with the
tool, the file, its size and its hash.

The full guide, with a working session and the rules for an agent, is in
[docs/AGENTS.md](docs/AGENTS.md).

### The API under the page

The page is a client of the same core commands as the CLI: one core, two ways in.

| Method | Path | What it does |
| --- | --- | --- |
| GET | `/api/health` | name, version and port |
| GET | `/api/state` | game folder, index, layouts, the open layout with rooms and findings |
| GET | `/api/areas` | the area codes and their colours |
| GET | `/api/index` | the content index |
| GET | `/api/maps` | the layouts in `Maps` |
| POST | `/api/game` | `{ folder }` connects a game folder |
| POST | `/api/open` | `{ name }` opens a layout |
| POST | `/api/move` | `{ room, x, z }` |
| POST | `/api/add` | `{ area, x, z, size? }` |
| POST | `/api/remove` | `{ room }` |
| POST | `/api/duplicate` | `{ room }` copies the room beside itself |
| POST | `/api/undo` | takes the last change back |
| POST | `/api/redo` | puts the last undone change back |
| POST | `/api/diff` | `{ path? }` compares with a file, by default the open one |
| POST | `/api/save` | `{ room, save }` sets the save flag |
| POST | `/api/revert` | reads the open layout from disk again |
| POST | `/api/reimport` | reads the layout again and saves a new import |
| POST | `/api/write` | `{ path, force }` writes the layout |
| GET | `/api/events` | server-sent events: `layout-changed` after every change |
| GET | `/api/openapi.json` | the same list as an OpenAPI 3.1 document |

Errors have one shape, with the request id from the `X-Request-Id` header:

```json
{ "error": { "code": "layout_has_errors", "message": "the layout has 4 error(s); tick force to write it anyway.", "requestId": "5f0c1a2e" } }
```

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

## What survives a reload

Everything the page needs is on disk, in the toolkit's own folder. Nothing of it
goes into the game.

| What | Where | Size, on the 118-room layout |
| --- | --- | --- |
| game folder, open layout, edits in progress, seed text | `%LOCALAPPDATA%\CvrModdingToolkit\workspace.json` | 92 KB |
| one saved import per layout: the stamp and the project document | `%LOCALAPPDATA%\CvrModdingToolkit\imports\<folder hash>\<layout>.json` | 61 KB |
| content index (already there since phase 4) | `%LOCALAPPDATA%\CvrModdingToolkit\index\content-index-<hash>.json` | 16 KB |
| selected room and write path | page storage, key `cvr.page.v1` | under 1 KB |
| undo history, plugin and tool state | **not kept** | — |

The page says the last line itself, in the Import and storage section, so nothing
is lost without a word. `cvr serve --state <folder>` moves all three files.

### Import once

The first open reads the `.cvr`, converts it, and saves a copy with a stamp: the
source path, its size, its sha256, the toolkit version and the time. The next
open of that layout reads the copy. When the source bytes or the toolkit version
change, the page shows the reason in red and offers **Import again**, which is
the only way the saved copy is replaced.

Measured on this machine, on the 118-room fixture: a cached open takes 24 to 30
ms and a fresh import 22 to 35 ms. The saved copy is **not** faster here, because
the project document is 61 KB while the layout is 2 KB. The copy pays off only
when conversion is the expensive part, which a large mod may make true; that is
not measured yet, and the roadmap records it.

## Seeds

The game never asks for a number. `BP_RandoManager` makes every seed from text
with MD5, so a seed is a piece of text, and the same text always gives the same
run. The rule, read from the blueprint's bytecode:

- **A seed is a hash.** `FL_Global.HashStringForMd5` takes the first four bytes
  of `MD5(utf8(text))`, big-endian, as a signed 32-bit number.
- **Two streams.** `GlobalStream` is seeded from the layout file name the save
  holds. `RoomStream` is seeded from the same file name with the name of the
  room being loaded joined on the end, with no space.
- **One draw fixes the layout.** `RandomizeRooms` fills the pool from the maps
  folder, seeds the stream, and makes one `Array_RandomFromStream` call. That
  call is the engine's "Random Array Item from Stream": one index in
  `[0, count - 1]`. The stream is reset after it, so later steps cannot move it.

The toolkit has that rule as `Cvr.Core.Seeding`, in the core, with no editor and
no game running. The project document can carry the seed text as `seed`.

**Not yet proved against the game.** Two things are read but not measured: the
order of the pool (the game uses the order its file search returns, and the
toolkit does not sort either) and the exact text the save holds for the file
name. One recorded run of the game with its layout file and folder listing would
settle both. Phase 19 of the roadmap records this limit.

## What it will do

- A confirmation before a file changes, and a guard for unsaved edits.
- Add sprites, enemies, items, audio and text through the same commands.
- A validation, diff and content browser view in the page, and the editor plugin
  for the work only Unreal can do.

## How it is put together

```
tools/Cvr.Core        formats, model, validation and commands
tools/Cvr.Cli         `cvr ...` for scripts and agents
tools/Cvr.Server      the local HTTP API `cvr serve` runs
tools/Cvr.Mcp         the MCP server `cvr mcp` runs, stdio and HTTP
ui/                   React app over that API; ui/dist is built into the CLI
ui/e2e                Playwright page tests, on a test game folder
tools/Cvr.Core.Tests  unit tests
tools/Cvr.Server.Tests HTTP contract tests
Plugins/CvrModding    Unreal 5.4 editor plugin (source only), for the work only the editor can do
```

The core is C# on .NET 8. The game is a wall of `.uasset` packages, and reading
them outside the editor needs a package library that actually works. `UAssetAPI`
does, and it is C#, so the core is C# too. That one library then carries the CLI,
the server and the MCP host.

The UI is React, TypeScript and Vite, drawn with plain SVG and CSS. Colours,
spacing and type live in `ui/src/styles/tokens.css`, and every component rule is
in `ui/src/styles/app.css`, so the look can change in one place. No component
contains a hex colour.

## Build and test

```
dotnet build tools/Cvr.sln
dotnet test tools/Cvr.sln          # 342 tests: core, the API and MCP

cd ui
npm install
npm run build                     # typecheck and build the page
npm test                          # 23 unit tests: map maths and shortcuts
npm run test:e2e                  # 7 page tests in Edge, on a test game folder
```

The 342 are 276 in `Cvr.Core.Tests`, 55 HTTP contract tests in `Cvr.Server.Tests`
and 11 MCP harness tests in `Cvr.Mcp.Tests`. The HTTP tests cover the import stamp
and the workspace that brings a session back after a restart. The MCP ones start a real client
over HTTP and over stdio, call every tool, read the resources and run a ten-step
agent script whose written file is read back.

`npm run test:e2e` starts the built `cvr.exe` on port 1749 with a game folder made
from the repo's own fixture, opens the page in the Edge on the machine, and
deletes the folder afterwards. It never reads or writes your own game folder.
Set `CVR_EXE` to test a different build of the CLI.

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
