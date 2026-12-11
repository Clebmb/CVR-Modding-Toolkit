# Running a layout mod

How to move a room in a real layout and see it in the game. The game is read
only: you copy a `.cvr` into its `Maps` folder yourself, and the toolkit never
writes there unless you name that file.

## 1. Keep the originals

Copy your game's `Maps` folder somewhere safe before the first change. The
toolkit also keeps `<file>.bak` next to a file it is about to overwrite, so a
second write leaves you a copy of the first.

## 2. Turn the layout into a project you can edit

```
cvr layout export "C:/Games/CVR/Maps/MAP_000.cvr" --out "C:/work/MAP_000.json"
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

Each command prints what changed and then runs the validator on the result. A
move that leaves the castle inconsistent gives errors: a door with no room
behind it, rooms on top of each other. The project is still written, so you can
fix it.

`layout add` names the room with the area code and the first free number, the
same rule as the Map Builder, and fills in size and doors from the base map when
it knows the room. A number that a removed room left free is used first.

## 4. Write the layout file

```
cvr layout import "C:/work/MAP_000.json" --out "C:/work/MAP_000.cvr"
```

`import` validates first. It writes nothing and exits 1 when the project has
errors, unless you add `--force`. When the output file already exists it copies
it to `<file>.bak` and prints the hash of that copy, so you can prove what was
there:

```
backup     : C:/work/MAP_000.cvr.bak sha256 6ad693ce41a22934301478342745f380d96b743159d0ef1367b4e8785fef2272
```

## 5. Put it in the game and start it

The game lists `<game folder>/Maps` at `BeginPlay`, takes every file with the
extension `CVR`, and reads one. It never opens a layout by name, so:

- Copy `MAP_000.cvr` into `<game folder>/Maps`. You can also add a file with a
  new name; the folder listing is the pool.
- Start the game and open the castle map screen. `STR_000` sits on its new cell.

The folder is `<game folder>/Maps`, next to the executable in a packaged build,
and the folder that holds `CVR.uproject` in the editor.

## 6. Two questions that need one game run

Open questions O1 and O2 in the [roadmap](ROADMAP.md). Both need a person at the
keyboard. The commands below prepare the files; the observation is yours.

### O1: which file wins, and is `MAP_Base.cvr` in the pool?

```
cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/A.json"
cvr layout move   "C:/work/A.json" --room STR_000 --to 0,40 --out "C:/work/A.json"
cvr layout import "C:/work/A.json" --out "C:/work/PROBE-A.cvr" --force

cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/B.json"
cvr layout move   "C:/work/B.json" --room STR_000 --to 0,60 --out "C:/work/B.json"
cvr layout import "C:/work/B.json" --out "C:/work/PROBE-B.cvr" --force
```

Take the originals out of `Maps` and copy in `PROBE-A.cvr` and `PROBE-B.cvr`.
Start the game and open the map screen. `STR_000` is at `(0, 40)` or `(0, 60)`.

- Always the same cell, run after run: the game does not pick at random. It
  takes the first or the last file of the listing.
- A different cell across runs: the pick is random, and any file may be used.

Now add `MAP_Base.cvr` to the folder with both probes and run the game several
times. An empty map screen, or a run whose rooms are all missing, means
`MAP_Base.cvr` is in the pool. If no run ever looks like that, it is excluded.

### O2: a record the game cannot place

```
cvr layout export "C:/work/backup/MAP_000.cvr" --out "C:/work/U.json"
cvr layout add    "C:/work/U.json" --area GDN --at 40,40 --out "C:/work/U.json"
cvr layout import "C:/work/U.json" --out "C:/work/PROBE-UNKNOWN.cvr" --force
```

`GDN` is a reserved area code: the grammar accepts it, the game ships no room
for it. Copy `PROBE-UNKNOWN.cvr` into `Maps` alone and start the game.

- The castle map shows its 118 rooms and one room without a level: the game
  skips a record it cannot place.
- A crash, or a map with fewer rooms: the game rejects the layout or stops
  reading at that record.

Write the two results into O1 and O2 in the roadmap. Then the roadmap stops
guessing and the installer text can say which file a run uses.
