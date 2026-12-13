# What is blocked, and what to do

**Short version.** **32 of the 39 phases are built.** One is built in part. **Two things wait on you**: one file to copy, and one encoder to find. Nothing else is blocked.

---

## 1. The art and the game's own data: copy one file beside `cvr.dll`

**What waits:** phase 33 (room art), phase 49 (the art browser), phase 50 (replacing a sprite), the flipbook pictures of phase 51, **and any run that would prove the pak of phase 62**.

**Why, for the pictures:** every picture in the game is stored as Oodle Texture, version **2.9.12**. The toolkit can read the header and the size, and cannot unpack the picture. Two textures as proof: `TEX_EnemySpawn` is 31,862 bytes and `TEX_DeathSigil` is 17,554 bytes, and both say `OodleTextureSdkVersion` 2.9.12.

**Why, for the pak:** a pak works only with a **cooked** package, and the game's own assets are not in `CVR-Windows.pak` at all. That pak holds 1,573 files, and **none ends `.uasset`**: 351 are Oodle and 1,222 are stored, and they are engine resources (`res`, `png`, `svg`, `uplugin`, `ini`, `ttf`, `ufont`, `locres`). The game's content sits in `CVR-Windows.utoc` and `CVR-Windows.ucas`: 13,844 chunks and 32,786 blocks in 617,695,360 bytes, and that container's method table names **Oodle** and nothing else. The container is now read structurally, so the size is known: the cooked `CVR/Content/DataTable/DT_EnemyParameter.uasset` is **18,847 bytes** (its row type, `SEnemyParameter.uasset`, is 3,422), and the 12,053 files' lengths add up to 1,350,831,474 bytes, the blocks' own uncompressed total. The table's offset field does not yet land on the file's bytes (the 18,847 bytes at it are not a package header, and the container has 6,922 partitions), so no block has been decoded and the bytes stay unread.

**What the machine was searched for, on 13 December 2026, read-only:** `oo2core*.dll` and `oo2core*win64*` under `C:\Games`, `C:\Users\User\Documents`, `C:\Users\User\AppData`, `C:\Program Files`, `C:\Program Files (x86)`, `C:\ProgramData`, `C:\Tools`, `C:\Windows` and `C:\tmp`, at full depth, and across all of `C:\` to eight levels deep: **no file matched, at any path**. There is no Epic Games engine folder and no D: drive. `CVR\Binaries\Win64` holds `CVR-Win64-Shipping.exe` (133,518,336 bytes), its `.pdb`, `OpenImageDenoise.dll` and two `tbb` DLLs. The exe's import table names 43 libraries and **no Oodle one**: it holds no `oo2core` name and imports no name that contains `oodle`. The strings `OodleLZ_Decompress` (14 times) and `Oodle` (38 times) are inside the exe, so the game carries Oodle in its own binary rather than beside it, and there is no DLL to copy on this machine.

**What you do once:** put `oo2core_win64.dll`, version **2.9.x**, in the folder that holds `cvr.dll`. The toolkit's sentence names 2.9.12, and the exact minor version is not required: Oodle's own header says a DLL breaks only when the **major** version is bumped (9 here) and a minor version is "internal revs and bug fixes that don't affect API compatibility". The container writes only the name `Oodle`, no version, so any 2.9 build decodes these blocks. 2.9.12 is still the version the pictures name in their own headers.

**Then:** room art draws a room, the art browser shows a texture, a sprite can be replaced with a same-size PNG, and every flipbook shows its frames. And the game's own enemy table can be read out, its `Skeleton` `MaxHealth` raised, and packed — which is what makes the one game run worth asking for.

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
| **D** | inside `CVR-Windows.pak` and its `.ucas`/`.utoc` | the game's own files are rebuilt: 1,691,425 and 617,695,360 bytes, 13,844 entries, 32,786 blocks. D also needs the file from item 1, because the game's data is compressed in 32,786 blocks |

---

## What is built

| Count | What |
| --- | --- |
| **32 of 39** | phases built and pushed |
| 62 | built in part: the pak is written and read back, and an install and its undo are proved; no pak is in the game folder now |
| 33, 49, 50 | wait on item 1 |
| 48 | waits on item 2 |
| 62 mount | waits on item 1: a run needs the game's own cooked table |
| **581 tests** | pass, 0 fail: 485 core, 84 server, 12 MCP |
| **39 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The record of each phase, with its numbers and its refusals, is in `docs/ROADMAP.md`.
