# What is blocked, and what to do

**Short version.** **34 of the 39 phases are built**, and **2 of the 14 part three phases** (68 and 69). One is built in part, and two are built in part on the art. **Three limits stand**, and none is a task you can finish: the compressed pixels cannot be read, the game's music has its own encoder, and **a new class needs a cooked asset that nothing on this machine can make**. **The art limit shrank** on 13 December 2026: the source project keeps 27 textures whose PNG cuts out whole, and the room art is still not among them. **One thing waits on you**: a game run, when you want the pak proved. **The cook question is answered**: he will not install UE and he is not the game's author, so both ways past the wall are out, and the class limit below is settled. See `docs/ROADMAP-PART-3.md`.

---

## 1. The compressed pixels: a limit, not a task

**What it stops:** the room art (**0 of 112 rooms**), **717 of the 744 textures** of the source project — every character sheet, every boss sheet, every background and tile sheet — every table inside the shipped build, and the pak mount proof of phase 62.

**What it does not stop:** **27 textures** keep the artist's PNG inside the source package, and phases 49 and 50 are built on them: the art browser shows all 27, and a same-size PNG replaces one in a copy, checked three ways.

**In plain words.** Two things stop the rest. First, the pixels are **Oodle-compressed**: 738 of the 744 texture assets carry `OodleTextureSdkVersion`, and the game keeps that decoder **inside its own program** (`CVR-Win64-Shipping.exe`): the program imports no Oodle library, exports no Oodle function, and no `oo2core` file exists anywhere on this machine. Second, the shipped container's file records name each file's **size** and not a **usable place**: the sizes are right (the enemy table is 18,847 bytes), and the places do not point at the file's bytes. So no file can be added to make either work.

**What the source project was searched for, and found (13 December 2026).** `C:\Users\User\Documents\CVR\Content`: 10,423 `.uasset`, 116 `.umap`, and **no** `.png` or `.tga` beside them — the only pictures in the project are the launcher's `CVR.png`, `seed-panel.png` and plugin icons, and none is game art.

| What was counted | Number |
| --- | --- |
| texture assets | 744 |
| keep a PNG that cuts out whole | **27** |
| hold the PNG signature but not a PNG stream | 656 |
| hold no picture at all | 61 |
| carry `OodleTextureSdkVersion` | 738 |
| tile sheets `TEX_Tileset_*` | 11 |
| tile sheets that keep a PNG | **0** |
| room maps | 112 (DAC 27, END 3, MET 49, STR 1, UMZ 32) |
| rooms whose art can be drawn | **0** |

**How the place was closed.** A last probe tested four bases for three files, and no base put a cooked-package magic on the record's place. The container says one partition, and the 10,126 plain package headers in its 617 MB of data all start past 85,473,344, while the largest place in the table is 16,743,936. Nothing more is spent on it.

**What still works without it:**

- the source project's assets, which is the toolkit's main path;
- 27 textures as PNGs, and a same-size replacement of one in a copy;
- saves (read and edit a copy, with a read-back);
- layouts: maps, rooms, doors, actors, seeds;
- tables read from source packages, and a table edit written to a copy;
- writing paks: a real version 11 pak, read back, installed and removed.

---

## 2. The music: the game's own encoder

**What waits:** phase 48, replacing a music track. The row is marked not built, and says why.

**Why:** `DOS_DarkChapel.uasset` is 13,335,456 bytes. A WAV header inside it declares 18,560,000 bytes of 16-bit stereo PCM at 44,100 Hz, and the package stores 13,325,272 bytes at 8.00 bits per byte with no `OggS` stream. Those bytes are compressed, and the codec is the game's own.

**What you do once:** nothing, unless you have the game's audio encoder.

**Then:** a track could be replaced. Until then the reader measures a track and refuses the swap with the two sizes in one sentence, and draws no waveform.

---

## 3. A new class: a cooked asset, and no path from here

**What it stops:** a custom **character, enemy, weapon, ability, item class, room event or any new art**, as a new thing the game can load. It does not stop a new room position on the castle map, a save edit, or a replacement of a file the game stores uncompressed.

**Why it is a limit and not a task.** Every class the game loads is a **cooked asset**: the editor compiles the blueprint and writes it into the game's containers with the game's own Oodle encoder. This machine has **no Unreal Engine**: there is no `Epic Games` folder in `C:\Program Files` and no `UE_5.4`. It also has **no Oodle encoder**: the decoder sits inside `CVR-Win64-Shipping.exe` and exports nothing. So there is no step here that produces a cooked class.

**His answer, 13 December 2026, settled:** he will not install Unreal Engine, and he is not the game's author. So the two known ways past this wall are both out:

| Way past | Cost | Answer |
| --- | --- | --- |
| Install Unreal Engine 5.4 and cook the source project | a large install, and a cook for every change | **no** |
| The game gains a mod folder it mounts, and a registry that accepts new asset paths | the game author's decision, and a build with it | **no**, he is not the author |

**What would lift it:** a mod folder in the game, added by its author. That is the author's call, and nothing in this toolkit can make it.

**What still lands without it:** the castle map (`Maps/*.cvr`), which the shipped game reads loose; saves; and a pak that overrides a stored file such as a `locres`, a `png` or a `svg`, which is built and installed and waits on one game run to be proved.

---

## Not chosen: C and D

Clebmb chose **B**, and it is built: a real pak in `CVR\Content\Paks` beside `CVR-Windows.pak`. **C** and **D** are not chosen, and they stay here if B fails.

| Choice | Where a mod goes | What it changes |
| --- | --- | --- |
| **C** | loose cooked files under `CVR/Content/...` | new files beside the assets; a name the game already uses needs the backup first |
| **D** | inside `CVR-Windows.pak` and its `.ucas`/`.utoc` | the game's own files are rebuilt: 1,691,425 and 617,695,360 bytes, 13,844 chunks, 32,786 blocks. Its data is Oodle-compressed, so this is stopped by the limit in item 1 |

---

## What is built

| Count | What |
| --- | --- |
| **34 of 39** | phases built and pushed |
| 62 | built in part: the pak is written and read back, and an install and its undo are proved; the mount waits on one game run, and that run needs a cooked table, which item 1 stops |
| 49, 50 | built in part: 27 of 744 textures show, and those 27 can be replaced at the same size in a copy; the other 717 are stopped by item 1 |
| 33 | stopped by item 1: 0 of 112 rooms, because all 11 tile sheets keep no PNG |
| 48 | waits on item 2 |
| 66, 67 | built: rooms, tables and saves as resources with a third prompt; one write gate with an edit folder, a confirm and an audit log |
| 68 | built (part three): the castle map file takes a room move and writes a copy that reads back; his two real maps write back byte for byte (2,040 and 2,128 bytes) |
| 69 | built (part three): the castle map page edits and installs a layout into `Maps` with the prior file kept as `.bak`; `layout_install` is the 26th tool, and it needs `confirm true` |
| 70–80 | held: each writes a file the shipped game cannot read without a cook, and there is no cook here |
| 81 | built (part three): one list of the packs this build wrote into `Content/Paks` and one remove, as `cvr mods list`, `cvr mods remove --confirm`, the 29th tool `pak_list`, the route `GET /api/mods/paks`, and a **Mods** tab with a confirm on each remove; a name this build did not write is refused, so the game's own pak is never touched |
| 83 | built (part three): `cvr stored list` counts the shipped build's files — 24,563 listed, 22,985 cooked, 1,578 stored — and proves the game stores no picture and no font of its own; its eight fonts are cooked `.ufont` faces |
| 82 | built and installed, **waiting on one game run**: a pak of 84,254 bytes that changes one text, `Press any button` → `MOD WORKS - PRESS A BUTTON`, installed as `ZZZ_toolkit_cvr_text_P.pak` |
| **626 tests** | pass, 0 fail: 523 core, 84 server, 19 MCP |
| **39 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md`.
