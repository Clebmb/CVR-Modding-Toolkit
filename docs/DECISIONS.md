# Decisions

One page per decision that shapes the toolkit, newest last. Each says what was
chosen, what was measured, and what is still unproven.

## D0 — A layout made from nothing counts its rooms only when it is complete

**Chosen:** `AREA_ROOM_COUNT` fires only when a layout holds rooms in **every**
shipped area (MET, UMZ, DAC, END, STR). A map that is being built in two or three
areas gets no count warning, so a small scratch map can validate to zero errors
and zero warnings, and `layout import` will write it.

**Why:** the rule was written for a full replacement of `MAP_000`, where one
area missing rooms is a mistake worth a warning. A new layout starts with no
rooms at all and is built one area at a time; applying the full-map rule there
reports the map's whole growth as a defect. The gate keeps the original check for
the case it was written for and stops it from punishing a new map.

**Measured:** a 6-room map (STR 1, DAC 3, MET 2) made with `layout add` and
`layout pair` validates clean and imports to 108 bytes; the shipped `MAP_000`
still validates clean with all five areas present. `MAP_Base` still gets its
empty-layout warning.

**Unproven:** whether the game itself cares that a custom layout covers every
area. Nobody has run a custom layout in the game yet, so the count rule stays a
toolkit rule, not a game rule.

## D1 — Room assets: the editor plugin writes, UAssetAPI reads (phase 12)

**Chosen:** an Unreal editor plugin will be the only thing that writes a room
package (`.umap`). Everything that reads a room — the CLI, the API, the page, the
agent tools and CI — reads it in-process with UAssetAPI. The two paths share one
reader in `Cvr.Core.Rooms`, so an actor list from the page and one from the CLI
are the same code.

**Why:** three routes were on the table.

- An editor Python script: writes through the engine, but every run needs an open
  editor, a project and a long startup, and it cannot run in CI.
- An editor plugin: writes through the engine, keeps the package's own
  serialisation, can report what the engine normalised, and is the only route
  that can cook. Needs the editor, so phases 13–14 stay human-in-the-loop.
- `UAssetAPI` writes: no editor, works in CI, but it re-serialises the whole
  package with a third-party writer, and nothing guarantees the engine reads it
  back the same way.

Reads do not have that risk, so they live in core. Writes keep the engine as the
authority, which is what "if writes are not safe, room editing stays
editor-only" in the roadmap protects.

**Measured, 11 December 2026, game 0.5.1, `UAssetAPI` 1.1.0:**

| What | Result |
| --- | --- |
| `DAC_000.umap` | 68,461 bytes, 109 exports, 133 imports, 390 names |
| Actors found | 16, from the objects with a `RootComponent` |
| Classes | 9 kinds: 4 small candles, 3 enemies, 3 room layers, 1 large candle, 1 chest, 1 moving platform, 1 player start, 1 save station, 1 brush |
| Example | `BP_SaveStation_C_1` at (1088, 0, 128) |
| Read time | 19–55 ms in the page, 213–318 ms in the CLI (cold start) |
| Write back + byte compare | **identical, 68,461 bytes, same actors** |
| Write time | 24–66 ms |

So a UAssetAPI read then write of this package is byte-for-byte lossless. That is
one small room package, not the whole game: the check runs on every room on
request (`cvr room check`, `POST /api/room/check`), so a package that does not
survive will say so before anyone edits it.

**What this does not prove:**

- That the engine loads a package written by UAssetAPI. The check compares bytes,
  which cannot show whether the engine accepts them; only a launch can, and no
  Unreal editor is installed on this machine (`C:\Program Files\Epic Games` is
  empty).
- That a package edited (not merely rewritten) keeps working: changing an actor's
  transform or adding one exercises table and name changes the identical-write
  path does not.
- That every room package is this well behaved. 16 actors in one package is a
  small sample; larger packages with blueprints, sublevels or cooked data may
  differ.
- Cooking and packaging: only the editor can do that, which is the other reason
  writes stay there.

**How the actor is found:** an actor is an export with a `RootComponent` object
property. Its place comes from that component's `RelativeLocation` and
`RelativeRotation`, which `UAssetAPI` 1.1.0 keeps inside `StructPropertyData.Value`
as `VectorPropertyData` and `RotatorPropertyData`. The `BP_RoomLayer` and
`Brush` exports are actors too and are listed, because a room edit has to know
about them.

## D2 — The saved import is used only when it is the cheaper side (phase 11)

**Chosen:** keep the saved copy of each open layout, and at open take the cheaper
of the two: read the layout fresh, or read the saved copy. The copy is used when
the layout is 64 KB or more, or when the times measured at import say the copy is
no slower. Otherwise the file is read. The page says which one was used and why
in one line.

**Why:** at the sizes measured the copy was slower (24–30 ms cached against
22–35 ms fresh, plus 91.8 KB of workspace), so the original rule "always use the
copy" made a normal open slower. The times are measured at import, where both
sides are paid anyway: the conversion is the read, and the copy is parsed once to
time it. The numbers are kept in the import stamp, so a restart still knows them.

**Unproven:** no layout in this game is 64 KB or larger (the biggest is 2,128
bytes, `MAP_001` with 122 rooms), so the large-layout branch has only been tested
with a synthetic size, not a real file. If a bigger layout appears, the rule
already covers it.

## D3 — Room art waits for one image this build can read (phase 13A)

**Chosen:** show the art the packages already hold, and show nothing where they
hold nothing this build can decode. Each layer of a room is reported with its
size or with the reason it has none; no colour, rectangle or placeholder stands
in for art.

**Why:** a room's background and foreground are Paper2D tile maps whose tiles
come from one sheet, and the sheet is a cooked texture. The package keeps the
tile grid (the cells and their indices are readable), and the tile set keeps the
sheet's size (1350 × 576 for `TS_DAC`), but the pixel data is Oodle Texture
output. UAssetAPI and CUE4Parse 1.2.0 both load the package and both report
`PF_Unknown` with no mips, because the game writes one file per package with no
`.uexp`. The sheet's PNG signature that first looked promising is a byte pattern
inside compressed data, not an image: its chunk header is nonsense.

**Unproven:** whether the engine's own cooked pixels can be read with a newer
decoder. If a PNG of `TEX_Tileset_DAC` and `TEX_Tileset_DAC_Emissive` (or the
editor's own export) arrives, `TileMapArt` composes the layers with no other
change; the cache, the API and the page are already built for it.

### D3a — The Oodle route, checked (12 December 2026)

**Found:** nothing to call. The game folder is the Unreal project, not a build:
no `.exe`, no `.pak`, no `.ucas`/`.utoc`, no `.uexp` or `.ubulk`, and no
`oo2core_*_win64.dll` anywhere inside it. The only binary is the editor plugin
`Plugins/SpriteTools/Binaries/Win64/UnrealEditor-SpriteTools.dll`, which has no
Oodle export. The engine folder the project names
(`%LOCALAPPDATA%\UnrealEngine\5.4`) holds only `Saved/Config`, so there is no
engine `oo2core` DLL on this machine either. The function that refused is
therefore not one function but the whole route: there is no Oodle decoder to
call, so `OodleLZ_Decompress` was never reached.

**What does decode:** 27 texture packages in `Content` keep a real PNG (an
`IHDR` chunk of length 13), all small UI and effect sprites: `TEX_Star` 7×7,
`TEX_HealthBar` 64×3, `TEX_ChainLink` 6×130, `TEX_PlayerIcon_Inner` 4×4. Every
tile sheet, every object sprite such as `TEX_Chest_Brown`, and every candle
texture is cooked with no PNG. So the sheets are still blocked, and so are most
scene objects.

**Used instead:** the actor image path. A room names an actor class, the class
package names a sprite, the sprite names a texture, and that texture is cut out
when it has a PNG. `DAC_018` has two `BP_FallingSpike_C` actors and their real
6 × 130 chain sprite draws on the map; the other eight classes of the room say
why they have no image. `DAC_000` has 9 classes and none of them decodes.

**Unproven:** whether a shipped build of the game would put an `oo2core` DLL
next to the executable. If the owner has the installed game, one DLL plus its
`OodleLZ_Decompress` export would open the sheets; the tile compose path is
written and waiting.

### D3b — The wider Oodle search, and what it found (12 December 2026)

**Searched the whole machine, by name, for `oo2core*` and for `*oodle*`:**
`C:\Program Files`, `C:\Program Files (x86)`, the user profile (`Documents`,
`Downloads`, `AppData\Local`, `AppData\Roaming`), `C:\Games`, the Steam library
at `C:\Program Files (x86)\Steam\steamapps` (Garry's Mod and Left 4 Dead 2, both
Source engine), `C:\Tools`, `C:\ProgramData`, and the root of `C:`.

**Found: zero `oo2core_*_win64.dll`.** The only Oodle files are a NuGet managed
wrapper (`Oodle.NET` 2.1.0, 9.7 KB, no native code and no export table) and two
Microsoft breadcrumb entries for it. There is no Unreal Engine editor install:
`%LOCALAPPDATA%\UnrealEngine\5.4` holds only `Saved\Config`.

**The candidates that were tested, one by one:**

| File | Version | Exports that mention Oodle | `OodleLZ_Decompress` call |
| --- | --- | --- | --- |
| `C:\Games\CVR\CVR\Binaries\Win64\CVR-Win64-Shipping.exe` (133.5 MB) | shipped 29 Oct 2026 | 277 exports, **0** Oodle | not possible: no such export. The string `OodleLZ_Decompress` appears 14 times in the file, so Oodle is linked into the executable, not exported. |
| `Plugins\SpriteTools\Binaries\Win64\UnrealEditor-SpriteTools.dll` | editor plugin | 4 exports, **0** Oodle | not possible |
| `Oodle.NET.dll` (NuGet 2.1.0) | 2.1.0 | managed, no export table | not possible: it is a P/Invoke wrapper around a DLL that is not here |

No block from `TEX_Tileset_DAC`, `TEX_Tileset_Collision_Build` or
`TEX_Chest_Brown` was decoded, because there was no function to call. The
shipped build's own content is in `CVR-Windows.ucas` (617.7 MB) and is compressed
the same way, so it does not help either.

**The one-line unblock:** one `oo2core_<n>_win64.dll` of the version the game was
cooked with (2.9.12), from an installed Unreal Engine 5.4 build or from a shipped
Unreal game that ships it. `TileMapArt` and `SpriteArt` already call the PNG path
and the compose path; only the decoder is missing.

## D4 — Room properties are edited on the source project, not the shipped build (phase 22)

**Found, 12 December 2026:** the shipped build at `C:\Games\CVR\CVR` holds
`Content\Paks` and nothing else; its room maps are inside `CVR-Windows.ucas`. The
loose `.umap` files are in the source project, `C:\Users\User\Documents\CVR`, and
those are the files the toolkit reads and writes. So a property edit is proved
against the source project.

**Chosen:** read and write the properties of a loose room package, on a copy, with
the same copy-and-read-back rule as an actor move. Show every property the package
holds, with the game's own name and a plain label. Mark a value this build
understands as writable; list anything else and say it is read only.

**Measured:** `DAC_000` has 16 actors. `BP_ItemChest_C_1` holds 23 properties, 11 of
them writable; `BP_EnemyPlaceholder_C_6` holds 15, 9 writable. Setting
`DefaultWeight` from 2 to 3 wrote a 68,461-byte copy, unchanged in size, with all
16 actors in place and the new value read back. Setting the chest's `EventFlag`
from `DAC_000_Item_0` to `DAC_000_Item_7` made the file 23 bytes longer and moved
19,334 bytes in total, because a longer name changes the package name table; the
read-back found the new name and the same actors.

**Unproven:** that the engine loads a package this toolkit wrote. The read-back
proves the bytes parse, not that Unreal accepts them, and no editor is installed
here. A shipped build would also need the package cooked, so installing a loose
`.umap` into `Content\Paks` is not offered: the install step copies a package into
`Content\Level`, which the shipped build does not read.

**What would settle it:** one launch of the game with an edited room package in a
development build, or an owner who wants the editor plugin route for the shipped
build. **[HUMAN]**

## D5 — A placed copy comes from a class the room already holds (phase 24)

**Chosen:** placing a thing copies an actor that is already in the room, and moves
the copy to the place a person clicked. Another room gets a copy only when it
already holds an actor of the same class. When it holds none, the page refuses
with the class name and asks for a room that has one.

**Why:** a new actor needs its class and every part import added to the package,
and a new import is not something this build writes. Copying an export that is
already there keeps every reference inside the package it was copied from, which
is the one case the read-back check can prove.

**Measured:** a copy of `BP_ItemChest_C_1` at `(512, 0, 2048)` took `DAC_000` from
16 actors to 17 and from 68,461 to 71,257 bytes; the other 15 actors read back
unchanged. `DAC_001` holds no `BP_ItemChest`, so a place there is refused with
`no_template` and the class name.

**Unproven:** that the engine loads a package this toolkit wrote. The check reads
the bytes back; it cannot show that Unreal accepts them, and no editor is here.

**What would settle it:** one launch with a placed copy in a development build
**[HUMAN]**, or an import writer, which is a bigger job than this phase.

## D6 — The person's own content lives in the toolkit's folder, not the game's (phase 25)

**Chosen:** packs, textures and scripts are kept under the toolkit's state folder
(`%LOCALAPPDATA%\CvrModdingToolkit\content\...`, or `<state>\content\...`). A remove
moves the item to a `.removed` folder inside the same shelf, so it can come back.

**Why:** the map editor must not write into a game folder without a backup and a
stated change. A shelf is a place to draft and keep work, so it sits outside the
game. A remove that keeps a copy costs disk space and prevents a lost file from a
misclick.

**Measured:** `CVR.png` (192×192, 43,417 bytes) and `pack-demo` (2 files, 43,565
bytes) on a temp shelf; a duplicate add is refused by name; a remove left the copy
at `.removed\20261212-162402-CVR.png` and the shelf held 0 items.

**Unproven:** that a pack on a shelf installs cleanly into a game. `cvr mod
install` still takes layout files only, so a pack with a room or a texture has no
path into the game yet.

**What would settle it:** an install path for a room package or a texture, which
needs the cooked-package question (D4) answered first.
