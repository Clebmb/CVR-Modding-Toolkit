# What is blocked, and what to do

**Short version.** Three things are waiting: one file to add, one choice to make, and one
file to find. Nothing else is blocked. **27 of the 39 new phases are built**, and phases 56 and 62
are built in part.

---

## 1. The art: put one file beside `cvr.dll`

**What is blocked:** phase 33 (room art), phase 49 (art browser), phase 50 (sprite
replace), and the pictures of phase 51 (flipbooks). A flipbook's frames read today, and
each frame points at a sheet with no picture here.

**Why:** every picture of the game is stored as Oodle Texture, version **2.9.12**. That is
a compressed format, and the code that unpacks it is not in the toolkit. One texture as
proof: `TEX_Tileset_DAC` is 1350 × 576 with no PNG inside; `TEX_EnemySpawn` is 31,862 bytes
and `TEX_DeathSigil` is 17,554 bytes, and both say `OodleTextureSdkVersion` **2.9.12**.

**What you do:** put `oo2core_win64.dll`, version **2.9.12**, in the folder that holds
`cvr.dll`. The version must be 2.9.12, because Oodle refuses a block from another version.

**What happens after:** room art draws the room, the art browser shows a texture as a PNG,
a sprite can be replaced with a same-size PNG, and every flipbook shows its frames. That
is four rows of the plan at once, from one file.

---

## 2. The install: choose where a mod goes

**What is blocked:** the install step of phase 62 into `C:\Games\CVR`. The backup and the
restore are built and were proved there with one file.

**Why:** the game folder can take a mod in four places, and each changes something
different. The toolkit will not guess which one you want.

| Choice | Where the files go | What it changes |
| --- | --- | --- |
| **A** | a new `~mods` folder inside `CVR/Content/Paks`, holding a `.pak` | one new folder and one new file; nothing that exists is touched |
| **B** | `CVR/Content/Paks`, beside `CVR-Windows.pak` | one new file; the game's own packages stay as they are |
| **C** | loose cooked files under `CVR/Content/...` | new files beside the assets; a name the game already uses would be replaced, so that one needs the backup first |
| **D** | inside `CVR-Windows.pak` and its `.ucas`/`.utoc` | the game's own two files are rebuilt: 1,691,425 and 617,695,360 bytes, 13,844 entries and 32,786 blocks |

**What you do:** say **A**, **B**, **C** or **D**. A, B and C need only a copy and the
backup the toolkit already makes. D also needs the encoder from item 1: the game's data is
compressed in 32,786 blocks of 65,536 bytes, and a block written in another format is a
block the game will not read. Before any of the four, the five packages are backed up:
628,160,673 bytes in all.

**What happens after:** the toolkit writes the mod, reads every file back against its hash,
and can undo the whole install, with every file back to the hash it had.

---

## 3. The music: find the game's encoder

**What is blocked:** phase 48, replacing a music track. The row is marked not built, and
this is why it is not a matter of a writer.

**Why:** `DOS_DarkChapel.uasset` is 13,335,456 bytes. A WAV header inside it declares
18,560,000 bytes of 16-bit stereo PCM at 44,100 Hz — exactly the 4,640,000 samples the row
names — and the package stores 13,325,272 bytes that are 8.00 bits per byte with no `OggS`
stream. Those bytes are compressed, and this build cannot name the codec or encode it.

**What you do:** nothing, unless you have the game's audio encoder. It is not a file we
can find; the codec is the game's own.

**What happens after:** with the encoder and a writer for the sizes around it, a track
could be replaced. Until then the reader measures a track and refuses the swap with the
two sizes in one sentence, and no waveform is drawn: a picture of compressed bytes is not
the music.

---

## What is built

| Count | What |
| --- | --- |
| **27 of 39** phases | built and pushed |
| 62 | built in part: backup and restore, proved on `C:\Games\CVR` |
| 33, 49, 50 | blocked on item 1 |
| 48 | refused on item 3 |
| 62 install | waits on item 2 |
| **558 tests** | pass, 0 fail: 462 core, 84 server, 12 MCP |
| **38 shots** | of the page, in `docs/shots/` |
| **gate** | about 2 s, 5 findings: 0 errors, 5 unproven |

The full record of each phase is in `docs/ROADMAP.md`: what was opened first, what the
numbers were, what each refusal says, and what is not built.
