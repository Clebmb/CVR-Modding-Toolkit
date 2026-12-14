# What is blocked, and what to do

**Short version.** **40 of 55 phases are fully built (73 %).** Four more work in part, one waits on a game run from you, and ten are not built. Of those ten, **four can only be lifted by the game's author**, and **six are plain work with no wall at all**. The toolkit never needs Unreal Engine. It is your game, your project and your tools; it is not a community project and not a third-party add-on.

---

## Read this first: why any of it is blocked

The shipped game loads **cooked packages only**. A cooked package is made by the Unreal editor, with the game's own Oodle encoder. That encoder is inside `CVR-Win64-Shipping.exe` and it exports nothing, and there is no Unreal Engine on this machine.

You answered the two questions that follow from it, and the answer is settled:

| Way past the wall | Cost | Your answer |
| --- | --- | --- |
| Install Unreal Engine 5.4 and cook your project | a very large install, and a cook for every change | **no** |
| The game gains a mod folder it mounts, and a registry that takes new asset paths | the game author's decision, and a build with it | **no**, you are not the author |

So every block below is one of three kinds, and each kind has its own group.

---

## Group one: only the game's author can lift these

These are limits, not tasks. No tool here and no tool you could add to this toolkit lifts them, because the missing piece is inside the game or inside the author's build.

### 1. New pictures the game can draw

**What it stops.** The room art (**0 of 112 rooms**), **717 of the 744 textures** of your project, and any new character sheet, enemy sheet, background or tile sheet.

**In plain words.** The pixels are compressed with Oodle Texture. **738 of the 744** texture packages carry `OodleTextureSdkVersion`, and the game keeps that decoder inside its own program. The program imports no Oodle library, exports no Oodle function, and no `oo2core` file exists anywhere on this machine. The 11 tile sheets keep **no** picture at all, which is why no room can be drawn from them.

**What does work.** **27 textures** keep the artist's PNG inside the package, and the art browser shows all 27. A same-size PNG replaces one of them in a copy, checked three ways.

**How to unblock it.** The game's author ships a build that reads loose pictures, or ships a PNG beside each texture. Nothing on your side changes that.

**How to carry on.** Use the 27. Draw rooms as tile grids, which need no picture (see group three). Replace a stored file the game keeps whole — that path is built, and waits on one game run (group two).

### 2. New music

**What it stops.** Phase 48, and the swap half of phase 79.

**In plain words.** `DOS_DarkChapel.uasset` is **13,335,456 bytes**. A WAV header inside it declares **18,560,000 bytes** of 16-bit stereo PCM at 44,100 Hz, and the package stores **13,325,272 bytes** at 8.00 bits per byte with no Ogg stream. Those bytes are compressed by the game's own encoder.

**What does work.** `cvr music check` and the tool `music_track_check` measure a track and refuse the swap, with those numbers in one sentence.

**How to unblock it.** The game's own audio encoder, or a build that reads a WAV from a folder.

**How to carry on.** Pick a track that already exists for a room; that is built. A new track waits.

### 3. A cooked package of your own

**What it stops.** Any new class — character, enemy, weapon, ability, item class, room event. It also stops a new room interior, a cooked texture swap, and the step that puts a row, a tile cell or an actor from your project into the running game. The phases it holds back are **76** (the pak mount proof with cooked content) and **78** (a block writer for cooked texture pixels).

**In plain words.** Every class the game loads is a cooked asset. Cooking needs the editor, and the editor is not here. A source-format `.uasset` has no reader in a shipping build: the editor code is absent from the game's program.

**How to unblock it.** A mod folder in the game, added by its author, that mounts cooked content the game did not ship. That is the author's call. Nothing in this toolkit makes it.

**How to carry on.** Everything you build here lands in **your source project**, and the editor cooks it when you choose to cook. The castle map lands in the game with no cook at all, because `Maps/*.cvr` is one of three files the game reads loose.

---

## Group two: one game run from you settles these

### 4. The stored-file pak: one run, and the whole path is proved

**What it stops.** Phase 82 is built and installed, and it needs one game run. It also decides how far the pack path can go: a pak that mounts after the game's own can replace a file the game stores whole.

**What is in place.** A pak of **84,254 bytes**, version 11, one entry, installed in `C:\Games\CVR\CVR\Content\Paks` as `ZZZ_toolkit_cvr_text_P.pak`. It changes one text: `Press any button` becomes **`MOD WORKS - PRESS A BUTTON`**. No file of the game's own was touched, and the folder holds 6 files: the game's five and this one.

**How to unblock it.** Start the game and look at the title line.

- If it says `MOD WORKS - PRESS A BUTTON`, tell me, and phase 82 is ticked: the pak mounts, and a stored file can be overridden.
- If it still says `Press any button`, tell me that instead. Then we know the pak does not mount, and every pak plan changes before one more thing is built on it.

**How to carry on.** Remove the pack at any time with `cvr mods remove ZZZ_toolkit_cvr_text_P.pak --game C:\Games\CVR\CVR --confirm`. The text is the game's again.

---

## Group three: no wall, just work not done yet

These six need no cook and no author. They are builds, not decisions, and they are the next work in the roadmap. Each line says what it will do and what has to be made for it.

| Phase | What is missing | What it will do |
| --- | --- | --- |
| **71** | a platform and a ledge tool | a platform paints collision cells; a ledge paints the foreground collision layer. The cell's tile **set** has to change as well as its tile number, and the 321 collision boxes of a room are a body-setup array this build has never written |
| **72** | a palette page | `cvr room place` and the tool `room_place` are built: a copy of a real actor goes to a place you give, in a copy of the room. Missing: a page with the room's real actors as templates, and a copy from another room |
| **74** | item and equipment rows | the row engine is built and proved on the enemy table (**73 → 74 rows**). Missing: the item table, the kind row, and an icon slot check over the 745 item rows |
| **75** | the cook handoff | collect every changed source file into one folder, write a one-page cook list in order, then pack the cooked output into a version 11 pak. The packing half is already built |
| **77** | the cooked writer probe | a read-only study of one real cooked package: which of its parts this build can write, and the first part it cannot. It stops at that part and records it |
| **80** | room logic | a `.cvr` room flag can be set, and a logic row can be copied from one that is there. Missing: the row's `Target` is a map this build only reads, and the room event itself is a cooked blueprint |

---

## What is built, in numbers

| Count | What |
| --- | --- |
| **40 of 55** | phases fully built and pushed: **34** from parts one and two, and **68, 69, 70, 73, 79, 83** from part three |
| 49, 50 | built in part: **27 of 744** textures show, and those 27 can be replaced at the same size in a copy |
| 62 | built in part: the pak is written and read back, and an install and its undo are proved; the mount waits on a run |
| 81 | built in part: packs have one list with a remove and an audit line; saves and changes keep their own tabs |
| 70 | built: **`DAC_000_FG` is 48 × 28 with 327 cells in use**, and a paint keeps the package at **320,469 bytes** and changes **1 cell of 1,344**, read back |
| 73 | built: the enemy table goes **73 → 74 rows** and **58,734 → 59,424 bytes**, every other row equal, and the new row names the template's own class |
| 79 | built in part: a track is measured and the swap refused with the numbers |
| 82 | built and installed, **waiting on one game run** |
| **640 tests** | pass, 0 fail: **537 core, 84 server, 19 MCP** |
| **37 tools** | for agents, each with one command behind it |
| **gate** | about 2 s, 6 findings: 0 errors, 6 unproven |

---

## What still works with every block in place

- the castle map: read, move, add, pair, install, with a backup (it lands in the game, no cook);
- rooms: actors, properties, places, layers, collision thickness;
- the tile grid: read, paint, erase, proved by a read-back;
- tables: read, one value set, a whole row added;
- saves: read and edit a copy, with a read-back;
- text: read the game's table, change one string, build the pak;
- the 27 whole PNGs: show, and replace at the same size;
- packs: write a version 11 pak, install it, remove it, list it.

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md` and `docs/ROADMAP-PART-3.md`.
