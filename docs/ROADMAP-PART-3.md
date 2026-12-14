# Roadmap part three — custom assets, and a map editor that is real

**Measured 13 December 2026.** Part three is bigger than parts one and two: it asks for custom characters, enemies, weapons, abilities, equipment, items, backgrounds, foregrounds, music and logic, and a full map editor. This document answers five research questions first, then plans 14 phases on the answers it found, then stops for one decision.

**Read this first: the wall, and the two ways past it.** The shipped game loads **cooked packages only**. A cooked package is made by the Unreal editor with the game's own Oodle encoder, and that encoder is not on this machine. So no new class, no new mesh, no new blueprint and no new cooked texture can reach the running game by this toolkit alone.

There were two ways past the wall. **He answered, and both are out. Settled.**

| Way past | Cost | His answer, settled |
| --- | --- | --- |
| **The cook** — install **Unreal Engine 5.4** and cook the changed source project | a **large install** on his machine: tens of gigabytes, and it must be 5.4 to match the game. There is **no `Epic Games` folder in `C:\Program Files`** and no `UE_5.4` on this machine | **He will not install UE.** Out |
| **The loader** — the game gains a mod folder it mounts, and a registry that accepts new asset paths | **the game author's decision**, and a build with it, because it is a change to the game | **He is not the game's author.** Out |

**So the wall stands, and this is what follows from it:**

| What | Can it land in the game now? |
| --- | --- |
| A room's place on the castle map (`Maps/*.cvr`) | **Yes.** It is the one content file the shipped game reads loose, and it needs no cook |
| A new **class**: character, enemy, weapon, ability, item class, room event | **No.** A class is a cooked asset, and there is no editor and no author change |
| A new **row** in a table (item, enemy, weapon, ability stats) | **No.** The tables live inside the containers as cooked packages |
| A room's **interior**: platforms, ledges, tiles, enemies placed in a room | **No.** A room is a cooked `.umap` |
| New **art**, and new **music** | **No.** Cooked, and the music needs the game's own codec |
| Text, words and UI pictures the game stores as files (`locres`, `png`, `svg`, `ini`, `ttf`) | **Likely, unproven.** A pak that mounts after the game's own can override a stored file; one game run settles it |

Phases 70 to 80 below are therefore **held, not built**: each one writes a file that the game cannot read without a cook. Phase 69 is built, because it is the one that lands.

Every phase below says which side of the wall it sits on: **A** (works today without a cook), or **B** (needs a cook, or a change in the game).

---

## 1. What the game loads today, measured

| What the game loads | Evidence |
| --- | --- |
| Its own cooked packages, in **IoStore v6** (`.utoc` + `.ucas`) | `CVR-Windows.utoc` 1,691,425 bytes, version 6, 13,844 chunks, 32,786 blocks; `CVR-Windows.ucas` 617,695,360 bytes |
| A classic **pak version 11** beside it | `CVR-Windows.pak`, 10,611,629 bytes, magic `0x5A6F12E1`, 1,573 entries under mount point `../../../`, one compression method: `Oodle` |
| Global shader data | `global.utoc` 611 bytes, `global.ucas` 2,191,648 bytes |
| **Three loose map files** | `CVR/Maps/MAP_000.cvr` 2,040 bytes, `MAP_001.cvr` 2,128, `MAP_Base.cvr` 6. They are listed as non-cooked in `Manifest_NonUFSFiles_Win64.txt` |
| Saves | `Saved/SaveGames/Data0.sav` and its siblings; already read and edited by the toolkit |
| Nothing else loose | `CVR/Content` holds **5 files**, all in `Paks`. **0** loose `.uasset` anywhere |

The cooked manifest names **10,819 `.uasset`, 10,936 `.uexp`, 1,113 `.ubulk` and 117 `.umap`**, plus `AssetRegistry.bin` and four `Config/*.ini` — and all of those live inside the containers. There is no `Config` folder on disk, so the mounting keys cannot be read. No `.sig` file exists anywhere, so nothing can fail a signature check.

## 2. What the game does not load, and why

| What it cannot load | Why, in one sentence |
| --- | --- |
| An uncooked `.uasset` or `.umap` | A shipping build has no editor loader: the editor code is absent from `CVR-Win64-Shipping.exe`, so a source-format package has no reader |
| A pak of new **uncooked** assets | The metadata inside is source-format, and the same missing loader reads it |
| A new **cooked** asset | Cooking needs the editor's cook step, and the encoder is Oodle, which sits inside the game's executable and exports nothing (38 imported DLLs, 277 exports, 0 Oodle) |
| An Ogg or WAV from a folder | No music folder exists beside the game or in `Saved`; the exe holds `.wav` 3 times and `.ogg` 0 times, and `Music` 23 times, all as cooked asset names |
| A new blueprint, class, or animation graph | A blueprint compiles to bytecode at cook time; nothing here can make that bytecode |
| A loose `AssetRegistry.bin` that adds paths | The registry is cooked and loaded from the container; a second one is not merged |

The exe does keep the **pak mounting code**: `MountPak` 1, `PakFile` 3, `IoStore` 1, `IoDispatcher` 3, `AssetRegistry` 16 occurrences. So a **new pak with cooked content is likely mountable** — but by then the content is cooked, which is the wall, not the pak.

---

## 3. Research question one: what are the 656 files that hold a PNG signature?

**Answer: a PNG header followed by a stream that is not a PNG.** Tested byte by byte on `TEX_DeathSigil` (17,554 bytes), the file the brief names:

| Offset | Bytes | What it is |
| --- | --- | --- |
| 13,966 | `89 50 4E 47 0D 0A 1A 0A` | the 8-byte PNG signature |
| 13,974 | `00 01 2A` | **three bytes that are not part of any PNG** |
| 13,977 | `00 00 00 0D` | a chunk length of 13, as `IHDR` needs |
| 13,981 | `49 48 44 52` | the type `IHDR` |
| 13,985 | `01 2C 00 00 00 3C 08 06 00 00 00` | **11 bytes**: 300 wide, 60 high, 8 bits, colour 6 (RGBA) with a **2-byte height** |
| 13,996 | `DC DC 87 5A` | a CRC, in the place a 13-byte `IHDR` would not leave it |
| 14,000 | `00 00 20 00` | a length of **8,192**, but only 3,546 bytes are left in the file |
| 14,004 | `49 44 41 54` | the type `IDAT` |
| 14,008 | `78 01 …` | a zlib stream that inflates **3,539 bytes** and then reports **"unexpected end of file"**; a 300 × 60 RGBA image needs **72,060** |

So the blob fails three ways at once: the header does not parse as a PNG, the declared chunk length runs past the end of the file, and the compressed pixel stream stops incomplete. Two more of the 656 behave the same: `TEX_Death_Emissive` (1,020 byte stream, incomplete) and `TEX_DeathIcon` (442 bytes, incomplete). One (`TEX_ItemIcon`, 149,506 bytes) fails at the zlib header itself.

**Verdict, in plain words.** The 656 are **not decodable PNGs, and not Oodle texture data either**: the blob is a PNG-shaped header cut off at the file end, which only the writer that made it could read. Nothing in this toolkit decodes it, and no decoder will be written from it, because the pixel stream is not there.

**What this does not mean.** It does not stop custom art. Custom art is a PNG **you make**, not a PNG you find. The 27 whole PNGs (arrow 32 × 6, chain 6 × 130, HUD bars 64 × 3, and 24 more) prove the toolkit writes a texture copy correctly. The wall for custom art is cooking, not reading.

## 4. Research question two: what each asset kind needs

Measured in the source project. `BP` = blueprint class, `ABP` animation blueprint, `AS` sequence, `FB` flipbook, `SP` sprite, `TEX` texture, `NS` effect.

| Kind | Where, counted | What a new one needs | Side of the wall |
| --- | --- | --- | --- |
| Player | `Character/Player/Soma` 679 files / 13.4 MB; `Charlotte` 804 / 39.2 MB; `BP_Soma` parent `BP_Player_C` | a BP class, an ABP with PaperZD graphs, flipbooks, and a GameMode row naming it (`GM_Soma` is the only package that names `BP_Soma_C`) | **B**, the heaviest |
| Enemy | `Character/Enemy` 3,152 / 117.4 MB; `Character/Boss` 1,559 / 60.9 MB; `BP_BoneArcher` → `BP_Enemy_C` → `BP_Character_C` → `PaperCharacter` | a row in `DT_EnemyParameter` whose `SpawnClass` names a class derived from `BP_Enemy_C`, plus animation when it moves | row = **A** if an existing class is reused; new class = **B** |
| Weapon | `Character/Player/Soma/Weapon` 1,178 / 30.6 MB; `BP_Katana` → `BP_Weapon_C` | a row in `DT_WeaponParameter` (`SpawnClass`, `AttackValue`, `WeaponType`, `SpawnOffset`, `AnimFree`, `AnimRate`) **and** an item row | row = **A**; new class or animation = **B** |
| Ability | `Character/Player/Soma/Special` 391 / 23.3 MB; `BP_CatRun` → `BP_Special_C` | a row in `DT_SpecialParameter` (`SpawnClass`, `MagicCost`, `AttackMultiplier`, `MaxAtOnce`, `ChargeTime`, `CastTime`…), an item row, and a sub-object class | row = **A**; new class = **B** |
| Item, equipment | `DT_ItemParameter` 170,625 bytes, **745 rows**; 8 kind tables (Weapon 153, Armor 104, Accessory 222, Consumable 119, Special 132, Food, Upgrade, Progression); icon atlas `TEX_ItemIcon` 149,506 bytes | a row in `DT_ItemParameter` (`IconIndex`, `ItemType`, `ItemTier`, `ItemLimit`, `Exclusivity`) and one index in the shared icon atlas. **No class.** | **A**, the cheapest |
| Background, foreground | 68 `*_BG1..BG4` packages in 32 rooms (4.6 MB); 78 `*_FG` (24.5 MB); 11 tile sheets | a `PaperTileMap` with layers, a `PaperTileSet`, a room `.umap` that places them, and a `DT_RoomParameter` row (`RoomOffsetX/Z`, `RoomWidth/Height`, `DoorList`, `MusicId`) | tile **grid** = **A**; new **sheet art** = **B** |
| Music | `Sound/Music` 70 files, 948,227,865 bytes (about 13.5 MB each); `DT_MusicParameter` 69 rows (`WaveAsset`, `LoopStart`, `LoopEnd`, `RandomGroupId`, `VolumeRate`) | a `SoundWave` asset and a row. The wave is in the game's own codec. | **B** |
| Logic | `DT_LogicParameter` 229 rows, **one field** `Target` (`map` or empty); `Object/RoomEvent` 32 packages | a row in `DT_LogicParameter` and a room-event BP placed in the room; the behaviour lives in the BP graph | row = **A**; behaviour = **B** |

**The shape of that table is the plan.** Six of the eight kinds take a **table row**, and a row is cheap. The expensive kinds are the ones that need a **class**: player, and the things that move or act (enemy motion, weapon animation, ability object, logic event). Custom *instances* of existing classes are reachable. Custom *classes* are not, until a cook or a game-side loader.

## 5. Research question three: the map format, read completely

Three files, one format. **`.cvr` is not a container and not a package: it is a flat list of room records, uncompressed and unencrypted.**

```
CVRMAP                                   6 bytes, ASCII magic
then, repeated to the end of the file:
  u8   nameLength                        3 … 12
  char name[nameLength]                  ASCII, e.g. "DAC_000", "Transition.3"
  i32  x                                 room grid column
  i32  z                                 room grid row
  u8   flag                              0 or 1
```

| File | Bytes | Records | Rooms | Transitions | flags = 1 |
| --- | --- | --- | --- | --- | --- |
| `MAP_000.cvr` | 2,040 | **118** | 112 (STR 1, DAC 27, UMZ 32, MET 49, END 3) | 6 (`Transition`, `.1` … `.5`) | 11 |
| `MAP_001.cvr` | 2,128 | **122** | the same 112 names | **10** (`Transition`, `.1` … `.9`) | 11 |
| `MAP_Base.cvr` | 6 | 0 | — | — | — |

The two maps hold the **same 112 room names at different coordinates**: `DAC_000` sits at `(-10, 2)` in `MAP_000` and at `(14, 3)` in `MAP_001`. So the pair is two layouts of one castle, most likely the normal and the inverted castle. The whole map is **10 bytes per room plus its name**, and the toolkit reads and writes it with no decoder, no Oodle and no editor.

**What the `.cvr` is not.** It does **not** hold room interiors. It says which room is where on the map screen. A room's inside is a cooked `.umap`.

**The room inside, from `DAC_000.umap` (68,461 bytes, UE 5.4, 390 names, 133 imports, 109 exports):**

| Part | What it holds |
| --- | --- |
| Actors | **16 placeable actors in 9 classes**: `BP_CandleSmall_DAC` 4, `BP_EnemyPlaceholder` 3, `BP_RoomLayer` 3, `BP_CandleLarge_DAC` 1, `BP_ItemChest` 1, `BP_MovingPlatform_DAC` 1, `BP_PlayerStart` 1, `BP_SaveStation` 1, `Brush` 1 |
| Actor fields | `RootComponent` → a component export; the transform lives on the root (`RelativeLocation`, `RelativeRotation`); plus per-class fields: `DefaultSpawn` "Skeleton", `DefaultWeight` 2, `EventFlag` "DAC_000_Item_0", `MimicChance`, `DetectionOffset` z −65, `FinalScale`, `Distance` |
| Layers | 3 layer actors, in order **FG** (map `DAC_000_FG`, scale 1), **BG1** (`DAC_000_BG1`, scale 1.260417, distance 200), **BG2** (`DAC_000_BG2`, scale 1.520833, distance 400) |
| Tile map | FG 48 × 28, BG1 43 × 23, BG2 40 × 23; tiles 16 × 16 px; `PixelsPerUnrealUnit` 0.25; `CollisionThickness` 64 |
| A cell | two fields: `TileSet` (object index) and `PackedTileIndex` (int; low 30 bits tile number, top 2 bits flip) |
| Collision | the FG body setup holds **321 box elements and 6 convex elements**; the first box is 448 × 64 × 448 cm. `TS_Collision` gives **51 of 64** tiles a shape; `TS_DAC` gives **0** |
| Extra geometry | one BSP `Brush_0` → `Model` + `Polys_1` (1,073 bytes) + `Polys_2` (17 bytes), marked `bNotForClientOrServer`: editor blocking data, not art |

**Verdict on geometry: the room is parameters and a tile grid, not a mesh.** There is no StaticMesh or SkeletalMesh for any wall; the walking surface is a 48 × 28 grid of `(TileSet, PackedTileIndex)` pairs plus 321 boxes in a body setup. That is good news for an editor: a platform is a cell with a collision tile, a ledge is a cell on `TS_Collision`, and a picture is a tile from the sheet. It is bad news for custom art, because the picture of every tile is the Oodle sheet.

---

## 6. The two tracks, and what they mean for the brief

**Track A — no cook, no game change.** Reachable now:

1. the castle map (`.cvr`): move, remove, add room records; two layouts;
2. table rows for items, enemies, weapons, abilities and logic, when they name a class that already exists;
3. saves (already built);
4. the 27 whole PNG textures, replaced at the same size;
5. room tile grids in the **source** project (the editor's own files), which the toolkit can write and read back, and which he can cook in the editor;
6. a "bring your cook" handoff: the toolkit writes the changed source assets, he cooks, the toolkit packs the result into a version 11 pak.

**Track B — needs a cook or a game change**:

1. any new class: character, enemy, weapon, ability object, room event, animation graph;
2. any new art: character sheets, enemy sheets, tile sheets, item icons (all in the 656 blobs);
3. any new music;
4. any new room interior that the game can load (it lives in a cooked `.umap`).

**The path that does not need a game change** is the editor cook: he owns the project, so a cook is a button press for him, and the toolkit can hand him exactly the changed files and pack the output. **The path that avoids the editor** is a game-side loader: a small mod that mounts a mod folder and loads cooked content the game did not ship, or reads a second `AssetRegistry.bin`. That is a game change, and it is his call.

---

## 7. The two faces: one layer, one name, one proof

Every phase below is built **once, in `Cvr.Core`**, and given **two faces in the same commit**:

| Rule | How it is enforced |
| --- | --- |
| One shared layer | every action is a `ModAction`: `Name`, `Button`, `DryRun()`, `Apply()`, `Undo()`. The page and the MCP server call the same object; neither holds logic of its own |
| One name | the tool name and the button label differ only in case and spaces (`map_room_move` ⇄ **Move room**). A table in `docs/AGENTS.md` holds the pairs |
| Dry run everywhere | `DryRun()` returns exactly what `Apply()` would change, as JSON: files, bytes, rows, before and after |
| No orphan screens | a test enumerates `ModAction`s and fails when a button has no tool or a tool has no button |
| Undo names its act | `Undo()` returns one sentence with the file and the byte count it put back |
| Empty state | each panel says what to do when there is nothing to show, in one sentence |

---

## 8. Part three, in build order: phases 68 to 81

Each row: what it builds, what proves it, and whether it needs him. **A** = works without a cook; **B** = needs a cook or a loader. **68, 69, 81 and 83 are built. 70 to 80 are held**, because under his settled answer nothing they write can land in the game.

| Phase | What it builds | Proof | Needs him | Buttons ⇄ tools |
| --- | --- | --- | --- | --- |
| **68** | **Built.** Castle map reader and writer: the `.cvr` format above, both maps, flag preserved. `cvr layout set <file.cvr> --room … --x … --z … --out …` moves one room in the file the game reads | `MAP_000.cvr` writes back **2040 bytes, identical, sha256 `8d5edc7a…`**; `MAP_001.cvr` writes back **2128 bytes, identical, sha256 `6e0efc06…`**; a move of `DAC_000` from (−10, 2) to (5, 5) changes **5 bytes from offset 31** and nothing else, and the copy reads back with the room at (5, 5). A name that is missing, empty, non-ASCII, over 255, or held twice is refused, and a written file that would not read back is not written | no | **Castle map** / **Move room** / **Write map copy** ⇄ `layout set` (tool `map_room_move` comes with 69's page) |
| **69** | **Built.** Castle map page and the map editor on it: both layouts, zoom to fit, move, add, pair, duplicate, remove, save-room, undo, redo, write a copy, and **install into `Maps` with a backup**. New in this phase: `layout_install` (tool and command), the confirm gate and the prior file kept as `.cvr.bak` | install `MAP_000.cvr` (2,040 bytes, 118 rooms) into a folder with no map: written, no backup. Install `MAP_001.cvr` (2,128 bytes, 122 rooms) over it: 2,128 bytes written and the 2,040-byte file kept as `MAP_000.cvr.bak` with its sha256. Without confirm: refused, nothing written | no | **Install to game** ⇄ `layout_install`; the rest of the page keeps its existing pairs |
| **70** | Room grid editor: draw and erase cells on FG, BG1, BG2 of a **source** room, choose tile set and tile | write `DAC_000_BG1` with 3 cells changed, read back, prove all other bytes equal | no | **Room grid** / **Paint tile** / **Erase tile** / **Save room copy** ⇄ `room_grid_read`, `room_tile_paint`, `room_tile_erase`, `room_grid_write` |
| **71** | Platform and ledge tools: a platform writes `TS_Collision` cells; a ledge paints the FG collision layer; a slope is refused with a sentence | paint a 6-cell platform, read the body setup back and count the boxes (+6), prove the 321 → 327 change | no | **Platform** / **Ledge** / **Collision check** ⇄ `room_platform_add`, `room_ledge_paint`, `room_collision_check` |
| **72** | Placeable palette: clone a real actor from a room as a template (enemy placeholder, chest, candle, save station, moving platform, player start) and place it | place a Skeleton placeholder at (1024, 0, 448), read the room back: 17 actors, new actor's fields equal the template's | no | **Place object** / **Place enemy** / **Clone from room** ⇄ `room_actor_place`, `room_enemy_place`, `room_actor_clone` |
| **73** | Custom enemy, weapon and ability rows: a wizard that copies an existing row, changes the values, and names an existing class | add enemy row `MySkeleton` naming `BP_Skeleton_C`, read it back; show the row's bytes changed and the count 73 → 74 | no | **New enemy** / **New weapon** / **New ability** ⇄ `row_enemy_new`, `row_weapon_new`, `row_ability_new` |
| **74** | Custom item and equipment rows, with an icon slot: a row in `DT_ItemParameter` plus the kind row; icon index must be a free slot in the 745-row atlas | add item `MyPotion` (Consumable), read back; a used icon index is refused with the name that holds it | no | **New item** / **New equipment** / **Check icon** ⇄ `row_item_new`, `row_equipment_new`, `row_icon_check` |
| **75** | Cook handoff: collect every changed source asset into one folder, write a one-page cook list (asset paths in order), then take the cooked output and pack it | pack a real cooked file the user brings, read the pak back, show its entry count and hash | **yes**: one cook, one file back | **Prepare cook** / **Pack cooked files** ⇄ `cook_prepare`, `cook_pack` |
| **76** | The pak mount proof: install the pak from 75 beside `CVR-Windows.pak`, list containers before and after, undo | one game run with the pak in place; the toolkit reports the game's own mount lines or absence of them | **yes**: one game run | **Install test pak** / **Remove test pak** ⇄ `pak_install_test`, `pak_remove_test` |
| **77** | Cooked-package writer probe: try to write one cooked `DataTable` package by hand (no editor), and stop at the first fact it cannot make | a written package either opens in the game or says which field it cannot build; the probe has a stop rule and records it | no | **Cooked writer probe** ⇄ `cooked_writer_probe` |
| **78** | Texture path: replace the 27 whole PNGs at the same size; then a BC1 block writer, so a cooked texture's pixels can be replaced at the same size | replace one 32 × 6 texture and read it back; then encode 6 blocks of BC1 from a PNG and decode them back to 3 colours each | no | **Replace texture** / **Encode block** ⇄ `texture_replace`, `texture_block_encode` |
| **79** | Custom music: measure whether any wav the game reads can be built without its codec, and either build a track swap or refuse with the numbers | a track whose declared size and stored size both fit, or a refusal that names the codec gap | no | **New track** / **Track check** ⇄ `music_track_new`, `music_track_check` |
| **80** | Logic: a `.cvr` room flag and a `DT_LogicParameter` row as the two editable halves, with the BP event named but not written | set a room's flag and a logic row, read both back; the panel says the event itself needs a cook | no | **Room logic** / **Logic row** ⇄ `room_logic_set`, `row_logic_new` |
| **81** | **Built in part.** The pack half is one list: what this build put in `Content/Paks`, with remove, undo and an audit line each. The save half and the asset-change half stay on their own tabs (**Saves**, **Changes**), which already list them with undo, so nothing was moved into a fourth list. Mods manager: every pack, save and asset change in one list, with install, undo, and an audit line each; the last screen that ties parts one to three together | install 3 changes, remove them in reverse, prove the game folder's SHA-256 is back to its first value | no | **Mods** / **Install** / **Undo** ⇄ `mods_list`, `mods_install`, `mods_undo` |

**Order why.** 68–69 come first because the map file is the only layout the shipped game reads without a cook, so it is the one custom-layout feature that can be proved end to end. 70–72 build the inside of a room. 73–74 are the cheapest custom content and land before any cook. 75–77 are the cook wall, in the order "bring a cook", "prove a pak mounts", "try to avoid the cook". 78–80 are the remaining kinds. 81 closes the loop with one undo.

**What each phase refuses.** A phase that cannot reach the game says so on its own screen, with the file it wrote and the sentence "the game loads cooked packages only; this file needs a cook". No panel claims a result the game has not shown.

---

## 9. Phase count

| Count | Meaning |
| --- | --- |
| **34 of 39** | parts one and two, built and pushed |
| 49, 50 | built in part: 27 of 744 textures show, and those can be replaced at the same size in a copy |
| 33 | not built: 0 of 112 rooms, all 11 tile sheets keep no PNG |
| 48 | not built: the music codec |
| 62 | built in part: the pak is written; the mount needs one run |
| **+14** | part three, phases 68 to 81: **4 reach the game without a cook** (68, 69, 73, 74), **10 need a cook, a run, or research** |
| **+2 built** | phases **68** and **69** are built, pushed and tested |
| **+1 waiting** | phase **82** (text pak) is built and installed, and waits on one game run; **626 tests** pass, 0 fail |
| **+3 built, +1 in part** | phase **83** joins 68 and 69; phase **81** is built in part: the pack half is one list with remove, undo and an audit line, and saves and asset changes keep their own tabs |
| **+4 built** | phase **70** (the room tile grid) joins them: a cell is painted or erased in a copy and read back |
| **+5 built** | phase **73** (a new enemy, weapon or ability row) joins them: a row is added as a copy of one that is there |
| **53** | the total after part three |

Of the 14, **11 need nothing from him**; **2 need one cook and one game run** (75, 76); **1 waits on his decision** (the cook against the loader, at the top of this document).

---

## 10. Phase 68, built: what it does with his real files

**Reads.** `cvr layout info C:\Games\CVR\CVR\Maps\MAP_000.cvr` gives 2,040 bytes, **118 rooms**, 11 save rooms, areas MET 49, UMZ 32, DAC 27, Transition 6, END 3, STR 1, and every record with its offset.

**Writes back byte for byte.** `cvr layout write` on `MAP_000.cvr` returns 2,040 bytes with the same sha256 as his file (`8d5edc7a…`). `MAP_001.cvr` returns 2,128 bytes, the same sha256 (`6e0efc06…`), **122 rooms** (112 rooms and 10 transitions).

**Moves one room.** `cvr layout set MAP_000.cvr --room DAC_000 --x 5 --z 5 --out copy.cvr` gives: same length, **5 bytes changed, first at offset 31**, all 117 other rooms equal, the copy read back with `DAC_000` at (5, 5). The 5 bytes are the four of X (−10 → 5) and one of Z (2 → 5).

**Refuses.** A room that is not there: "The layout holds no room named 'NOPE_000', so nothing was moved." The same path for input and output: "layout set writes a copy, so --out must be another path…". A name that is empty, not ASCII, longer than 255 bytes, or held twice, and a file cut short.

**The last word is a read.** After building the bytes, the writer reads them back and compares every room; a file that writes but does not read is not written.

**Test.** `LayoutWriteTests` (10): both real files write back byte for byte (118 and 122 rooms, 2,040 and 2,128 bytes); a move changes only that record and read-back agrees; a missing room, an empty name, a non-ASCII name, a name over 255, two rooms with one name, and a cut-short file are each refused with a sentence. Build clean, **609 tests pass, 0 fail** (509 core, 84 server, 16 MCP).

**Not done here.** The page's castle map and its MCP tool come with phase 69, as planned; the flag byte and the transition rooms are read and written but not yet offered as a tool of their own.

---

## 11. Phase 69, built: what the page can do, and what it cannot

**What the page does, with the file the game reads.** It draws the castle from `Maps/*.cvr`: 118 records in `MAP_000` and 122 in `MAP_001`, each room on its cell, its area colour, its save flag, its transitions named. Zoom in and out, and fit the whole map. It opens either layout, moves a room to another cell, adds a room, pairs a room with its doors, duplicates one, removes one, marks a save room, undoes and redoes, writes a `.cvr` copy, and installs into the game's `Maps` folder.

**Install, measured.** Into a folder with `Maps` and no map: `MAP_000.cvr` written at 2,040 bytes with 118 rooms, no backup. Then `MAP_001.cvr` over the same name: 2,128 bytes written with 122 rooms, and the 2,040-byte file kept as `MAP_000.cvr.bak` with its sha256 and size in the answer. Without `confirm true`, the tool refuses and writes nothing, and the CLI refuses when `--game` is missing.

**Does it land in the game?** Yes, for the part it owns. `Maps/*.cvr` is one of the three loose files the shipped game reads, so a layout installed here is read on the next run, with no cook. This is the only custom-layout change that needs nothing from anyone.

**What it cannot do, and why:**

| He asked for | State |
| --- | --- |
| move a room | **done**, and it lands |
| resize a room | **not possible here**: room width and height live in `DT_RoomParameter`, a cooked table, and the `.cvr` holds only the cell |
| draw platforms and ledges | **not possible here**: they are tile cells and the 321 boxes of a room's `.umap`, a cooked package |
| place enemies and props | **not possible in the shipped game**: an actor lives in a room's cooked `.umap`; the toolkit can place one in the source project, and it cannot be cooked |
| add and remove rooms | **remove, yes** (the record goes); **add, only as a room that already exists**, because a new room needs a cooked `.umap` to open |
| see the whole castle | **done**, with zoom and fit |
| install with a backup | **done**, with the prior file kept and hashed |

**Test.** `LayoutInstallTests` (3): a call without confirm names the file and the backup and writes nothing; a call with no game folder says what it needs; an install writes 2,040 bytes with no backup and a second install writes 2,128 and keeps the first as `.bak`. The parity test now holds **26 tools**, each mapped to one command, with `layout_install` ⇄ `layout install`.

---

## 11b. Phase 82, built and waiting on one run: a stored-file override

**The target.** `CVR/Content/Localization/Game/en/Game.locres`, the game's own text table. In the source project it is a plain file of **83,758 bytes**; the shipped build keeps the same file, stored whole, inside its pak. One key in it:

| Key | Shows now | Shows after the change |
| --- | --- | --- |
| `SystemText.MenuText_Intro` | **"Press any button"** | **"MOD WORKS - PRESS A BUTTON"** |

The written table is **83,768 bytes** (ten bytes more). Its namespace, key names and hashes are unchanged; the read-back shows the new text and every other key as it was.

**The pak.** `cvr text pak` wrote `ZZZ_cvr_text_P.pak`: **84,254 bytes**, version **11**, mount point **`../../../`**, **1** entry, sha256 `2cd9a31d…`. The entry is `CVR/Content/Localization/Game/en/Game.locres`, **83,768 bytes**, sha256 `ba56e7fc…`, and it reads back **byte for byte equal** to the table that was written.

**Installed.** `cvr paks install` put it in `C:\Games\CVR\CVR\Content\Paks` as **`ZZZ_toolkit_cvr_text_P.pak`**, 84,254 bytes. That name sorts after `CVR-Windows.pak`, so the engine mounts it later and its file wins. No file of the game's own was touched, and the folder holds **6 files**: the game's five, and this one.

**The name is added once.** The installer adds its prefix `ZZZ_toolkit_` and its patch marker `_P`, and it strips either one when the name already carries it, in a loop, so `ZZZ_cvr_text_P.pak` and an older doubled name both land as `ZZZ_toolkit_cvr_text_P.pak`.

**The one run.** Start the game. Look at the title screen line that says "Press any button". It should say **"MOD WORKS - PRESS A BUTTON"**. Then remove the pack with `cvr paks remove ZZZ_toolkit_cvr_text_P.pak --game C:\Games\CVR\CVR` (tool `pak_remove`), and the text is the game's again.

**What a stored-file override can and cannot change** (corrected by phase 83's count):

| Can | Cannot |
| --- | --- |
| the text table (`locres`), 4 of them | any class: character, enemy, weapon, ability, item class, room event |
| a config file (`ini`), the project file and the plugin lists | any table row: enemy, weapon, item, ability stats |
| a shader archive, unproven | a room's inside: tiles, platforms, ledges, placed enemies |
| — | a picture or a font: the game's own are cooked |

**A picture or a font is not stored.** The manifest lists 421 `png`, 266 `svg`, 15 `ttf` and 14 `ufont`, and **every one of them belongs to the Engine's editor**, not to the game: the pictures are `Engine/Content/Slate/...` editor icons, and the game's own eight fonts under `CVR/Content/Text/Font/` are **cooked font faces**. A pak cannot supply a `.ufont`, because the cooked font face is written by the editor, and no original of it is readable here. So the honest answer to "one stored icon, then a font" is that **neither exists for this game**.

**The panel.** The Packs shelf of the page carries one block in plain words with those two columns, the file path, the byte counts, and the three actions: **Install pack** (`paks install` ⇄ `pak_install`), **Remove pack** (`paks remove` ⇄ `pak_remove`), and the build step (`cvr text pak`). Those two tools are new here: the pak install had a command and a route, and no agent tool, so it now has both.

**Not ticked.** The phase waits on his answer from one game run. If the line changes, it is built; if it does not, the reason is worth knowing before anything else is built on the pak path.

---

## 11c. Phase 83, built: which shipped files a pak can override

**The measurement, from the game's own manifest.** `cvr stored list --install C:\Games\CVR` reads `Manifest_UFSFiles_Win64.txt` (24,563 lines) and splits it:

| What | Number |
| --- | --- |
| files listed | **24,563** |
| cooked packages (`uasset`, `uexp`, `umap`, `ubulk`) | **22,985** |
| stored files, the only ones a pak can replace | **1,578** |
| of those, `png` | 421, all `Engine/Content/Slate` editor icons |
| of those, `svg` | 266, all Engine editor icons |
| of those, `ttf` | 15, all `Engine/Content/Slate/Fonts` |
| of those, `ufont` | 14: **8 are the game's own fonts**, `CVR/Content/Text/Font/FF_*`, and 6 are Engine fonts |
| of those, `locres` | 4, one of them the game's own text |
| of those, `ini` | 53 |

**The verdict.** The game's own stored files are its text table, its 8 config files, its project file, its 4 plugin lists, its shader archives and one asset registry. There is **no stored picture and no stored font of the game's own**: the pictures belong to the Engine's editor, and the game's fonts are cooked font faces, which this build cannot write. So the panel's earlier claim that an icon or a font can be overridden is withdrawn and replaced with the counted one.

**What it adds.** `cvr stored list --install <folder> [--json]`, `ShippedFiles` in the core (a five-line split with tests on the real manifest), and a corrected block on the Packs shelf that says what a stored file can change, in the counted words.

**Test.** `ShippedFilesTests` (4): 24,563 listed, 22,985 cooked, 1,578 stored and the two add up; the text table is stored and a blueprint is cooked; no `CVR/`-owned picture or font is stored, the game's 8 fonts are `ufont` and all 14 `ufont` are stored; the kind counts add up, with `locres` 4, `png` 421, `svg` 266 and 29 `ttf`+`ufont`.

---

## 11d. Phase 81, built in part: one list of installed packs, and one remove

**What is not in it.** The phase's line asks for "every pack, save and asset change in one list". This build gives the pack half that list, and leaves the save half on the **Saves** tab and the asset-change half on the **Changes** tab, where both are already listed with an undo. Moving them into a fourth list would take three working screens apart for one word — so the phase is ticked **in part**, and the one sentence that is not true is the phrase "one list" for all three.

**What it adds.** A list of what this build put in the game's packed file folder, and a remove for one pack. The list reads `Content/Paks` and names **only** files that carry this build's name, so the game's own package is a count and never a mod:

```
game       : C:\Games\CVR\CVR
paks       : C:\Games\CVR\CVR\Content\Paks
files      : 6 (1 from this toolkit)
bytes      : 84254

  ZZZ_toolkit_cvr_text_P.pak
    a pak of version 11, 1 file(s), 84254 bytes, changed 2026-12-13 14:08.
    sha256 2cd9a31d…3d5b

Content/Paks holds 6 file(s), and 1 of them came from this toolkit: 84254 bytes in all.
The other 5 file(s) are the game's own, and a remove never touches them.
To put a pack back, install that same .pak again: cvr paks install <its .pak> --game C:\Games\CVR\CVR
```

**Four faces, one rule.** `cvr mods list` and `cvr mods remove <name> --confirm`, the tool `pak_list` (read only, the **29th** tool) beside the existing `pak_remove`, the route `GET /api/mods/paks`, and a **Mods** tab with one row per pack, a **Remove** button that asks once ("Remove this one file from the game folder?" → *Yes, remove it* / *Cancel*), and the undo sentence under the list. The remove calls the same `PakInstall.Undo` the install already had, so the rule lives in one place: a name that does not start with `ZZZ_toolkit_` and end in `_P.pak` is refused, whoever asks.

**Proved on his folder.** `cvr mods list --game C:\Games\CVR\CVR` names the one pack and counts the other 5 files; `cvr mods remove ZZZ_toolkit_cvr_text_P.pak` without `--confirm` prints what it would do, writes nothing and exits 2; `cvr mods remove CVR-Windows.pak --confirm` is refused with "does not start with ZZZ_toolkit_, so this build did not write it and will not touch it", and the pack is still in place. No file was removed in this step.

**Test.** `ModsTests` (5) on a temp game folder that holds **three files** — a pak this build wrote, the game's own `CVR-Windows.pak`, and a stray `notes.txt`: the list names only the toolkit pack (3 files, 1 pack, version 11, 1 entry); a remove takes that one file, leaves 3 → 2 files and both other files in place; a name this build did not write is refused three ways; a second remove says there is nothing to remove; the undo sentence names `cvr paks install`.

---

## 11e. Phase 70, built: the room's tile grid, cell by cell

**What the page does.** A new **Tile grid** view under Game data. Pick a room, pick FG, BG1 or BG2, and the page draws the grid: one square per cell, its colour taken from the tile number, and an empty cell dark. Type a tile number and click a cell to paint it; turn on **Erase** and a click takes the tile away. Every click writes a copy in the edits folder, then reads it back.

**Measured on his source project.**

| What | Number |
| --- | --- |
| `Content/Level/DAC/DAC_000_FG.uasset` | 320,469 bytes |
| tile layers in that package | 2, each **48 × 28** = 1,344 cells |
| cells that hold a tile | **327** and **351** |
| a paint of cell (3, 4) with tile 5 | copy **320,469 bytes**, **1 cell changed of 1,344**, reads back as tile 5 |
| an erase of a used cell | reads back as **no tile**, every other cell the same |

**Where it lands, in plain words.** The game loads cooked packages, so a painted cell is a change to his **source project**, which the editor cooks. Phase 70 needs no cook to build, and the copy is proved by its own read-back. It does not reach the running game without a cook.

**Four faces, one rule.** `cvr room tiles` and `cvr room tile`, the tools `room_grid_read`, `room_tile_paint`, `room_tile_erase` and `room_place` (**33 tools**), the routes `GET /api/room/tiles` and `POST /api/room/tile`, and the **Tile grid** view. The tool and the page call the same core, so a cell is painted by one rule.

**Refuses.** A cell outside the grid, a layer the package does not hold, a negative tile, a flip that is not 0 to 3, an output inside the game's own `Content/Level`, and an output equal to the source file. The written copy is read back: the painted cell must hold the tile asked for and every other cell must stay as it was, or nothing is written.

**Test.** `RoomTilesTests` (8): the grid of the real foreground reads 48 × 28 with 327 used cells; a paint reads back and leaves every other cell equal; an erase reads back as no tile; a dry run writes nothing; an out-of-range cell, a missing layer, a negative tile and a write into the game folder are each refused.

---

## 11f. Phase 73, built: a new enemy, weapon or ability row

**What it does.** A new row in a table, made as a copy of one that is already there, so the row keeps that row's class and every value it does not set. `cvr table add --table DT_EnemyParameter --from Skeleton --row MySkeleton --set MinHealth=40` writes a copy and reads it back.

**Measured on his source project.**

| What | Number |
| --- | --- |
| `DT_EnemyParameter` | 58,734 bytes, **73 rows** |
| a new row `MySkeleton` from `Skeleton`, health 40 and 400 | **59,424 bytes**, **74 rows**, **0 other rows changed** |
| the new row's class | the template's own `SpawnClass`, so it names a class the game has |
| refusals | a template that is not there, a name the table holds, a read-only value, a write inside `Content/DataTable` |

**Where it lands.** A table row is a cooked package in the shipped game, so this row is a change to his **source project**, which the editor cooks. It does not reach the running game without a cook. Nothing here writes into the game's own table folder.

**Three buttons, three tools.** `row_enemy_new`, `row_weapon_new` and `row_ability_new` (**36 tools**), each with its own table, the route `POST /api/table/add`, and the **Copy this row into a new row** block on the Game data page. The block shows the template's own values, sends only the ones you change, and says in one line that the game needs a cook.

**Test.** `RowAddTests` (6): a missing template, a name that is taken, a read-only value and a write in the game's table folder are refused; a real new enemy row reads back with its new values, keeps the template's class, and leaves every other row equal; a dry run keeps nothing.

---

## 11g. Phase 79, built in part: a music track is measured, and the swap is refused

**What it does.** `cvr music check --game <folder> --track DOS_DarkChapel` reads one music package and reports the numbers, then answers the only question that matters: can this build replace the audio? The answer for this game is no, and the sentence carries the numbers that show why.

**Measured on his source project.**

| What | Number |
| --- | --- |
| `Content/Sound/Music/DOS_DarkChapel.uasset` | **13,335,456 bytes** |
| the WAV header inside it, at offset 10,140 | 2 channels, 16 bits, 44,100 Hz |
| the bytes that header declares | **18,560,000** bytes of PCM |
| the bytes the package stores | **13,325,272**, at 8.00 bits per byte, 0.44 % zeros |
| an Ogg stream inside it | **no** |
| replace | **refused**, in one sentence with those numbers |

**What is not built, and why.** The phase also asks for a track swap when one can be built. It cannot: the stored bytes are compressed by the game's own encoder, and a new track of another length would move every size and offset around it. That is item 2 of `BLOCKED.md`, and its one step is the game's own audio encoder.

**Two faces, and the one that is missing.** `cvr music check` and the tool `music_track_check` (**37 tools**). The command exits 1 and the tool says the swap is refused, so nothing downstream can report a track as replaced. The page's Sound view does not carry this check yet: it shows which track a room plays, and a track check block there is not built. So this is the one phase of part three with a command and a tool but no button, and it is written here rather than hidden.

---

## 12. The decision, answered

**His answer: no Unreal Engine install, and he is not the game's author. Both tracks are out. Settled.**

So the wall in section 1 stands for every phase that needs a cooked asset, and `BLOCKED.md` now carries it as a limit: a new character, enemy, weapon, ability or item class needs a cooked asset, and with no editor and no author change there is no path. **The one step that would lift it is a mod folder in the game, and that is the author's call**, not his and not this toolkit's.

The no-cook track does not wait on it: 68 and 69 are built and land. The next useful thing is the one place a shipped-game file can still be overridden — the stored files in the game's own pak.
