# What is blocked, and what to do

**Short version.** **32 of the 39 phases are built.** One is built in part. **Three things wait on you**: one file to copy, one game run, and one encoder to find. Nothing else is blocked.

---

## 1. The art: copy one file beside `cvr.dll`

**What waits:** phase 33 (room art), phase 49 (the art browser), phase 50 (replacing a sprite), and the flipbook pictures of phase 51.

**Why:** every picture in the game is stored as Oodle Texture, version **2.9.12**. The toolkit can read the header and the size, and cannot unpack the picture. Two textures as proof: `TEX_EnemySpawn` is 31,862 bytes and `TEX_DeathSigil` is 17,554 bytes, and both say `OodleTextureSdkVersion` 2.9.12.

**What you do once:** put `oo2core_win64.dll`, version **2.9.12**, in the folder that holds `cvr.dll`. The version must be 2.9.12.

**Then:** room art draws a room, the art browser shows a texture, a sprite can be replaced with a same-size PNG, and every flipbook shows its frames.

---

## 2. The pak: one game run

**What waits:** whether the game mounts a mod's pak at all. That decides choice B for good.

**What is in place:** `C:\Games\CVR\CVR\Content\Paks\ZZZ_toolkit_skeleton_tough_P.pak`, 59,222 bytes, a real pak of version **11** with the mount point `../../../`. It holds one file, `CVR/Content/DataTable/DT_EnemyParameter.uasset`, which is the enemy table with `Skeleton` `MaxHealth` raised from **500** to **50,000**. Nothing of the game's own was touched. The file is left there for the run.

**Why it is a question:** the toolkit wrote the bytes and read them back, and no toolkit can prove the engine mounts it. One run answers it.

**What you do once:** start the game. Play a room that holds a Skeleton (skeletons stand in the rooms of `MET`, `END` and `DAC`, and one is in `MAP_000`). Hit it. See how long it takes to die.

**Then:** if the Skeleton takes far longer to die, the pak mounted, and B is the install path. If it dies as fast as before, the pak did not mount, and the next step is C. The file comes out again with `cvr paks undo ZZZ_toolkit_skeleton_tough_P.pak --game "C:\Games\CVR\CVR"`.

---

## 3. The music: the game's own encoder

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
| **D** | inside `CVR-Windows.pak` and its `.ucas`/`.utoc` | the game's own files are rebuilt: 1,691,425 and 617,695,360 bytes, 13,844 entries, 32,786 blocks. D also needs the file from item 1, because the game's data is compressed in 32,786 blocks |

---

## What is built

| Count | What |
| --- | --- |
| **32 of 39** | phases built and pushed |
| 62 | built in part: the pak is written, installed and read back; one game run says whether it mounts |
| 33, 49, 50 | wait on item 1 |
| 48 | waits on item 3 |
| 62 mount | waits on item 2 |
| **579 tests** | pass, 0 fail: 483 core, 84 server, 12 MCP |
| **39 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md`.
