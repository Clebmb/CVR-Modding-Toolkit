# What is blocked, and what to do

**Short version.** **34 of the 39 phases are built.** One is built in part. **Two limits stand**, and neither is a task you can finish: the game's shipped container cannot be read, and the game's music has its own encoder. **One thing waits on you**: a game run, when you want the pak proved.

---

## 1. The game's shipped container: a limit, not a task

**What it stops:** reading the game's own shipped assets — every picture, every table inside the shipped build, and the pak mount proof of phase 62.

**In plain words.** The toolkit cannot read the game's shipped container. Two things stop it. First, the container's file records name each file's **size** and not a **usable place**: the sizes are right (the enemy table is 18,847 bytes), and the places do not point at the file's bytes. Second, the data behind those records is **Oodle-compressed**, and the game keeps that decoder **inside its own program** (`CVR-Win64-Shipping.exe`): the program imports no Oodle library, exports no Oodle function, and no `oo2core` file exists anywhere on this machine. So no file can be added to make it work.

**How the place was closed.** A last probe tested four bases for three files, and no base put a cooked-package magic on the record's place. The container says one partition, and the 10,126 plain package headers in its 617 MB of data all start past 85,473,344, while the largest place in the table is 16,743,936. Nothing more is spent on it.

**What still works without it:**

- the source project's assets, which is the toolkit's main path;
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
| 33, 49, 50 | stopped by item 1 |
| 48 | waits on item 2 |
| 66, 67 | built: rooms, tables and saves as resources with a third prompt; one write gate with an edit folder, a confirm and an audit log |
| **592 tests** | pass, 0 fail: 492 core, 84 server, 16 MCP |
| **39 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md`.
