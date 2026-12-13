# Blocked

Written 12 December 2026, at the end of phases 21 to 28. Simple words. Every
number here was measured on this machine today, except where a line says otherwise.

## Summary

| Phase | What it is | State | The number that proves it |
| --- | --- | --- | --- |
| 21 | Hooks for C# mods | built; the game does not call it | 5 events fired, 4 changed, 0 errors; damage 10 → 5 |
| 22 | Property editor | built | chest 23 properties, 11 writable; `DefaultWeight` 2 → 3 read back |
| 23 | Drops | built, 2 things marked | tables hold 13, 11 and 6 rows; `Potion` 27 → 30 in 3,000 bytes |
| 24 | Placement | built, 1 limit | `DAC_000` 16 → 17 actors, 68,461 → 71,257 bytes |
| 25 | Tabs for your own content | built, 3 things marked | png 192 × 192, 43,417 bytes; pack 2 files, 43,565 bytes |
| 26 | Mod installer with undo | built, 1 limit | 500 bytes written, 100 bytes after the undo |
| 27 | Changes view | built, 1 limit | 1 change, then 0 after one revert |
| 28 | Seed browser | built, the order is unproven | `my-run-7` picks `MAP_Base.cvr`, seed 455518639 |

**8 of 8 phases are built.** **342 tests pass, 0 fail.** **12 things are marked
rather than claimed**, and they are listed below.

**The page was looked at on 12 December 2026.** A headless run took 10 pictures
with Playwright's own Chromium (your Edge was not opened): the tab bar, Packs,
Textures, Scripts, the Properties panel on a chest, Drops, a placed copy, Changes
with a real diff, Seeds with its order line, and Mods with Undo. They are in
`docs/shots/`. The run also found two real faults, which are fixed: the shelves and
the page read different folders, and the saved order of a kept seed was lost when
the file was read back.

## Needs game data

**4 items.**

1. **Art decode.** The toolkit needs `oo2core_win64.dll`, version 2.9.12, to
   unpack the game's textures. It is not here. No art is faked and no placeholder
   is drawn. Name: `oo2core_win64.dll` 2.9.12. Phases 49 and 50 read one texture each (`TEX_EnemySpawn` 31,862 bytes, `TEX_DeathSigil` 17,554 bytes) and both carry the same `OodleTextureSdkVersion` 2.9.12. This also holds the map click: a
   click becomes a place only when the room's world size is known, and the size
   comes with the room art. Until the file is here, **Place a copy** and **Move the
   picked one** stay off with that reason, and **Copy actor** writes a copy at a
   place you type. A shot shows this.
2. **Which enemy drops which item.** No data table read holds that link. The
   enemy placeholder holds `DefaultSpawn` and `DefaultWeight`; the drop table holds
   one weight per item. So the room view draws no drop marker, because a marker
   would be a guess.
3. **The seed pool order.** The seed rule is read and works. The order in which
   the game lists the files in `Maps` is not measured, so `orderProven` stays
   false. One game run with a known seed settles it.
4. **Rooms and tables in the shipped build.** `C:\Games\CVR\CVR\Content` holds
   only `Paks`; the maps are inside `CVR-Windows.ucas`. There is no loose file to
   read or write there. All room and table work is done on the source project at
   `C:\Users\User\Documents\CVR`.

## Needs your mouse

**3 items.**

1. **Judge the look.** Six tabs exist: Map editor, Packs, Textures, Scripts,
   Changes, Seeds. I took 10 headless shots and fixed what they showed. A picture
   is not a person's eye: say whether the page feels as finished as the map.
2. **Place an actor and install a room copy in a development build.** The checks
   read the bytes back; only the engine can say it accepts them.
3. **Install a mod into `C:\Games\CVR` and press Undo.** I ran this on a temp game
   folder only. Nothing was written into `C:\Games\CVR` at any point.

## Needs a decision

**3 items.**

1. **The loader: A, B, C or D.** Everything that is not a layout needs a little
   code in the game. This is your call, and it is still open.

   | | What you add to the game | What a mod can hold |
   | --- | --- | --- |
   | A | nothing | layouts only, for ever |
   | B | about 80 lines: read `Mods` at start, plus one console command | several layout mods, a load order, an on/off switch |
   | C | B, plus mounting a mod's content (150 to 250 lines, and a `.pak` for the shipped build) | new assets: maps, textures |
   | D | C, plus data rows for items, enemies, text and sound (days of work, a schema) | real content mods |

   My advice stays **B**: it is the cheapest step that makes the mod folder mean
   something, and it keeps this toolkit honest about what it can install.

2. **Where a drop table copy should go.** A drop copy is written to the edits
   folder today. There is no install path for a `.uasset`, and the shipped build
   keeps its tables inside `Paks`. Does a drop copy stay a draft, or does the
   toolkit learn to pack one?

3. **Whether a pack on a shelf should install into the game.** A pack can be added
   to its shelf, opened and removed. It cannot be installed, because only `.cvr`
   layouts have an install path today. That needs choice C above.

## The 12 things marked rather than claimed

1. No drop marker in the room view (23).
2. No chance rule for `DropRatio`: it is a weight, and nothing says what it weighs
   against (23).
3. No install for a drop table copy (23).
4. Another room needs an actor of the same class to copy; no new class is added to
   a package (24).
5. No picture preview on the Textures tab (25).
6. No install from a shelf (25).
7. No search or sort on a shelf (25).
8. An undo goes back to the game's own file, never to another mod (26).
9. A single-room revert covers an added room, a moved room and a save flag; other
   fields and removed rooms need **Revert the whole layout** (27).
10. The seed pool order is unproven (28).
11. The loader is not written, so hooks, new assets, new items, new enemies and new
    text cannot reach the game (21 to 28).
12. A click on the map cannot place a copy until room art decodes, because the
    room's size comes with the art (24, 25). The two click buttons say so and stay
    off; the typed place works.

## Final numbers

- Phases built: **8 of 8**.
- Tests: **342 pass, 0 fail** (276 core, 55 HTTP, 11 MCP).
- Page: builds with `tsc --noEmit` and `vite build`.
- Pictures: 10 in `docs/shots/`, taken headless by `npm run shots` on the source
  project. No game folder was written to.
- Commits this run: `3e326f6`, `df08aaa`, `35dea5b`, `c46e23f`, and the commit that
  carries this file.
- Nothing was tagged, released or published.
- `C:\Games\CVR` was never written to. Every write went to a temp folder or to the
  toolkit's own edits folder, with a `.bak` first.
## Part two, 13 December 2026

**27 of 39 new phases are built**, and 62 is built in part: 29 (room sheet), 30 (layers), 31 (starts
and door links), 32 (collision), 37 (patrol), 40 (enemy drop pool), 51 (flipbook frames), 54 (where text shows), 43 (flag pairs), 44 (progression graph), 45 (item graph), 59 (pack v2), 62 (backup and restore), 34 (enemy sheet), 35 (placement palette),
36 (spawner rules), 46 (music sheet), 47 (sound assignment), 52 (string editor),
53 (locres), 38 (item sheets), 39 (drop grid), 41 (chest sheet), 42 (container rules),
55 (save reader), 63 (validation rules), 64 (install gate) and 65 (MCP tools for
the panels that exist). The other 11 are planned, 33 is blocked and 48 is refused in `docs/ROADMAP.md`, and none
of them is claimed here. Phase 33 (room art) waits on one file: its sheet is Oodle
Texture 2.9.12, and nothing here unpacks that. Phase 48 (track replacement) waits on the
game's audio encoder: the package stores compressed audio, so a swap would be a re-cook.

| Phase | What it is | State | What it needs |
| --- | --- | --- | --- |
| 49, 50 | Art browser, sprite replace | blocked | `TEX_EnemySpawn` 31,862 bytes and `TEX_DeathSigil` 17,554 bytes both hold `OodleTextureSdkVersion` 2.9.12 with `CompressionSettings` 0, so both wait on the same `oo2core_win64.dll` 2.9.12 as phase 33. No preview was drawn. |
| 48 | Track replacement | not built | `DOS_DarkChapel.uasset` is 13,335,456 bytes with a WAV header at 10,140 that declares 18,560,000 bytes of 16-bit stereo PCM at 44,100 Hz; the package stores 13,325,272 bytes at 8.00 bits per byte, and no `OggS` stream is inside it. So the audio is compressed with a codec this build cannot name or encode, and a new track would move every size after it: a re-cook, not a swap. `MusicTracks.Replace` refuses with that sentence and writes nothing. |
| 33 | Room art | blocked | `DAC_000_BG1` reads, and its sheet `TEX_Tileset_DAC` is 1350 × 576 pixels, 18 × 18 per tile, with no PNG inside; the pixels are `OodleTextureSdkVersion` 2.9.12. Put `oo2core_win64.dll` 2.9.12 in the folder that holds `cvr.dll`. |

| Phase | What it is | State | The number that proves it |
| --- | --- | --- | --- |
| 29 | Room sheet | built, 3 things marked | 119 rows; `DAC_000` holds 5 values; `RoomWidth` 2 → 3 in a copy, every other value unchanged |
| 30 | Layers | built, 1 thing marked | 3 layers in `DAC_000`; `BP_RoomLayer_C_1` x 32 → 48 in a copy, the other two stay put; the gate now reads 113 room packages for chests, so `CHEST_FLAG_EMPTY` is a real answer |
| 31 | Starts and doors | built, 2 things marked | `DAC_000` start `PlayerStart_3` at (512, 0, 220) and 3 door links; a copy gets `PlayerStart_3_copy` at (100, 0, 200); `ROOM_START_MISSING` passes on all 113 packages the gate reads |
| 35 | Placement palette | built, 2 things marked | 3 placeholders in `DAC_000` (`Skeleton`, `Valkyrie`, `Skeleton`), 73 enemy names; a copy gets `Ghoul` at (100, 0, 200) with the other three unchanged |
| 36 | Spawner rules | built | 9 rows; `Zombie` 500/5 and `MedusaHead` 300/400/8; `SpawnRadius` 500 → 600 in a copy, the game keeps 500; `SPAWNER_ENEMY_UNKNOWN` passes on all nine |
| 46 | Music sheet | built, 1 thing marked | 69 rows, 225 writable values; `BGM_DarkChapel` wave `DOS_DarkChapel`, loop 745472 to 4640001; `LoopStart` + 1024 in a copy with the game unchanged |
| 32 | Collision | built, 2 things marked | `DAC_000_FG`: 48×28 of 16×16, thickness 64, 327 colliding cells, TS_Collision 8×8 with 51 shapes; a copy with no change has the same SHA-256; thickness 48 written and read back, the game unchanged; a room with no foreground map, a thickness out of range and a copy over the game refused |
| 37 | Patrol | built, 1 thing marked | 12 trees name a patrol and read in 195 ms; `BT_FleaMan` holds `BTT_FleaManPatrol_C_0` with HighJumpRate 0.3, HighForwardRate 0.7 and two ranges; the shared `BTT_MoveForward` gives MovementRate 1; a read leaves the tree's SHA-256 unchanged; a folder with no `Content` refused with a sentence |
| 40 | Drop pool | built, 1 thing marked | 13 rows, 10 with a `DropRatio`, 114 in all: Potion 27 (23.7%), PotionSuper 3 (2.6%); `BaseItemDropRate` 0.05 and `GoldenItemDropRate` 0.5 on `BP_Enemy`; the candle groups hold 256, so a ratio is a weight, not a percent; a game with no pool refused with a sentence |
| 51 | Flipbooks | built, 1 thing marked | 874 books; `FB_DeathSigil` is 12,353 bytes with 5 frames, `SP_DeathSigil_0` to `_4`, each runs 1; no frame rate in the file; the sheet `TEX_DeathSigil` keeps no PNG and is Oodle Texture; a name with no file, a folder with no `Content` and a package that is not a book refused with a sentence |
| 54 | Where text shows | built, 1 thing marked | `MenuText_Save` is "Save" in `ST_SystemText` and shows in `UW_GuideEntry` (2 times) and `UW_SelectableAction` (3 times), each with the table name beside it; `DT_RichTextStyle` is 1 row with no text field; `ItemName_QuickSlide` shows in no widget and is reported so; a key no table holds refused with a sentence |
| 45 | Item graph | built, 2 things marked | `Potion`: base row (limit 9), kind row `ConsumableParameter` (`EffectValue` 0.1), pool at 27 (23.7%), `ConsumableList` (119); 13 pool rows and 745 save names, 0 without a row; `Knife` names `BP_Knife_C` and its package is found; a pool or a save name with no row is a fault on that card; a candle drop is a pickup, not an item |
| 44 | Progression graph | built, 2 things marked | 10 unlocks and 23 gates; `Height` is `DoubleJump` or `HighJump`, `Height++` needs both, `ThreeStones` needs the three stones; the save holds 10 of 10 in `ProgressionList`, so 23 gates are open, 0 closed, 0 unproven; no gate names an unlock with no row; which door asks for a gate is in no table, so the panel says the save's word, not a door |
| 43 | Flag browser | built, 1 thing marked | the save holds 3 flags (`STR_000_Intro`, `FIRST_GAME_START`, `END_000_Item_2`); `STR_000_Intro` pairs with `BP_STR_000_Intro` and `GM_Main`; 2 are in the save with no asset and 4 are named by an asset and not set; `DT_LogicParameter` is 229 rows with 0 flag fields; a game with no save refused with a sentence |
| 53 | Locres | built, 2 things marked | 1,412 keys in 3 namespaces, 78 shared texts; a copy with no change has the same SHA-256; one text split from its sibling and read back; cut, magic, version 2 and hash mismatch refused; the 1,412 texts equal the string tables |
| 52 | String editor | built, 1 thing marked | 1,307 + 103 + 2 real keys in file order; a copy with no change has the same SHA-256; `MenuText_Save` → `Continue` read back, other keys equal; a cut file, a bad count and a wrong header refused |
| 47 | Sound assignment | built, 2 things marked | 119 rooms and 69 tracks; `DAC_000` `BGM_DarkChapel` → `BGM_LostVillage` in a copy, 119 rows and the game unchanged; 65 tracks unused, 8 rooms with no track |
| 34 | Enemy sheet | built, 1 thing marked | 73 rows, 1,027 writable values; `Skeleton` holds 18, `MaxHealth` 500 |
| 38 | Item sheets | built | 9 sheets; 745 catalogue rows and 944 kind rows with 0 missing; `LeatherWhip.AttackValue` 22 → 30 in a copy, 153 rows and every other value equal; `strong` refused |
| 39 | Drop grid | built | 13/11/6 rows; a check names `Potion.DropRatio` 27 → 30 and keeps nothing; 3 enemy rows have no ratio and show no cell value |
| 41 | Chest sheet | built, 1 thing marked | `DAC_000` chest `BP_ItemChest_C_1`: flag `DAC_000_Item_0`, facing left true; flag → `DAC_000_Item_9` in a copy, the room unchanged; `MimicChance` is a shape this build does not read |
| 42 | Container rules | built | 6 groups, 11 candle rows, 0 missing; `StrUp.DropRatio` 14 → 16 in a copy with six rows and every other value equal; a `NoSuchHeart` fixture fails the gate |
| 55 | Save reader | built, 3 things marked | `Data0.sav` 101,292 bytes and `System.sav` 1,787 bytes read with no Unreal, both give their own bytes back; 28 and 1 properties; 745 item entries and 6 flags in `Data0` |
| 63 | Validation rules | built, 4 things marked | untouched install: 0 errors, 5 unproven, 0 warnings; 15 rule fixtures, one per rule; a texture 100x128 and a 3x3 room on a 2x2 sheet fail |
| 64 | Install gate | built, 2 things marked | a pending save flag write proved by a temp copy; a bad `MusicId` blocks with 1 error naming `DT_RoomParameter.uasset`, `DAC_000`, `MusicId`; a missing layout leaves the write unproven |
| 65 | MCP tools | built, 1 thing marked | 25 tools, each matched to its CLI route; `table_set` with no `dryRun` returns `dryRun: true`, `written: false` and leaves no file |

**533 tests pass, 0 fail** (439 core, 82 HTTP, 12 MCP). **52 things are marked**
rather than claimed. The page has a **Game data** tab, and these shots show it:
`docs/shots/11-game-data-rooms.png`, `12-game-data-enemies.png`,
`13-game-data-saves.png`, `14-game-data-save-items.png`,
`15-game-data-save-system.png`, `17-game-data-gate.png`,
`18-game-data-gate-blocked.png`, `19-items-weapons.png` and
`20-drops-grid.png`, `21-chests.png`, `22-containers.png` and
`23-layers.png`, `24-starts.png`, `25-placements.png`, `26-spawners.png`, `27-music.png`, `28-sound.png`, `29-text.png`, `30-locres.png`, `31-collision.png`, `32-patrol.png`, `33-drop-pool.png`, `34-flipbooks.png`, `35-text-shows.png`, `36-flags.png`, `37-unlocks.png` and `38-items.png`.

### The marks (13 to 26)

13. **A value a row does not hold cannot be added.** A room row holds only the
    values it sets: `DAC_000` has no `RoomType`, and `Transition` has no
    `RoomWidth`. The sheet hides a name the row does not hold. The panel says so.
14. **An enum and an array are read only.** `RoomType` is an enum and `DoorList`
    is an array; this build reads both and writes neither.
15. **No install for a table copy.** A set writes a copy in the toolkit's edits
    folder. There is no install step for a `.uasset` table yet (phase 60).
16. **Whether `DT_RoomParameter` is read at runtime is unproven.** The table is
    read and written, but no game run has shown the engine using the changed row.
    That needs a development build and your mouse.
17. **A row cannot be added or deleted.** Only a value of a row that is already
    there can change.
18. **The other 36 phases are planned, not built.** Layers, starts, collision,
    art, items, chests, flags, audio, text, save writing, packing, validation and
    the MCP tools are named in the roadmap with a test each.
19. **Nothing writes a save.** Phase 55 reads and says so in the panel; the reader
    can write the bytes back, the page has no button for it, and no save file is
    opened for writing, so there is no `.bak` to make. That waits on phase 56.
20. **`RandomRooms` and `PlayTime` are not read.** `RandomRooms` is a map of
    `SDynamicRoomParameter` and `PlayTime` is a `Timespan`; both are kept byte for
    byte, listed as not read, and the round trip covers them. No value is guessed.
21. **These two saves hold no `HiddenWalls` property.** The name appears as one of the four `GuideUnlocks` entries in `System.sav`; the flags list shows it there, and the panel says the property itself is absent.
22. **A chest flag's logic row is unproven.** `END_000_Item_2` is in the save, and `DAC_000_Item_0` is the only `_Item` flag name the plan pairs with a room, but neither has a `DT_LogicParameter` row. The rule says it cannot tell; it does not call the chest clean or broken.
23. **The gate does not read the foreground tile maps.** A rule on their thickness is real, but one room takes about 0.1 s and a layout names 113, which took the gate from about 2 s to 15 s. The thickness is checked where it is changed, by the Collision panel and its **Check only** switch. The tile shapes and the layer collision flags are read, not written.
24. **The locres file and the string tables cannot be told apart by the game.** Both hold the same 1,412 keys and the same texts today, and this build cannot tell which one the UI shows. The gate holds them equal and warns when they differ. Only locres version 3 is read; version 2 and the legacy form are refused.
25. **String keys and requirements are unproven.** Phase 52 reads the three string tables, so the 1,412 keys are real, but no table this build reads names a string key: rooms name a track and chests name a save flag, both checked by their own rules. No table this build reads names a requirement either. Both rules list themselves as unproven on every run, and the gate says which of the two reasons stands.
24. **Two enemy classes are unproven.** `Death` and `Death2nd` hold no `SpawnClass` path this build can read, so the class rule says so instead of passing them.
25. **The gate proves a temporary layout, not an install.** No install step exists yet (phases 60 and 62), so the gate says what would be written and proves the copy; it does not put anything in the game folder.
26. **An MCP set keeps nothing unless asked.** `table_set` is a dry run by default; a kept copy needs `dryRun: false` and an `output` outside the table folder.
27. **`MimicChance` is not read.** A chest's mimic chance is a shape UAssetAPI reports as `other` with no value. The chest card says so and never writes it; no rule guesses at it.
29. **Room art waits on the Oodle library.** Every room art layer reads: `DAC_000_BG1` is a tile map on `TS_DAC`, `TS_DAC` imports `TEX_Tileset_DAC`, and that package holds its 1350 × 576 pixels as bulk data compressed with Oodle Texture, version 2.9.12. No `.png` is inside it. **Do this one thing:** put `oo2core_win64.dll` version 2.9.12 in the folder that holds `cvr.dll`. That one file also unblocks every flipbook picture: a flipbook's frames read today (phase 51), but each frame is a sprite over a sheet like `TEX_DeathSigil`, which keeps no PNG and is compressed the same way. The version must match, because Oodle refuses a block from another version. Until then the **Room art** view says so in each layer, and draws no box. Recorded in the phase 33 row, with the size, the format and the version.
30. **`DropRatio` is a weight, and the pick is unread.** The ten ratios add to 114, so Potion is 27 of 114 (23.7%), not 27%. The pool's own function keeps `TotalDropRatio` and `CurrentDropRate` and holds no `100.0`, and the candle groups hold 256, so nothing here is a percent. What the comparison does is bytecode this build does not read: the panel shows a share, never a chance, and a game run with a counted drop is what would prove the frequency.
31. **Most texts are shown by code, not by a widget.** The widgets name some keys: `MenuText_Save` is in `UW_GuideEntry` and `UW_SelectableAction`. `ItemName_QuickSlide` is a real key and no widget names it, because the game's code shows it. The **Where** view reports what it finds and says when it finds nothing; it does not claim a key is unused.
32. **A music track cannot be replaced here.** `DOS_DarkChapel.uasset` is 13,335,456 bytes: a WAV header at 10,140 declares 18,560,000 bytes of 16-bit stereo PCM at 44,100 Hz, and the package stores 13,325,272 bytes that are 8.00 bits per byte with no `OggS` stream. Those bytes are compressed with a codec this build cannot name, so a replacement needs the game's encoder and a rewrite of the sizes around it. The phase is not built, and no waveform was drawn, because a picture of compressed bytes is not the music.
33. **An item answers what it is and what uses it in one card.** `Potion` is a base row with limit 9, a `ConsumableParameter` row with `EffectValue` 0.1, a pool row at 27 of 114 (23.7%) and a place in `ConsumableList`. `Knife` names `SpawnClass` `/Game/Character/Player/Soma/Weapon/Knife/BP_Knife`, which is a package that is there. A name a pool or a save list holds with no row is the fault that breaks a run, and it is on that name's own card. A candle drop is a pickup, not an item.
33. **A requirement is a list of ways, and a way is a list of unlocks.** `Height` is `DoubleJump` or `HighJump`; `Height++` needs both; `ThreeStones` needs the three stones. The save answers a gate from `ProgressionList`, not from `EventFlags`, and holds 10 of 10, so every gate is open. Which door asks for a gate is in no table: `DT_LogicParameter` names rooms and a `map` target, so the panel gives the save's word and nothing more. A gate that names an unlock with no row shows as unproven.
34. **The logic table holds no flag.** `DT_LogicParameter` has 229 rows and one field, `Target`: a row names a room and a door. The flag pairing is the save against `Object/RoomEvent`, where an asset is `BP_<flag>.uasset`. A flag inside a longer name, like `DraculaStone` in `DraculaThreeStones`, is not a pair, and a test holds that.
33. **Patrol is read, never written.** The numbers of a patrol task are blueprint defaults in a `BTT_*` package, and this build writes no blueprint. The **Patrol** view says so at its foot. A tree is only opened when its bytes name a patrol, so a patrol with another name is not seen.
35. **The gate cuts text out of the package instead of parsing it.** Reading the three string tables took 4.9 s, and the gate went to 7 s. The reader now takes the export map only, then cuts the string table's bytes out of the file where the export says they sit: 1 ms to 28 ms per table. The gate is 1.9 s to 2.1 s again with the layout. The reads still prove the same 1,412 keys and the locres still holds them equal.
28. **The gate reads room packages, and says when it cannot.** Phase 30 made the gate read the packages of the layout for chest flags, side by side, so the rule is a real answer. A layout with a package it cannot read, or no layout at all, keeps `CHEST_FLAG_EMPTY` unproven with the count and the first names in the sentence. A layer can be moved but not added, deleted or turned.

`C:\Games\CVR` was not written to. Every write went to a temp folder.
