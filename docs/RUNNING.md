# Running a layout mod

How to change a layout and see it in the game, and how one sitting at the game
answers every question the toolkit still has about it.

No Unreal Engine install is needed for any step here. The toolkit reads and
writes layouts and room packages in C#. An Unreal editor (and the optional plugin
in `Plugins/CvrModding`) only helps with four things: a room seen in the engine
viewport while an actor moves, an engine-only default the toolkit refuses to
guess at, cooking a package for a build, and opening a blueprint.

The toolkit writes into the game's `Maps` folder only when you press a button
and name the file. A file that is there is kept as `.bak`, and the page lists
every file the install added, replaced or kept.

## 0. Two folders, and which one is the game

This machine has two copies of the game's content, and they have different jobs.

| Folder | What it is | What it holds |
| --- | --- | --- |
| `C:\Games\CVR\CVR` | **The shipped build.** The game you play. | `Castlevania Remembrance.exe` in `..`, `CVR-Win64-Shipping.exe` in `Binaries\Win64`, `Content\Paks\CVR-Windows.ucas`, and `Maps` with `MAP_000.cvr`, `MAP_001.cvr`, `MAP_Base.cvr`. |
| `C:\Users\User\Documents\CVR` | **The source project.** What the editor saves, and where the toolkit's documents live. | `CVR.uproject`, `Content\Level` with the room maps, `Maps` with the same three files. |

The shipped build keeps its `Maps` beside the executable, so a playtest most
likely reads `C:\Games\CVR\CVR\Maps`, not the source project's `Maps`. A file in
the source project changes what the editor sees, not what the game plays. Part 1
of section 6 checks this with one install.

So: **install into the shipped build, and play there.** Point the toolkit at
`C:\Games\CVR\CVR`. The page lists both folders under **Known folders** at the
top, with the name of each, so no one has to remember a path. Both folders hold
the same three layouts, so an install into the shipped build is easy to see.

Both folders hold the same three layouts with the same bytes today
(`MAP_000.cvr` is sha256 `8d5edc7a…`, 2040 bytes). They differ only in date, so a
change made in one never appears in the other on its own.

## 1. Keep the originals

Copy your game's `Maps` folder somewhere safe before the first change. The
toolkit also keeps `<file>.bak` next to a file it is about to overwrite, so a
second write leaves you a copy of the first.

## 2. Turn the layout into a project you can edit

```
cvr layout export "C:/Games/CVR/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.json"
```

You get 118 rooms, 11 of them save rooms, in one readable JSON document.

## 3. Edit it

Move a room, add one, drop one, set or clear a save flag. Every command needs
`--out`, and it reads and writes JSON, never a `.cvr`:

```
cvr layout move   "C:/work/MAP_000.json" --room STR_000 --to 0,40   --out "C:/work/MAP_000.json"
cvr layout add    "C:/work/MAP_000.json" --area DAC --at 40,40      --out "C:/work/MAP_000.json"
cvr layout remove "C:/work/MAP_000.json" --room DAC_026             --out "C:/work/MAP_000.json"
cvr layout save   "C:/work/MAP_000.json" --room DAC_005 --on        --out "C:/work/MAP_000.json"
```

A map can also start from nothing. `layout new` writes an empty project and
refuses a file name that is already in the game's `Maps` folder; `layout pair`
puts a room beside one that is there and pairs their doors in one step:

```
cvr layout new  --name NEW_000.cvr --out "C:/work/NEW_000.json" --game "C:/Games/CVR/CVR"
cvr layout add  "C:/work/NEW_000.json" --area STR --at 0,0 --door right:0,0 --out "C:/work/NEW_000.json"
cvr layout pair "C:/work/NEW_000.json" --room STR_000 --side right --area DAC --door left:0,0 --door right:0,0 --out "C:/work/NEW_000.json"
```

`--width`, `--height` and `--door side:x,z` work on `layout add` too; leave them
out and the base map fills in the size and the doors it knows.

Each command prints what changed and then runs the validator on the result. A
move that leaves the castle inconsistent gives errors: a door with no room
behind it, rooms on top of each other. The project is still written, so you can
fix it.

## 4. Write the layout file

```
cvr layout import "C:/work/MAP_000.json" --out "C:/work/MAP_000.cvr"
```

`import` validates first. It writes nothing and exits 1 when the project has
errors, unless you add `--force`. When the output file already exists it copies
it to `<file>.bak` and prints the hash of that copy, so you can prove what was
there.

## 5. Put it in the game

### The page, with one button

Start the page:

```
cvr serve --game "C:/Games/CVR/CVR"
```

Open **http://127.0.0.1:1747/**, open `MAP_000.cvr`, and edit a room: move
`STR_000` to a free cell, or move `DAC_005` one cell. Then:

1. Find the **Install in the game** panel, under **Write the layout**.
2. Look at the name in **File name in Maps**. It is the open layout's file name,
   `MAP_000.cvr`. Type another name if you want a new file instead of a
   replacement.
3. Press **Write and install MAP_000.cvr**. If the layout has errors, the page
   asks first: tick **Install even when the layout has errors**.
4. Read the panel under the button. It lists what changed in the game folder:
   `replaced MAP_000.cvr`, `kept MAP_000.cvr.bak`, with the size and the hash of
   each.
5. Start the game and use **To see it in the game**, the steps under the list.

The install writes the open layout, so you do not need `layout import` first.

### The command line

```
cvr install "C:/work/MAP_000.cvr" --game "C:/Games/CVR/CVR" --as MAP_000.cvr
cvr install "C:/work/MAP_000.cvr" --game "C:/Games/CVR/CVR" --as MAP_000.cvr --dry-run
```

`install` checks that the folder is a game (it has `Maps`, and `Content`,
`CVR.uproject` or an `.exe`), checks that the name ends in `.cvr` and is a file
name and not a path, then writes the file and keeps the old one as `.bak`.
`--dry-run` says what it would do and writes nothing. `--json` prints the same
report as one document. The report lists every file it added, replaced or kept,
then the `Maps` folder as the game sees it.

The folder is `<game folder>/Maps`, next to the executable in a packaged build
and next to `CVR.uproject` in the editor. The game lists it at `BeginPlay`, takes
every file with the extension `CVR`, and reads one.

## 6. One session, four answers

You need about twenty minutes at the game. The parts are in this order on
purpose. **The playtest comes first.** If you only have five minutes, do part 1
and send the answers; parts 2 to 4 can wait for another day.

### Part 1: the playtest (5 minutes)

1. Do section 5 with `MAP_000.cvr`, after you moved `STR_000` to a free cell.
   Install it into the shipped build, `C:\Games\CVR\CVR`.
2. Start the game: run `C:\Games\CVR\Castlevania Remembrance.exe`. The Windows
   shortcut starts the same file.
3. Choose **New Game**. To keep your save, choose **Continue** and go to the
   castle map instead.
4. Open the castle map.
5. Look at the cell where `STR_000` is now. The room is on the new cell and the
   old cell is empty.
6. Walk into the room. It loads as it always did.

**Send back:** a screenshot of the castle map, and one line: did the room load?

### Part 2: the seed rule (5 minutes)

1. Keep `MAP_000.cvr` as the only `.cvr` file in `Maps`.
2. Start the game and choose the mode that asks for a seed text (the randomizer).
3. Type or note the seed text. Write it down exactly, with its capital letters.
4. Play until you reach the castle map. Save in a save room, then quit.

**Send back:** the seed text, both save files from the game's save folder, and a
screenshot of the castle map. That is what settles the rule: the toolkit already
computes the seed from the layout file name and the room name, and this tells us
the exact text the game hashes and which file it read.

### Part 3: which file wins, and is `MAP_Base.cvr` in the pool (10 minutes)

Make two probe files that differ in one room's cell:

```
cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/A.json"
cvr layout move   "C:/work/A.json" --room STR_000 --to 0,40 --out "C:/work/A.json"
cvr layout import "C:/work/A.json" --out "C:/work/PROBE-A.cvr" --force

cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/B.json"
cvr layout move   "C:/work/B.json" --room STR_000 --to 0,60 --out "C:/work/B.json"
cvr layout import "C:/work/B.json" --out "C:/work/PROBE-B.cvr" --force
```

Then:

1. Take every `.cvr` file out of `Maps` and put `PROBE-A.cvr` and `PROBE-B.cvr`
   in.
2. Start the game and look at the `STR_000` cell on the castle map.
3. Do it three times. Write down the cell each time.
4. Put `MAP_Base.cvr` in as well and start the game three more times.

**Send back:** the cell you saw on each run, and whether a run ever had an empty
castle map. A cell that never changes means the game takes the first or last file
of the listing. A cell that changes between runs means the pick is random. An
empty map means `MAP_Base.cvr` is in the pool.

### Part 4: a room the game cannot place (3 minutes)

```
cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/U.json"
cvr layout add    "C:/work/U.json" --area GDN --at 40,40 --out "C:/work/U.json"
cvr layout import "C:/work/U.json" --out "C:/work/PROBE-UNKNOWN.cvr" --force
```

Put `PROBE-UNKNOWN.cvr` in `Maps` alone and start the game.

**Send back:** did the castle map show its 118 rooms and one room with no level,
or did the game crash or show fewer rooms?

### What to send back, all at once

- The answers above: one line each.
- A screenshot of the castle map from part 1.
- Both save files from part 2, and the seed text you used.
- The list of file names in `Maps` at the end.

Write the result of part 3 and part 4 into O1 and O2 in the
[roadmap](ROADMAP.md). Then the roadmap stops guessing, and the install text can
say which file a run will use.

## 7. Room art needs one Oodle library

The room view draws actors and any texture that keeps a PNG. The tile sheets and
most object textures are cooked with Oodle, and this build has no decoder for
them. The page says so, layer by layer, instead of guessing.

To unblock it, supply one file from an installed Unreal Engine build:

- `oo2core_*_win64.dll` (for example `oo2core_9_win64.dll`), from
  `Engine/Binaries/ThirdParty/Oodle/Win64` of an Unreal Engine 5.4 install, or
  from the folder of a shipped Unreal game that has one.
- Put it outside this repository. Do not commit it; Epic's licence does not allow
  that.
- Tell the toolkit where it is with the `CVR_OODLE_DLL` environment variable, for
  example: `set CVR_OODLE_DLL=C:\Oodle\oo2core_9_win64.dll`.
- The version must match the one the game was cooked with (Oodle 2.9.12 here).
  A different version may refuse the block.

A search of this PC on 12 December 2026 found no such file: the game folder is
the Unreal project, the shipped build at `C:\Games\CVR` links Oodle into its
executable instead of shipping a DLL, and no Unreal Engine editor is installed.
See D3b in [DECISIONS.md](DECISIONS.md).
