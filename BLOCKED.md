# What is blocked, and what to do

**Short version.** **32 of the 39 phases are built.** One is built in part. **One limit stands**, and it is not a task: the game keeps its Oodle decoder inside its own executable, so no file can be added to make it work. **One encoder is missing**: the game's own music codec.

---

## 1. Oodle: the decoder is inside the game's executable — a limit, not a task

**What it stops:** phases 33 (room art), 49 (the art browser), 50 (replacing a sprite), the flipbook pictures of phase 51, and the game's own cooked packages, which the pak of phase 62 would need. It stops **Oodle-compressed assets only**.

**Why it cannot be changed.** Every picture in the game is stored as Oodle Texture, and a texture says its own version: `TEX_EnemySpawn` is 31,862 bytes and `TEX_DeathSigil` is 17,554 bytes, and both say `OodleTextureSdkVersion` 2.9.12. The game's own content sits in `CVR-Windows.utoc` and `CVR-Windows.ucas`, and that container's method table names **Oodle** and nothing else. Oodle here is not a DLL that can be replaced:

- The exe `CVR-Win64-Shipping.exe` (133,518,336 bytes) imports 43 libraries and **none of them is Oodle**: no library name holds `oo2core` and no imported name holds `oodle`.
- The same file holds `OodleLZ_Decompress` 14 times and `Oodle` 38 times, so the code is inside the binary. The exe exports 277 functions and **none is Oodle**, so the decoder cannot be reached from outside the game.
- A search of the whole machine found **no `oo2core*` file at any path**: `C:\Games`, `C:\Users\User\Documents`, `C:\Users\User\AppData`, `C:\Program Files`, `C:\Program Files (x86)`, `C:\ProgramData`, `C:\Tools`, `C:\Windows` and `C:\tmp` at full depth, and all of `C:\` eight levels deep. There is no Epic engine folder on this machine and no D: drive.

So there is no file to add, and no file that could be added would help: the copy of the decoder is inside a program that does not share it.

**What still works without it:** the source project's own assets, which is the toolkit's main path; the 1,222 stored files in `CVR-Windows.pak` (engine resources: `res`, `png`, `svg`, `uplugin`, `ini`, `ttf`, `ufont`, `locres`); saves; layouts (maps, rooms, doors, actors); and tables read from source packages. The container's own table is read too.

**What the container gives, and what it does not.** The header holds one partition (offset 52) and there is no second `.ucas`, so an earlier note in this file about 6,922 partitions was wrong: 6,922 is the perfect-hash seed count at offset 84, and the partition size at offset 88 is `u64::MAX`. The chunk records give every file's **name and size** — 12,053 files, and `CVR/Content/DataTable/DT_EnemyParameter.uasset` is **18,847 bytes** (its row struct, `SEnemyParameter.uasset`, is 3,422) — and the 13,844 chunk lengths add up to 1,350,831,474 bytes, which is the blocks' own uncompressed total, so the sizes hold twice over. What the records do not give is a usable **place**: the largest place number is 16,743,936, and all 10,126 package headers in the 617,695,360 bytes of `.ucas` start past 85,473,344. A read is refused with that sentence, and the size is reported alone.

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
| **32 of 39** | phases built and pushed |
| 62 | built in part: the pak is written and read back, and an install and its undo are proved; no pak is in the game folder now |
| 33, 49, 50 | stopped by item 1: the game's own Oodle decoder cannot be reached |
| 48 | waits on item 2 |
| 62 mount | stopped by item 1: a run needs the game's own cooked table |
| **588 tests** | pass, 0 fail: 492 core, 84 server, 12 MCP |
| **39 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md`.
