# Castlevania Remembrance — Modding Framework Roadmap

Status: proposal, not built. This document is the plan for the framework.
Part three — custom assets and the map editor, phases 68 to 81 — is in [`ROADMAP-PART-3.md`](ROADMAP-PART-3.md), with the cook wall at the top and the `.cvr` record layout read byte for byte.
Date: 11 December 2026. Game version: 0.5.1 (`Config/DefaultGame.ini`).
Repo: `github.com/Clebmb/CVR-Modding-Toolkit`, public, MIT. The game stays in
its own repo and is read as a sibling checkout.
Author: written from a full read of this repo, plus the public Map Builder repo.

**Short version**

The game is Unreal Engine 5.4 with a small C++ helper module and a very large
Blueprint codebase. The one moddable, text-adjacent format it already reads from
disk is the run map layout: `Maps/*.cvr`, a 6-byte header plus fixed records.
The Map Builder is a separate MIT Python/Qt app that already edits that format.

Recommendation: one C# core library that owns every format and every change, one
CLI, one local HTTP API, one MCP server and one React UI on top of that same API,
plus a thin Unreal editor plugin for the work that only the engine can do safely.
Do not grow the Qt app; port its data and its rules into the core and keep it as a
reference tool until the new UI reaches parity. 18 phases, first working vertical
slice at phase 6.

Contents

1. The game as it exists
2. The Map Builder as it exists
3. Architecture of the framework
4. Phases
5. Decisions for the owner
6. Work that needs a person at a keyboard
7. Unknowns and risks
8. Goal coverage

---

## 1. The game as it exists

### 1.1 Engine, language, build system

| Item | Value | Evidence |
| --- | --- | --- |
| Engine | Unreal Engine 5.4 (README requires 5.4.4) | `CVR.uproject` `"EngineAssociation": "5.4"`, `README.md` |
| Toolchain | Visual Studio 2022 / 17.8, UBT targets, `BuildSettingsVersion.V5` | `Source/CVR.Target.cs`, `Source/CVREditor.Target.cs`, `Config/DefaultEngine.ini` |
| Runtime module | One module, `CVR`, type Runtime, Default phase | `CVR.uproject` |
| C++ size | 21 files in `Source/CVR`: 9 class pairs plus module and build files, all small helpers | `Source/CVR/*.cpp,*.h`, `CVR.Build.cs` |
| Gameplay code | Blueprints: 10,423 `.uasset` and 116 `.umap` | counted in `Content/` |
| 2D animation | PaperZD | `CVR.uproject` plugin list, `Plugins/PaperZD_5.4` |
| Editor plugins | SpriteTools 1.1 (sprite sheet tool), LowEntryExtStdLib, Landmass, Volumetrics, BlueprintFileUtils | `Plugins/SpriteTools/SpriteTools.uplugin`, `CVR.uproject` |
| Game instance | `UCPP_GameInstance` (C++) is the base; `CVR_Instance` Blueprint is the active one | `Source/CVR/CPP_GameInstance.h`, `Config/DefaultEngine.ini` |
| Startup map | `/Game/Level/Splash` | `Config/DefaultEngine.ini` |
| Packaging | No scripts. `Build/` holds only icons; `Platforms/` only a HoloLens ini stub | `Build/`, `Platforms/` |

The C++ layer is a set of utilities, not the game: navigation rules
(`CPP_GameInstance`), a function library (`CPP_FunctionLibrary`), HUD, player
controller, character, AI controller, list view, spawnable and a root motion
async action. All rules, managers, rooms and UI live in Blueprints.

Packaging detail that matters for mods: `Source/CVR/CVR.Build.cs` adds

```csharp
RuntimeDependencies.Add(Path.Combine(Target.ProjectFile.Directory.FullName, "Maps", "..."), StagedFileType.NonUFS);
```

so the `Maps` folder is staged as loose files next to the build, not inside the
pak. That is the existing, working mod surface. Its exact read path at runtime is
not visible (see 1.4 and risk R1).

### 1.2 How content loads and registers

There are five layers. Each one is a different modding problem.

1. **Engine assets.** Every Blueprint, texture, sound, data table and level is a
   binary `.uasset` / `.umap` under `Content/`, referenced by package path
   (`/Game/...`). Example: `GameDefaultMap=/Game/Level/Splash.Splash`.
2. **Room scenes.** One level per room:
   `Content/Level/<AREA>/<AREA>_NNN.umap`, with optional backdrop and foreground
   sprites (`<AREA>_NNN_BG1..BG4`, `<AREA>_NNN_FG`) and a tileset
   `Content/Level/<AREA>/Tileset/TS_<AREA>.uasset` plus `Texture/` and
   `Material/`. Common collision tiles live in
   `Content/Level/Common/Tileset/TS_Collision.uasset`.
3. **Run layout.** `Maps/MAP_000.cvr`, `Maps/MAP_001.cvr`, `Maps/MAP_Base.cvr`.
   These hold no geometry. They hold one record per room: its name, its grid
   offset on the castle map, and a save-room flag. The game lists the folder,
   reads one file as raw bytes through
   `UCPP_FunctionLibrary::ReadExternalBinaryFile` and parses it in
   `BP_RandoManager.ParseExternalMapData`. The exact path rule is in 1.5.1.
4. **Managers.** Blueprint singletons under `Content/System/Manager/`:
   `BP_RoomManager`, `BP_RandoManager`, `BP_GimmickManager`, `BP_MusicManager`,
   `BP_CameraManager`, `BP_TutorialManager`, `BP_CheatManager`. Saves:
   `Content/System/Save/BP_GameSave.uasset`, `BP_SystemSave.uasset`.
5. **Data tables.** `Content/DataTable/*.uasset` with row structs in
   `Content/System/Struct/S*Parameter.uasset`. This is the registry for
   gameplay data: enemies, items, music, damage, drops, rooms, spawners, logic.

So "registering content" means: create the asset, add a row to a data table,
and reference it from a room or from the layout. There is no manifest, no mod
loader and no scripting language.

### 1.3 Content types and exact formats

| Content type | Where it lives | Format | Tool can write it? |
| --- | --- | --- | --- |
| Run map layout | `Maps/MAP_*.cvr` | `CVRMAP` binary, see 1.5 | Yes, today |
| Layout authoring project | Map Builder `data/base_map.json` (not in this repo) | JSON array, 12 keys per room, see 2.2 | Yes |
| Room scene | `Content/Level/<AREA>/<AREA>_NNN.umap` | UE map package (binary) | Only through the editor |
| Room backdrop / foreground | `Content/Level/<AREA>/*_BG1..BG4.uasset`, `*_FG.uasset` | UE package (binary) | Editor only |
| Tileset | `Content/Level/<AREA>/Tileset/TS_<AREA>.uasset` | UE package (binary) | Editor only |
| Sprites and animation | `Content/Character/`, `Content/Object/`, `Content/Effect/` (3,152 enemy + 1,559 boss + 529 object + 139 effect assets) | UE packages, PaperZD flipbooks and animation sources | Editor only |
| Enemies | `Content/DataTable/DT_EnemyParameter.uasset` + `SEnemyParameter` + per-enemy assets | DataTable rows (binary) | Editor only |
| Items | `Content/DataTable/Item/DT_{Accessory,Armor,Consumable,Food,Progression,Special,Upgrade,Weapon}Parameter.uasset`, plus `DT_ItemParameter.uasset`; row structs `S*Parameter` | DataTable rows (binary) | Editor only |
| Audio | `Content/Sound/{Music,Ambience,Sound,Voice,Class}/` (961 assets); music selected by id string such as `BGM_13thStreet` stored in the layout data; `DT_MusicParameter.uasset` | UE packages (SoundCue / SoundWave / class) | Editor only |
| Text | `Content/StringTable/ST_GameText.uasset`, `ST_ScenarioText.uasset`, `ST_SystemText.uasset`; `Content/Localization/Game/Game.locres`, `.manifest`, `.archive` | StringTable / compiled localization | Editor only (`.locres` is compiled output) |
| Dialogue | `ST_ScenarioText` and `Content/Text/DT_RichTextStyle`, `DT_RichTextImage`; `Game.csv` is only a word-count log (72 lines, `Date/Time,Word Count,en,fr`) | StringTable rows | Editor only |
| Scripts / rules | None. Logic is Blueprints. Rule data: `DT_LogicParameter`, `DT_RequirementParameter`, `ERoomGimmick`, `DT_SpawnerParameter` | UE packages | Editor only |
| UI | `Content/UI/**` (193 assets), UMG widgets | UE packages | Editor only |
| Save data | `Saved/SaveGames/` (gitignored), classes `BP_GameSave`, `BP_SystemSave` | SaveGame object | Game only |

Note a contradiction to resolve with the owner: `README.md` says dialogues are
"never planned", but `ST_ScenarioText` plus the rich-text tables exist. Text
modding may be larger than the README claims.

### 1.4 Binary and asset formats present

| Extension | Count / location | What it is |
| --- | --- | --- |
| `.uasset` | 10,423 in `Content/` | UE package (Blueprint, texture, sound, DataTable, StringTable) |
| `.umap` | 116 in `Content/` | UE level package |
| `.locres` `.locmeta` `.manifest` `.archive` | `Content/Localization/Game/en/` | Compiled localization for English |
| `.csv` | `Content/Localization/Game/Game.csv` | Localization word-count log |
| `.cvr` | `Maps/`, 3 files | Run map layout (custom) |
| `.png` `.ico` | `Build/`, `CVR.png` | Icons and branding |
| `.dll` `.so` `.exe` | `Binaries/`, `Plugins/*/Binaries` | Compiled binaries, gitignored |
| `.uplugin` `.uproject` `.ini` `.cs` `.md` | root, `Config/`, `Plugins/`, `Source/` | Text project files |

Not present: pak files, a bake/cook output, a mod folder, any test, any CI
workflow, any build script.

### 1.5 The `.cvr` format, exactly

From the files themselves and from `save_to_map_patch` / `load_from_map_patch`
in the Map Builder (`main.py`).

```
offset 0   char[6]  "CVRMAP"          magic, no version number
then, repeated until end of file, no count and no terminator:
  uint8   nameLen                     length of the room name
  char[]  name                        ASCII room name, nameLen bytes
  int32   offsetX     big-endian      grid X of the room origin
  int32   offsetZ     big-endian      grid Z of the room origin
  uint8   saveRoom    big-endian bool 1 = save room
```

Record size is `10 + nameLen` bytes. The builder writes with `>B`, `>ii?`.

Room names use two grammars:
`<AREA>_<index>` (for example `DAC_000`) and `Transition.<n>` for unnamed
connection rooms. The bare name `Transition` is the master transition room.
Areas in use: `STR`, `DAC`, `UMZ`, `MET`, `END`. Area codes reserved for future
areas, from the builder's colour table: `GDN`, `DGH`, `TWR`, `CRC`, `SND`, `TOP`,
`PRS`, `MNS`, `LIB`.

Measured files:

| File | Bytes | Records | Breakdown | Save rooms |
| --- | --- | --- | --- | --- |
| `MAP_Base.cvr` | 6 | 0 | header only | 0 |
| `MAP_000.cvr` | 2,040 | 118 | STR 1, DAC 27, UMZ 32, MET 49, END 3, Transition 6 | 11 |
| `MAP_001.cvr` | 2,128 | 122 | STR 1, DAC 27, UMZ 32, MET 49, END 3, Transition 10 | 11 |

Room counts match the level packages on disk exactly (DAC 27, UMZ 32, MET 49,
STR 1, END 3), so a layout file lists every room in the pool. `MAP_000` starts
with `STR_000` at `(0, 0)`, which is the map origin. Bounds are x −18..21,
z −8..17.

What is *not* in the file: room size, doors, music, time limit, gimmicks,
gameplay logic, or the room's asset path. All of that is derived by the game
from the room name. The file is a patch of positions plus a save flag.

### 1.5.1 Where the game looks for the file, and how it reads it

This was an open question (D4). It is answered here from the assets, not from a
person: `UAssetAPI` 1.1.0 parses these UE 5.4 packages completely, including
their versioned property data. The probe is in `research/asset-probe/`.

| Fact | Value | Evidence |
| --- | --- | --- |
| Folder | `Maps` | `Default__CVR_Instance_C`, variable `MapFileDirectory`, default `"Maps"` |
| Extension | `CVR`, no dot | same object, variable `MapFileExtension`, default `"CVR"` |
| Header it checks | `CVRMAP` | same object, variable `MapFileHeader`, default `"CVRMAP"` |
| Base path | the project directory (`GetProjectDirectory()`, plugin `BlueprintFileUtils`) | import table of `BP_RandoManager`; the same table holds `ConvertRelativePathToFull` |
| Discovery | `FindFiles(Directory, FileExtension)`, from the same plugin, which returns every file in that folder with that extension | import table and call imports `CallFunc_FindFiles_*` in `BP_RandoManager` |
| Read | an absolute path into `UCPP_FunctionLibrary::ReadExternalBinaryFile`, then a byte reader over the buffer | `Source/CVR/CPP_FunctionLibrary.cpp`; `CallFunc_ReadExternalBinaryFile_*` in `BP_RandoManager.ParseExternalMapData`, reached from `ReceiveBeginPlay` |
| Parsing | `ParseExternalMapData`, 2.8 KB of graph, runs once at start | export list of `BP_RandoManager` |

The rule in one sentence: the game takes its project directory, adds `Maps`,
lists every file in it with the extension `CVR`, and reads one of them with
`FFileHelper::LoadFileToArray`.

What that means in practice:

- In the editor the project directory is the folder that holds `CVR.uproject`.
  In a packaged build it is the folder that holds the executable, which is
exactly where `CVR.Build.cs` stages `Maps/...` as `NonUFS`. The shipped folder
  is `<game dir>/Maps`, next to the executable, not inside the pak and not
  under `Content/`.
- No package in `Content/` contains the text `MAP_000`, `MAP_Base` or `.cvr`
  (all 10,545 packages scanned), so the game never opens a layout by name. The
  folder listing *is* the pool. That matches the README: "picks randomly from a
  limited pool of hand-assembled layouts".
- Adding a `.cvr` to the folder adds a layout to the pool. Removing one removes
  it. A mod does not need to replace a file.

Not decoded: how one file is picked when the folder holds several, and whether
`MAP_Base.cvr` (header only, zero rooms) is excluded. Both are node defaults in
`BP_RandoManager`, not text. The framework does not need the answer to read and
write layouts, but it does need it to predict a run and to document
installation. Phase 6 measures it with one added file; O1 below tracks it.

Cross-check attempted: no `Saved/Logs` exist in this checkout, so the
`UE_LOG` line that `ReadExternalBinaryFile` prints ("Successfully loaded %d
bytes from: %s") could not be read from a real run.

### 1.6 How good the game repo is as a base

Strengths: the game already reads a loose, custom file from disk, which means a
mod framework does not need to inject code to change layout. C++ is clean and
small. Content is split by area and by role. Names are consistent (`DAC_027`,
`DT_*Parameter`, `S*Parameter`).

Weaknesses that shape the plan: no tests, no CI, no build scripts, binary-only
gameplay code, and the map loader is Blueprint graph, so its rules cannot be
read in a text editor and need a package reader (1.5.1).

---

## 2. The Map Builder as it exists

### 2.1 What it is

`https://github.com/Lakifume/CVR-Map-Builder` — "Portable map editor for the
fangame Castlevania Remembrance". MIT licence. Created 11 October 2026, 2 commits,

version 1.0.0.

Important: **the builder is not in this folder.** This repo contains only its
output (`Maps/*.cvr`) and the game-side reader. The builder lives in its own
repo. Any reuse means vendoring it, with its licence notice.

| Part | Detail |
| --- | --- |
| Language and UI | Python + PySide6 (Qt) 6.10, packaged with PyInstaller 6.16 |
| Size | `main.py` 38.5 KB (one `MainWindow` class), `content/` 10 modules, `helper.py` 3.0 KB |
| Domain classes | `RoomStruct` (name, offsets, size, type, doors, music, time limit, save, no-gimmicks, endgame), `DoorStruct` (offset, direction) |
| Enums | `ERoomType {Normal, Boss, Transition}`, `EDirection {Left, Right, Down, Up}` with opposites, `ERoomTheme` |
| Widgets | `RoomItem` (11.2 KB, draws a room), `MainView` (zoom/pan), `RoomEditDialog`, `AreaEditDialog`, `ColorButton` |
| Data | `data/base_map.json` 49 KB (the full room pool with doors and metadata), `data/road_map.json` 139 KB, `room_icon.json`, `area_color.json` (14 area codes) |
| Assets | Anton font, 22 icons (room icons, save, edit, duplicate, delete, zoom) |

### 2.2 What it does

Two modes. **Developer mode** edits a JSON project (`*.json`) with full room
data. **User mode** edits a `.cvr` patch: rooms can only be moved, and only
transition rooms can be added, duplicated or deleted (the pool comes from
`base_map.json`).

Features: grid canvas with zoom, pan and rubber-band select; drag rooms; add,
edit, duplicate, delete; room dialog for size, doors, music id, time limit, save
flag, gimmick flag, endgame flag; area editor with per-area colours; save-room
tagging; select by type and select save rooms; room search and area search;
completion check that reports reachable rooms, covered surface and matched doors
as percentages from a chosen origin; unsaved-changes prompt; `config.ini` state;
error dialog with traceback.

Rules it encodes, which are the real value: room adjacency and door matching
(`is_room_adjacent`, `door_vertical_check`, `door_horizontal_check`), room-name
grammar and index allocation (`get_room_name`, `get_available_room_index`),
coverage metric, transition-room semantics, area colour table, room icon table.

### 2.3 How good it is

Good: it is focused, it works on the real format, and its geometry rules are
correct and reusable. The room-name and door-matching logic is the part worth
keeping. Icons and colours give the UI an identity.

Not good enough to grow into the framework:

- One 38 KB `MainWindow` that mixes UI, file IO, geometry and state. No seam for
  a headless caller.
- No tests, no CI, no undo/redo, no changelog, one author, two commits.
- No validation beyond what a human sees: overlapping rooms, duplicate names,
  rooms with no matching neighbour door, and missing level packages are not
  checked.
- Qt stylesheets and manual absolute positioning make "beautiful and easy to
  change" expensive. There is no design system.
- Desktop-only, no API, no MCP, no CLI. An agent cannot use it except by
  simulating mouse input.
- Developer mode and user mode are a single checkbox, which is easy to confuse.
- The format has no version byte, so a future change to `.cvr` cannot be
  detected by a reader.

### 2.4 What to reuse

| Reuse | How |
| --- | --- |
| `base_map.json`, `road_map.json` | Vendor into the core as read-only data, with the MIT notice. This is the room pool with doors, music ids and time limits, and it is ahead of the game content (it already knows 14 areas). |
| Adjacency, door matching, coverage | Port to the core as tested functions. Same rules, same results. |
| Room-name grammar, index allocation | Port and test against both `.cvr` files. |
| `ERoomType`, `EDirection`, `ERoomTheme` | Port as core enums. |
| `area_color.json`, `room_icon.json`, icons, Anton font | Reuse as UI assets. |
| Supported Python | Keep the app runnable, pinned, unchanged, as a reference implementation. |

Do not reuse: the Qt window structure, styling, file dialogs, config handling,
or the developer/user mode split as-is.

### 2.5 Recommendation: new UI, ported logic (a clear answer)

**Build a new UI on a shared core. Port the builder's data and rules. Do not
expand the Qt app, and do not rewrite the builder from scratch as a Qt app.**

Reasons:

1. The owner's requirement is that UI, MCP and headless use *the same tooling*.
   Logic inside a Qt `MainWindow` cannot be called by an MCP server without
   duplicating it. Only a separate core satisfies that.
2. The UI must be "beautiful and built so the elements are easy to change". A
   React app with design tokens and schema-driven forms is cheaper to restyle
   than Qt stylesheets and fixed-size widgets.
3. Agents need structured commands and schemas. Qt gives none.
4. Tests are needed for a framework that will touch thousands of assets. A Qt
   monolith resists testing; a core with a CLI is testable on day one.
5. The builder is MIT and small; porting its ~1,000 lines of rules is days of
   work, and the risky parts (format, adjacency) are already understood.
6. Nothing is thrown away: the builder stays usable while the new UI is built,
   and its data files ship inside the core.

Cost of this choice: two tools exist for a while. Mitigation: freeze the builder
after the new UI covers move/add/delete/save (phase 9), then archive it with a
pointer to the framework.

---

## 3. Architecture of the framework

### 3.1 One rule

**Every capability is a command in the core.** The CLI, the HTTP API, the MCP
server and the UI are four thin faces on that one set of commands. No logic in
the UI. No logic in the MCP layer. No second implementation.

```
            +-----------------------+
            |      Cvr.Core         |  formats, model, validation, commands
            |  (C# .NET 8 library)  |  content index, diff, project store
            +-----------+-----------+
                        | commands (JSON in, JSON out)
     +------------------+-------------------+--------------------+
     |                  |                   |                    |
 Cvr.Cli            Cvr.Host            Cvr.Mcp              ui/ (React)
 `cvr ...`      HTTP + SSE, serves     stdio + HTTP        same API, browser
 headless       the UI and the API     agent tools         design tokens
                        |
              tools/ue/CVRModBridge      Unreal editor plugin
              (only where the engine is required)
```

The engine plugin is an **adapter**, not a second brain. It exists because
`.uasset` and `.umap` writes and PaperZD imports are only reliable inside the
editor. The core decides what to do and asks the plugin to do the engine part.
If the plugin is absent, engine-only commands report "needs editor" and nothing
else breaks.

### 3.2 Concrete stack

| Layer | Choice | Why |
| --- | --- | --- |
| Core | C# 12 on .NET 8, `Cvr.Core` | One language from core to CLI to server to MCP. `UAssetAPI` reads and writes UE5 assets, which no mature JavaScript or Python library does. Single-file publish on Windows and Linux. |
| CLI | `Cvr.Cli`, binary `cvr` | Headless entry point for agents and scripts; `--json`, stable exit codes, `--dry-run`. |
| API | ASP.NET Core minimal API on `127.0.0.1:1747`, OpenAPI 3.1, SSE for changes | The UI, the MCP HTTP mode and external tools share it. Local only, no accounts, no cloud. |
| MCP | Official C# `ModelContextProtocol` SDK, in the same process | Tools, resources and prompts map 1:1 to core commands. Stdio for desktop agents, streamable HTTP for remote ones. |
| UI | React 18 + TypeScript + Vite + Tailwind + shadcn/ui | Best ecosystem for canvas editors and typed clients. Design tokens in one file; forms generated from the core's JSON Schema, so a new field needs no hand-written form. |
| Map canvas | PixiJS (WebGL) | Thousands of room and tile quads stay smooth; supports level-of-detail. |
| Graph views | React Flow | Randomizer and door graphs later, without new plumbing. |
| State | TanStack Query + Zustand | Server state from the API; local view state only. |
| Engine bridge | C++ editor plugin `CVRModBridge`, JSON-RPC over a local socket | Uses UE's own asset and PaperZD APIs, so mods cannot corrupt packages. |
| Tests | xUnit, `WebApplicationFactory`, Vitest, Playwright (UI smoke only). No FluentAssertions: its version 8 is not free for commercial use, and plain assertions are enough here. | Fast core tests, contract tests on the API, few end-to-end tests. |

Why not the alternatives:

- **Python** (reuse the builder's language): no reliable `.uasset` writer; Qt UI
  cannot be reused in a browser; the builder would still need a rewrite for the
  agent interface.
- **TypeScript everywhere**: same `.uasset` problem, so asset writes would need a
  second backend anyway. Rejected for the core, kept for the UI.
- **Svelte or Solid for the UI**: good options, but a smaller ecosystem for
  canvas and graph editors, and fewer people and agents know them. React wins on
  risk, not on raw speed. If the owner prefers Svelte, only `ui/` changes.
- **Electron or Tauri desktop shell**: not needed at first. The host serves the
  UI on localhost. Add a WebView2 or Tauri wrapper later if a double-click app is
  wanted.

### 3.3 Repository layout

```
tools/
  Cvr.Core/            domain model, .cvr and JSON codecs, validation, commands,
                       content index, mod project, diff, asset adapters
  Cvr.Cli/             `cvr` command line
  Cvr.Host/            local API, serves ui/dist, hosts MCP
  Cvr.Mcp/             MCP tool, resource and prompt definitions
  Cvr.Core.Tests/      unit and golden tests
  Cvr.Host.Tests/      API contract tests
  data/                vendored base_map.json, road_map.json, area_color.json,
                       room_icon.json (MIT, Map Builder)
  fixtures/            copies of MAP_000/001/Base and small synthetic layouts
  ue/CVRModBridge/     Unreal 5.4 editor plugin (C++)
research/              probes and measurements that answer open questions
ui/                    React app
  src/components/      one concern per component, no data fetching
  src/features/        map, rooms, content browser, validation, mods
  src/api/             generated client from OpenAPI
  src/tokens.css       colours, spacing, type scale - the only style source
docs/
  ROADMAP.md           this file
  FORMATS.md           every format, with byte layouts
  AGENTS.md            how an agent drives the framework (phase 10)
  RUNNING.md           how to build and run the game with mods (phase 6)
  DECISIONS.md         owner decisions, recorded as they are made
```

That is the layout of the public repository, `CVR-Modding-Toolkit`. The game is
not in it: the game is Lakifume's project, it contains Konami assets, and it is
not ours to republish under MIT (D2). A toolkit checkout expects a game
checkout next to it:

```
CVR-Modding-Toolkit/   this repository, public, MIT
CVR/                   the game project, cloned separately, read only
```

The toolkit finds the game through a `--game` path and a host setting. Its
tests use small fixtures copied from the game `Maps/` folder, so the two do not
drift silently, and `cvr index build` records the game version it saw in
`content-index.json`.

### 3.4 Data model (core)

- `Room`: name, area, index, type (Normal / Boss / Transition), grid origin,
  width, height, doors (offset + direction), music id, time limit, save flag,
  no-gimmicks flag, endgame flag. This is the Map Builder's `RoomStruct`, typed.
- `Layout`: ordered room list, source (file or project), warnings. Serialises
  to `.cvr` (position and save flag only) and to JSON (everything).
- `ContentIndex`: rooms found in `Content/Level`, data table names, music ids,
  asset kinds and counts, build stamp.
- `ValidationReport`: errors and warnings with code, message, room, and byte
  offset where relevant. Codes are stable strings (`ROOM_OVERLAP`,
  `DOOR_UNMATCHED`, `ROOM_ASSET_MISSING`, ...).
- `ModProject`: name, version, game version, files, load order, hashes.
- `Command`: id, name, input, output, undo data. The API, the CLI and MCP all
  call commands; the UI gets undo and redo from command history for free.

### 3.5 Safety rules (non-negotiable)

1. Never write into `Content/` or into a shipped pak. Mods are written to a mod
   folder, then installed by an explicit action.
2. Before overwriting any `.cvr`, write a `.bak` next to it and record a hash.
3. Validate before write. A layout with errors is not written unless
   `--force` is given, and then it is flagged in the report.
4. `.cvr` writes preserve record order and are byte-exact for unchanged rooms.
5. Every command is idempotent or has an explicit `--dry-run` that prints the
   full diff.
6. No network access from the core. No accounts, no telemetry.

---

## 4. Phases

Markers: **[OWNER]** needs a decision from the owner. **[HUMAN]** needs a person
at a keyboard. Every phase must land as one change with its tests green, and
must not break the previous phase's tests.

### Phase 1 — Foundation and first read

Create `tools/` with the solution, `Cvr.Core`, `Cvr.Cli`, a test project, the
fixtures and the vendored Map Builder data (with MIT notice).

**Done when** `dotnet build` and `dotnet test` pass on Windows, `cvr --version`
works, and `cvr layout info <game>/Maps/MAP_000.cvr --json` prints 118 rooms, 11
save rooms and the area breakdown given in section 1.5.

**Tests:** parse the three fixture files; assert record counts, first and last
room, area counts, and that `MAP_Base` has zero rooms. One test asserts that a
bad magic string fails with a clear message.

### Phase 2 — `.cvr` read and write, byte-exact

Full codec with errors that carry byte offsets. Write `docs/FORMATS.md` from the
code. Reject names over 255 bytes and non-ASCII names.

**Done when** read → write reproduces `MAP_000`, `MAP_001` and `MAP_Base` byte for
byte, and malformed input (truncated record, absurd length, trailing garbage)
produces a specific error, not a crash.

**Tests:** round-trip on the three files; eight corruption cases; a property test
that random valid layouts survive read → write.

### Phase 3 — JSON project model and conversion

Port `base_map.json` and `road_map.json` into the model. Implement the room-name
grammar (`STR_000`, `Transition.5`, bare `Transition`) and index allocation.

**Done when** the base map converts to a layout and back with no data loss, and a
`.cvr` can be expanded into a full JSON project using base data.

**Tests:** golden conversion of `base_map.json`; name grammar table test; index
allocation for a room pool with gaps.

### Phase 4 — Validation rules

Rules: room footprint overlap, duplicate room name, unknown or reserved area
code, door with no matching neighbour door, more doors than the room perimeter
allows, save flag on a non-Normal room, no start room, transition index collision
(which shows up as a duplicate name), room count per area against the shipped
map, and rooms the base map has no data for.

**Done when** `cvr layout validate <file>` prints a human report and
`--json` prints `ValidationReport`, exits 1 on errors, and every rule has a
fixture that triggers exactly it.

**Done:** `tools/Cvr.Core/Validation` (`Finding`, `ValidationReport`,
`ValidationInput`, `LayoutValidator`) with 15 stable codes, 7 errors and 8
warnings, and `cvr layout validate <file.cvr|project.json> [--json]`. Counts and
reserved codes are aggregated per area, so the base map being ahead of the game
reads as warnings with numbers. `MAP_000` is clean, `MAP_001` has 9 warnings,
`MAP_Base` has the empty-layout warning.

The rule "room package missing from `Content/Level`" waits for phase 5: it needs
the content index to say which rooms exist. `NO_BASE_DATA` covers what the base
map knows today.

**Tests:** one fixture per rule, plus a clean file that must report zero errors.
Also the three shipped maps, asserting their exact findings.

### Phase 5 — Content index

Scan `Content/Level`, `Content/DataTable`, `Content/System/Struct`,
`Content/Sound` and produce `content-index.json`. Read asset names from package
headers where cheap; fall back to file names.

**Done when** `cvr index build` finishes in under five seconds, lists 27 DAC, 32
UMZ, 49 MET, 1 STR and 3 END rooms, and marks rooms that a layout uses but the
index does not have.

**Done:** `ContentIndex`, `ContentIndexBuilder`, `ContentIndexCache` and
`cvr index build <game-folder> [--json] [--refresh]`. It reads file names only,
so nothing is parsed and the game folder is never written to. On the 0.5.1 tree
it finds 116 level packages, 113 of them rooms: DAC 27, END 3, MET 49, STR 1,
Transition 1, UMZ 32, plus 25 data tables, 43 structs and 70 music assets. No
base map room lacks a package; `PersistentLevel`, `Splash` and `Title` are
packages no room uses. It takes 32 ms, 16 ms from the cache, and the cache file
is 16 KB. A folder with 10,000 packages takes about 75 ms.

The index feeds `layout validate --game <folder>`, which reports
`ROOM_PACKAGE_MISSING` for a layout room that has no package.

**Tests:** counts against the real repo; a fixture with a missing area folder; a
test that the index is deterministic across runs.

### Phase 6 — Vertical slice: edit a layout, write it, load it in the game

Commands `layout move`, `layout add`, `layout remove`, `layout save` (tag).
Write with backup. Add `docs/RUNNING.md`.

**Done when** moving `STR_000` to a new cell, writing `Maps/MAP_000.cvr` in a
game folder, and starting the game shows the start room at the new place on the
castle map. The folder is the one in 1.5.1, listed at `BeginPlay`, so no file
name is hard-coded anywhere in the game.
**[HUMAN]** play the game to confirm. This is the first real proof.

**Done in the toolkit:** `LayoutEditor` (move, add, remove, save flag),
`FileBackup`, and `cvr layout move`, `add`, `remove`, `save`. `layout import`
validates first, refuses a layout with errors unless `--force`, and keeps
`<file>.bak` with its sha256 when it overwrites a file. `docs/RUNNING.md` walks
from export to a running game. Measured here: export MAP_000, move `STR_000` to
`(0, 40)`, import with `--force`, read back; `STR_000` sits at `(0, 40)` and the
file is 2040 bytes, the same size as the original, because only the offset bytes
change. A second import leaves `MAP_000.cvr.bak` with the hash of the first.

Not done: the in-game confirmation, which needs a person at the keyboard, and
O1 and O2, which need one game run each. `docs/RUNNING.md` section 6 prepares
both: two layouts with `STR_000` in different places, and a layout with one
`GDN_000` room the game has no package for.

No UI in this phase. The UI starts at phase 8, after the API server in phase 7.

**Tests:** golden written file; validation after edit; re-read equals in-memory
model; backup file created and hashes logged.

### Phase 7 — Local API server

**Built, 11 December 2026.** `tools/Cvr.Server` and `cvr serve` have one operation
for every command the page uses: health, state, areas, index, maps, game, open,
move, add, remove, save, revert and write, plus `/api/events` (server-sent
changes) and `/api/openapi.json`. The server binds to `127.0.0.1` only, prints its
page and API address, and serves the built page from `ui/dist`.

**Tests:** 9 HTTP contract tests in `tools/Cvr.Server.Tests`: health, typed 404,
typed 400 for a missing game folder, open with 118 rooms, move, a write refused
and then forced, two writes at once leaving two valid files, one SSE event, and
one parity test that every operation the page calls is in the OpenAPI document.

**Diff came with phase 9.** `/api/diff` compares the open layout with a file and
lists every room added, removed, moved or changed. `diff` is also a CLI command.

Original scope: OpenAPI document, layouts, rooms, validate, index, diff, SSE change
events, static UI mount, request ids, typed error shape.

**Done when** the API starts on `127.0.0.1:1747`, its OpenAPI document validates,
and every core command used by the UI has one operation. A test asserts parity:
every operation maps to a command and every UI-used command has an operation.

**Tests:** HTTP contract tests for success, 400 and 404 shapes; a concurrent
write guard test; SSE event delivery.

### Phase 8 — UI: map view **[HUMAN]**

**Built, past read-only, 11 December 2026.** The page at `http://127.0.0.1:1747/`
lists the layouts with their finding counts, draws every room to scale in its area
colour with names, save marks and dashed red outlines for rooms with errors, and
pans and zooms. The inspector shows the selected room's cell, size, music,
time limit and flags; the page finds the validator's findings per room, shows the
area legend with counts, the content index state and the game folder setting. It
also moves, adds and removes rooms, sets the save flag, and writes the layout with
the same backup, sha256 and refuse-unless-forced rules as the CLI.

Colours, spacing and type are in `ui/src/styles/tokens.css`; every component rule
is in `ui/src/styles/app.css`; no component holds a hex colour.

**Proved on the real game folder:** MAP_000 opened with 118 rooms and no findings,
DAC_005 moved to (24, -6) produced three `DOOR_NO_ROOM` errors, the write was
refused until forced, and the written file is 2040 bytes with 118 rooms and 11
save rooms.

**Tests came with phase 9:** 23 Vitest unit tests for the map maths and the
shortcuts, and 4 Playwright tests that drive the page in Edge against a test game
folder made from the repo's fixture. Undo and redo, duplicate and keyboard
shortcuts are in phase 9, below.

Original scope: React shell served by the host: canvas with area colours, room icons, doors, save
marks, sizes, zoom and pan, selection, read-only inspector, status bar.

**[OWNER]** Clebmb: the moment the toolkit is genuinely usable, build it, start
it and open the UI on his machine, and tell him the address and the command.
The first chance is this phase, because it needs `cvr serve` from phase 7.

**Done when** the UI opens `MAP_000`, draws all 118 rooms with correct areas and
save marks, and an inspector shows the selected room's data. Design tokens are in
one file and no component contains a hex colour.

**Tests:** Vitest on geometry and reducers; `tsc --noEmit`; one Playwright smoke
that loads the page and selects a room. **[HUMAN]** reviews the look.

### Phase 9 — UI: editing

**Built, 11 December 2026.** Move, add, duplicate, delete and set or clear the save
flag all go through the core and the API, so the CLI has `layout duplicate` and
the page has the same command. Undo and redo keep a hundred steps per open layout
and live in `Cvr.Core.Editing.LayoutHistory`, so `POST /api/undo` and
`POST /api/redo` work without the page. `layout diff` and `POST /api/diff` compare
two layouts and list the rooms added, removed, moved and changed; the page shows
that list under "Compare with disk". The page has the shortcuts `Ctrl+Z`,
`Ctrl+Y`, `Ctrl+D`, `Delete`, the arrow keys (with `Shift` for ten cells) and
`Escape`.

**Tests:** 10 core tests for history, diff and duplicate; 4 API tests for undo,
redo, duplicate and diff; 23 Vitest tests for the page's map maths and shortcuts;
4 Playwright tests that drive the built page in Edge against a test game folder.

**Both gaps closed in phase 10:** a move onto an occupied cell is now refused by
`POST /api/move` with `cell_occupied` and the name of the room that is there, so
the page shows a red message and changes nothing; and a page test takes ten
changes back one at a time.

**Still missing from this phase:** the page has no undo for "edit room fields"
or "edit areas", because rooms have no editable fields yet; the unsaved-change
guard is the `.bak` and the diff, not a dialog.

Original scope: Move, add, duplicate, delete, toggle save, edit room fields, edit
areas, undo and redo, unsaved-change guard, keyboard shortcuts matching the
builder.

**Done when** a user can reproduce every user-mode action of the Map Builder and
save a valid `.cvr` from the UI, with undo across ten steps.

**Tests:** command history; conflict rejection when a cell is occupied; API
round-trip of a UI edit; the written file passes validation.

### Phase 10 — MCP server

**Built, 11 December 2026.** `tools/Cvr.Mcp` uses the official C# SDK
(`ModelContextProtocol.AspNetCore` 2.4.1) and `cvr mcp` serves it two ways: JSON-RPC
on stdin and stdout, and HTTP on `127.0.0.1:1748/mcp`. Twelve tools, each with one
CLI command behind it; four resources (`cvr://format`, `cvr://areas`,
`cvr://layout`, `cvr://index`); two prompts (`plan_layout_change`,
`audit_layout`). The guide is `docs/AGENTS.md`.

**Tests:** `tools/Cvr.Mcp.Tests` runs a real MCP client over HTTP and over stdio,
lists every tool with its schema, calls all twelve, reads every resource, lists
the prompts, proves each tool maps to one CLI command, and runs a ten-step agent
script whose written `.cvr` is read back and checked (118 rooms, 2040 bytes, two
rooms where the script left them).

**Not built:** no sampling or elicitation, so the server never asks the person a
question; the HTTP endpoint has no authentication, because it binds to localhost
only.

**Done when** an agent can open a layout, move three rooms, validate, read the
report and save, over stdio and over HTTP, with no editor running.

**Tests:** an MCP client harness calls every tool and checks its input and output
schema; a parity test proves each tool maps to one core command; a golden script
of ten agent steps produces the expected file.

### Phase 11 — UI: validation, diff and content browser

Validation list with click-to-select, diff between two layouts, read-only browser
of rooms, items, enemies and audio from the index.

**Built, 11 December 2026: the two owner items, R13 and R14.** Not the validation
list, diff view and content browser, which are the rest of this phase.

- **R14, import once.** A layout is converted on its first open and saved under
  the toolkit's folder with a stamp: source path, size, sha256, toolkit version,
  time. A later open of that layout reads the copy. A changed source or a changed
  toolkit version marks the copy stale, with the reason in the page and an
  **Import again** button, which is the only way it is replaced.
  *Measured on the 118-room fixture: a cached open takes 24 to 30 ms, a fresh
  import 22 to 35 ms. The copy is not faster at this size, because the project
  document is 61 KB and the layout is 2 KB. Not measured on a large mod.*
- **R13, state across a reload.** `workspace.json` holds the game folder, the open
  layout, the edits in progress and the seed text, written whole through a
  temporary file after every change. The content index was already on disk. The
  page keeps the selected room and the write path in its own storage. The undo
  history and the plugin state are not kept, and the page says so. An unwritable
  workspace file is reported in the page instead of failing quietly.

**Tests:** six HTTP tests in `Cvr.Server.Tests/PersistenceTests.cs` (import once
and the cached reopen; a changed source reported stale and cleared by a reimport;
a changed toolkit version reported stale; the workspace bringing back the folder,
the layout and the edit; the seed text surviving a restart; an unwritable
workspace reported), and one page test that reloads the page and checks the
layout, the edit, the game folder, the index, the import stamp and the seed line.

**[OWNER]** Clebmb, two more for this phase:

1. Modes and files must survive a reload and a restart: the plugins, the saved
   maps, the props, the textures, the sounds and the settings.
2. An imported map is saved once. Reopening it is fast, and the page shows when
   the source changed, so a stale import cannot be mistaken for a fresh one.

**Done when** clicking an error selects the room and centres the canvas, and the
diff view highlights moved, added and removed rooms.

**Tests:** report rendering; diff algorithm unit tests; API tests for the index
endpoints.

### Phase 12 — Engine bridge spike: read a room **[OWNER]** **[HUMAN]**

Decide and prove how room editing will work: editor Python script, editor
plugin, or `UAssetAPI` writes. Prove by listing every actor in `DAC_000` with
class, name and transform, writing the map back unchanged, and comparing bytes.

**Done when** there is a one-page decision record in `docs/DECISIONS.md`, a
working actor dump for one room, and a measured answer on whether writes preserve
the package. If writes are not safe, room editing stays editor-only and phases 13
and 14 change shape.

**Tests:** golden actor list for one room; a read after write must be identical,
or the loss must be documented and accepted.

**Done:** `Cvr.Core.Rooms.RoomPackage` reads a room package with UAssetAPI
(`Read`), lists its actors with class, name and transform, and writes a copy to
compare (`Check`). The CLI has `cvr room actors` and `cvr room check`, the API has
`POST /api/room/actors` and `POST /api/room/check`, and the page has a **Room
package** panel for the selected room; all four call that one reader. Measured on
`DAC_000`: 16 actors, and the written copy is the same 68,461 bytes. The
decision and what it does not prove are in [DECISIONS.md](DECISIONS.md) (D1): the
editor plugin writes, UAssetAPI reads.

### Phase 13 — Editor plugin: rooms over RPC **[HUMAN]**

`CVRModBridge` editor module: open room, list actors, move actor, add actor from
class, delete actor, save room, cook preview. Core exposes these as optional
capabilities and reports clearly when the plugin is not connected.

**Built, 12 December 2026: the install path and the one-sitting playtest.** This
is the part that does not need the editor, so the owner's session is as short as
it can be.

- `Cvr.Core.Install.GameInstall` checks that a folder is a game (`Maps`, and
  `Content`, `CVR.uproject` or an `.exe`), checks that the name ends in `.cvr`
  and is a file name and not a path, writes the file beside the target and moves
  it into place, keeps the old file as `.bak`, reads the result back and compares
  its sha256. The report lists every file it added, replaced or kept, and the
  `Maps` folder as the game sees it. A file with the same bytes is left alone.
- The CLI has `cvr install`, the API has `POST /api/install`, and the page has an
  **Install in the game** panel. All three call that one installer. The page also
  shows the steps to see the change in the game and what to send back.
- `docs/RUNNING.md` section 6 is one sitting at the game: the playtest first,
  then the seed rule, then O1, then O2, with the exact clicks and the commands
  that prepare each probe. It says plainly that the playtest comes first and can
  be sent alone.

**Tests:** 15 core tests (a game folder, three refusals, add, replace with a
`.bak`, the same bytes changing nothing, another folder outside the game, and
name rules), three HTTP tests, and one page test that installs a probe and reads
the steps. Measured on the real folder: `cvr install` reports the added file with
its size and hash, a second install of the same bytes writes nothing, and a
folder without `Maps` is refused before anything is written.

**Not built, and it needs the editor:** the `CVRModBridge` module itself, the RPC
contract and the fake-server tests. `DECISIONS.md` D1 keeps room writes in the
editor, so that part waits for the owner's editor session.

**Done when** the core can move one existing object in `DAC_000`, save, and the
game shows the change. **[HUMAN]** runs the editor and playtests.

**Tests:** RPC contract tests against a fake server; one recorded end-to-end run
on the owner's machine with a before/after screenshot.

### Phase 13A — Room view: actors and art **[BUILT]**

A view over the castle, not a rewrite of the map: the same rooms, with their
actors and their art on top. Two switches, both off by default.

- `Cvr.Core.Art.RoomArt` reads a room map and finds the background and foreground
  tile maps it imports (`DAC_000_BG1`, `_BG2`, `_FG`), then the tile set each one
  points at, then the sheet that tile set imports. `TileMapArt` puts the tiles on
  one canvas from the sheet's PNG and reports the room's world size.
- `Cvr.Core.Art.PngSource` cuts a PNG out of package bytes, with size checks.
- `RoomArtCache` on the server keeps one entry per room: the report, the base64
  text it holds and the time the first read took. `POST /api/room/art` takes the
  rooms in view (up to 12) and reports a room it cannot read per room, not as an
  error for the whole request.
- The page: **Actors** draws a dot per actor at `x` and `z` inside the room
  rectangle, with the class, name and place on hover, and unknown classes marked.
  **Room art** draws every layer that decoded, in BG1, BG2, FG order, and lists
  each layer with its size or its reason.

`SpriteArt` adds the image of each actor class, found three packages deep: the
room names the class, the class names a sprite, the sprite names a texture, and
the texture is cut out when the editor kept a PNG. 27 textures in the game keep
one, all small UI and effect sprites. `DAC_018` draws its two falling spikes with
the real 6 × 130 chain sprite; the page lists every class of the room and says
which has an image and which has none.

**The Oodle route:** there is no decoder to call, after a whole-machine search.
No `oo2core_*_win64.dll` exists on this PC: not in Program Files, the user
profile, `C:\Games`, Steam, ProgramData or the root of `C:`. A shipped build does
exist at `C:\Games\CVR`, and its 133.5 MB executable has `OodleLZ_Decompress`
linked in but exports none of it (277 exports, 0 Oodle). The one Oodle library
the machine has is a 9.7 KB managed NuGet wrapper with no native code. So no DLL
could be called, and no block was decoded. The page keeps the reason on every
layer. See D3a and D3b.

**What the real game gives, 12 December 2026:** `DAC_000` has 16 actors and three
layers. The layers are found and their world sizes read (BG1 2752 × 1472, FG
3072 × 1472), but no layer decodes: the tile sheet `TEX_Tileset_DAC` is a cooked
texture whose pixels are Oodle-compressed, and the build has no decoder for that.
The page says so, layer by layer, and draws no art for the room. First read of
`DAC_000`: 1210 ms; the same room from the cache: 0 ms. The cache held 0 kB for
the rooms on screen, because no image was decoded.

**Done when** a room's background, foreground and objects draw on the map. Blocked
on one image this build can read: see D3 in [DECISIONS.md](DECISIONS.md).

**Plugin source, 12 December 2026: written, not compiled.** `Plugins/CvrModding/`
holds the `.uplugin` (engine 5.4, one Editor module), the `.Build.cs`, the module,
the toolkit bridge, the Blueprint library and the Slate panel. It answers layouts,
rooms and package paths by running `cvr editor layouts|rooms|room-path`, so the
room-to-package rule lives once. Everything else is editor work: `OpenEditorForAsset`,
`TActorIterator`, `FScopedTransaction`, `SavePackages` with a hash before and after,
`RegisterMountPoint`. There is no Unreal Engine on this machine, so it has never
been built. `docs/PLUGIN.md` says what to run and what to look for; `docs/LOADER.md`
holds the one decision the game still needs.

**Tests:** 7 for the bridge answers (layouts, rooms, the shared `Transition.umap`,
the refusals, a layout outside `Maps`), 8 for the plugin files (descriptor, file
list, build rules, the function names, the toolkit verbs, no copy of a path rule,
the docs) and one that runs the real CLI and reads its JSON.

### Phase 14 — UI: room interior editing

Place and edit existing actor kinds on a room canvas: doors, candles, platforms,
spawners, breakables. Snap to the tile grid, show sprite previews, save through
the plugin.

**Done when** a user can add a candle, a platform and a room door to a room from
the UI, save, and see them in the game.

**Tests:** transform and snapping maths; undo; round-trip through the plugin;
a guard that refuses to write when the plugin is disconnected.

### Phase 15 — Custom content: sprites and animation

Import a PNG sheet into a PaperZD flipbook or animation source through the
plugin: frame size, frame rate, pivots, trimming. Wizard in the UI, command in
the CLI, tool in MCP.

**Done when** a new sprite sheet becomes a playable enemy visual and appears in
the game, and re-running the import is idempotent.

**Tests:** expected asset count and names after import; idempotent second run;
rejection of a sheet whose size does not divide by the frame size.

### Phase 16 — Custom content: audio and data rows

Add music and sound cues; clone a DataTable row to add an item and an enemy, with
required-column validation and conflict checks on ids.

**Done when** a new item and a new enemy row load in the game and can be placed
in a room, and a duplicate id is rejected with a clear message.

**Tests:** row schema snapshot; duplicate key rejection; round-trip of a row
through the plugin; a fixture table for each item kind.

### Phase 17 — Mod packaging and install **[OWNER]**

`mod.json` schema, `cvr mod pack`, `cvr mod install`, `cvr mod verify`,
`cvr mod list`, uninstall, load order, hash manifest, and the loader contract the
game must honour.

**Done when** a mod folder containing a layout and a new room installs into a
game copy, loads, and can be removed without a trace. A layout alone needs no
game change: the file goes into `Maps/` and the folder listing picks it up
(1.5.1). Rooms, sprites, items, audio and text do need a loader, so the owner's
call on game hooks stays open for those.

**Built, 12 December 2026: layout mods, end to end.** `Cvr.Core.Mods` holds the
manifest, the packer, the checker and the installer. A mod folder holds a
`mod.json` (name, version, author, description, load order, file paths);
`cvr mod pack` writes one `.cvrmod` zip with the manifest and the files, and the
size and sha256 of every file; `cvr mod verify` reads it again and names a changed
or missing file; `cvr mod install` checks first, then writes each file, keeps what
was there as `.bak`, refuses a path outside `Maps/` or one with `..`, and records
the install under `Mods/<name>/mod.json`; `cvr mod list` shows load order;
`cvr mod uninstall` puts the old files back. A second version of an installed mod
needs `--force`.

**Real-folder proof:** the game's own `MAP_000.cvr` (2040 bytes, sha256
`8d5edc7a…`) packed to 1134 bytes in 42 ms, verified in 122 ms, installed into a
copy of a game folder, listed at load order 1, and uninstalled with the file
gone and the game's own file still at the same hash.

**Tests:** 8 core tests: the manifest with a hash per file, a changed byte named
by verify, install/list/uninstall restoring the previous file, the `Maps/`-only
rule (five refusals), a second version refused without force, a manifest with no
files, the name rule, and one game-gated test on the real layout.

**Built after that, same day: the page panel and the API.** `GET /api/games` lists
the folders this machine knows, with a name and a kind: the shipped build
(`C:\Games\CVR\CVR`) and the source project. `GET /api/mods` lists the installed
mods; `POST /api/mods/pack|verify|install|uninstall` do the four actions. Every
refusal over these routes has the one error shape the other routes use, and an
already-installed version is a 409.

The **Mods** panel lists each mod with its name, version, author, file count and
load order, and it names the folder it writes into. Pack, Verify, Install and
Remove all sit in the panel, and Install and Remove ask in a dialog first. The
header lists the known folders as buttons, so the shipped build is one click away
and never confused with the source.

**Tests:** 8 server contract tests over a temp game folder, 4 core tests for the
folder kinds, and one Playwright test that packs a fixture mod, verifies it,
refuses install when the dialog is cancelled, installs, and removes it again —
all inside the temp game copy `e2e/serve.mjs` makes.

**Not built yet:** the loader contract (the game-side hook) and the MCP tools.
Those wait for the owner's call on game hooks, and for rooms, sprites, items,
audio and text — a layout needs none of it.

### Phase 18 — Polish and distribution **[HUMAN]**

Portable single-file Windows build, theming, onboarding, error texts, a sample
mod, the docs pages, changelog and versioning.

**Done when** a new user can install, open a layout, move a room, save, and run
the game from the docs alone, and the packaged binary passes the smoke tests.

**Tests:** packaged binary smoke; all docs links resolve; the sample mod
validates and loads.

### Phase 19 — Seed-faithful randomizer

**Read, not yet proved, 11 December 2026.** The randomizer's rule is now written
down from `BP_RandoManager`'s bytecode and the plugin source, and reproduced in
`Cvr.Core.Seeding`: a seed is the first four bytes of `MD5(utf8(text))` read
big-endian as a signed 32-bit number; `GlobalStream` is seeded with that of the
layout file name the save holds, `RoomStream` with the file name and the room
name joined with no space; `RandomizeRooms` fills the pool from the maps folder
and makes exactly one `Array_RandomFromStream` draw, the engine's "Random Array
Item from Stream", which returns one index in `[0, count - 1]`. The stream is
reset after it, so nothing later can move the layout. The project document now
carries the seed text as `seed`.

**Done when** the same seed gives the same layout in game and in the toolkit: for
a seed recorded from a real run, the toolkit names the same `.cvr` from the same
pool, and the project document that comes out carries that `seed` and those
rooms. Not before: the pool order and the save's file-name text are read from the
blueprint but never measured against a run.

**Tests:** 16 core tests: MD5 seed vectors from `md5sum`, the stream's forward
step and reset, the pool keeping its order, one-file pools, an empty pool refused,
draws staying inside the pool over 10,000 seeds, and a pinned choice. The last is
a lock on the arithmetic, not proof of a match.

**Missing, and what would settle it:** the order the game's file search returns
for `Maps/*.CVR` (it is the file system's order, and the toolkit takes the pool in
the order it is handed); whether `GameSaveInstance.Filename` holds a bare name, a
name with `.CVR`, or a path; and the exact bit pattern of the engine's
`GetFraction`, which is taken from the engine's published source rather than from
this game build. One save file with the file name, plus the folder listing and one
screenshot of the castle map, would settle all three.

### Phase 20 — A new layout from scratch

**Built, 12 December 2026.** A map no longer has to start from one that ships.
`layout new` makes an empty project with a file name and refuses a name that is
already in the game's `Maps` folder; `layout add` places a room at a cell with a
size and doors the caller gives, or with the base map's; `layout pair` puts a room
beside a room that is there and pairs the two doors in one step, so no door faces
nothing. The page has the same three actions, the MCP server has `layout_new` and
`layout_pair` and an extended `layout_add`, and the name rule, the next-free name
and the nearest free cell are the editor's own code, not a copy.

A refusal uses the validator's own findings: a side of the room with no door, a
missing start room, a door that would face nothing, and a cell already taken all
stop the command, write nothing and exit 1.

**Proof:** from nothing, 3 DAC rooms, 2 MET rooms and STR_000, built one pair at
a time, validates with 0 errors and 0 warnings, imports to a 108-byte `.cvr` with
6 rooms and 1 save room, and the install path puts it in a copy of the game folder
(`Maps/NEW_000.cvr`, 108 bytes). The broken version — a DAC room with no start
room and a door that faces nothing — is refused by `layout import` with
`DOOR_NO_ROOM` and `START_ROOM_MISSING`.

**Still open:** whether the game loads a layout with no rooms in some areas.
Phase 12 and a playtest answer that, and the count rule already allows it.

Dependency note: phases 1–11 do not need the Unreal editor at all. Phase 12 is
the gate to all asset work. Phases 15–17 can start in parallel with 13–14 once the
plugin exists.

---

## 5. Decisions for the owner

Each item has a recommendation. Record the answers in `docs/DECISIONS.md`.

| # | Decision | Recommendation |
| --- | --- | --- |
| D1 | Grow the Qt Map Builder, or port its logic into a new core with a new UI? | New core, new React UI, port the rules and data. Keep the Qt app as a frozen reference. See 2.5. |
| D2 | Tools inside this repo or a separate repo? | **Answered: a separate public repo.** `CVR-Modding-Toolkit`, MIT, code only. The game cannot be republished; the toolkit reads a game checkout by path. |
| D3 | Accept a .NET 8 / C# toolchain for the core, CLI, API and MCP? | **Answered: yes**, and the SDK is now installed here (8.0.428, user profile, no admin). `UAssetAPI` 1.1.0 read the game packages on the first try, which settles the choice. |
| D4 | Where does the game look for `Maps/*.cvr` at runtime? | **Answered from the assets, see 1.5.1:** the project directory plus `Maps`, listed by extension `CVR`, read at `BeginPlay`. Open part: which file is picked when several match (O1). |
| D5 | Is the mod target only a `.cvr` layout, or also the room pool and the data tables? | Start with layouts only, then rooms, then tables. A layout mod needs no game change; the rest may need hooks. |
| D6 | May the framework change the game itself (C++ hooks, a console command, a mod mount point, a loader for `Mods/`)? | Yes, small and versioned, but only from phase 17, and gated behind a feature flag. Without hooks, mods must replace files. |
| D7 | Asset writes: editor plugin or `UAssetAPI` outside the editor? | Editor plugin for writes, `UAssetAPI` for reads and for CI checks. The plugin cannot corrupt a package the way a partial writer can. |
| D8 | Licence for the new code? | MIT for the tools, to match the Map Builder, with a clear notice that no Konami assets may be redistributed. |
| D9 | Priority after maps? | Sprites and enemies first (the biggest content cost), then items and audio, then text and UI. Confirm or reorder. |
| D10 | Desktop app, or browser on localhost? | Browser on localhost first. Add a WebView2/Tauri wrapper in phase 18 if a double-click app is wanted. |
| D11 | Do you want a second copy of the project for automated tests? | Yes, at least for the editor plugin phases. Tests must never touch your working project. |

Two things I cannot decide and that block exact work:

1. **How the game chooses a layout when the folder holds several** (D4, O1).
   **Answered from the assets, see phase 19:** one `Array_RandomFromStream` draw
   over the maps folder, seeded from the saved layout file name. The order of the
   pool and the exact seed text are still unmeasured, so the toolkit edits one
   named file and does not yet promise which run will use it.
2. **Whether room and asset edits may require Reopen in the editor.** The plugin
can save a level, but the running game will not hot-reload it. Phase 14 assumes a
restart or a map reload.

---

## 6. Work that needs a person at a keyboard

These items cannot be done by an agent, a CLI or a test:

| Item | Phase | Why |
| --- | --- | --- |
| Play the game with a moved layout | 6 | Only a player can see the start room and the map behaviour. |
| Judge the UI look and feel | 8, 14, 18 | "Beautiful" is a human call. |
| Place rooms by hand and judge the map flow | 9, 14 | Layout quality is design, not validation. |
| Run the Unreal editor for room and asset work | 12–16 | The plugin needs the editor open. |
| Import a sprite sheet and fix animation settings | 15 | PaperZD frame pivots and graph edits need eyes. |
| Playtest a new item, enemy and audio | 16 | Balance and sound are human checks. |
| Approve any use of Konami art | 15–17 | Licence compliance is the owner's call. |
| Decide the mod load order policy | 17 | It is a product decision. |

---

## 7. Unknowns and risks

| # | Risk | What we know | Impact | Plan |
| --- | --- | --- | --- |
| R1 | The layout loader is Blueprint graph and only partly decoded | UAssetAPI reads it (1.5.1): folder, extension, header and the read call are proven. The choice rule and the parser's tolerance are not. | The framework may accept or reject files differently from the game, and cannot predict which layout a run uses. | Phase 6 measures the choice with one added file; the core validates strictly and records assumptions in `FORMATS.md`. |
| R2 | `.uasset` and `.umap` are binary, versioned packages | 10,539 binary packages; no text export, no source assets | No diffs, no merges, silent corruption if written wrong. | Never write packages outside the editor. Read with `UAssetAPI`. Keep mods as overlays. |
| R3 | UE 5.4 package layout changes between engine versions | Pinned at 5.4 | A reader upgrade can break parsing. | Pin the engine version in `mod.json`; test reads against a fixture pack; fail loudly. |
| R4 | Room interiors have no schema | Rooms are hand-built levels with unknown actor classes and counts | Automatic room editing is the hardest part. | Phase 12 spike is a gate. If unsafe, editing stays manual in the editor and the framework only inspects and validates rooms. |
| R5 | PaperZD animation graphs are not a document format | Flipbooks and animation sources are assets with graphs | "Any content" cannot include new animation logic without the editor. | Plugin does the import; graphs stay hand-edited in phase 15. |
| R6 | `base_map.json` will drift from the game | It already lists 14 areas while the game ships 5 | Bad layouts, wrong door matching. | Validation checks every room against the content index; the index is rebuilt per phase. |
| R7 | No tests, no CI, no build scripts in the game repo | `Build/` has icons only | Cannot prove a change, cannot reproduce a build, cannot automate packaging. | The framework brings its own tests; a packaging doc and a reproducible build are phase 17 work only if wanted. |
| R8 | Save compatibility | `BP_GameSave` and `BP_SystemSave` reference asset names | Removing or renaming content breaks saves. | Stable ids, validation warnings, never delete assets automatically. |
| R9 | Konami asset policy | README must stay non-profit | Publishing mods with game assets would break the policy. | Tools ship no assets. Sample mods use generated placeholders. |
| R10 | Text scope is unclear | README says no dialogues; `ST_ScenarioText` and rich text tables exist | Effort estimate for text modding is uncertain. | Read `ST_ScenarioText` in phase 5; plan text support after the owner confirms. |
| R11 | Performance of a browser map view | One layout has ~120 rooms, a full castle could be thousands of tiles | Sluggish UI. | PixiJS, level-of-detail, culling; measured in phase 8 with a 1,000-room synthetic map. |
| R12 | Two tools during the transition | Builder is usable today | Split attention, divergent rules. | Freeze the builder at phase 9 parity; one source of truth is the core. |
| R13 | Nothing survives a reload yet | The UI keeps modes, plugins, saved maps, props, textures, sounds and settings in memory only | A person loses work on a refresh and stops trusting the tool. | **Answered in phase 11:** `workspace.json` for the folder, the open layout, the edits and the seed; the page's own storage for the selection and the write path; the index cache from phase 4. Undo history and plugin state are not kept, and the page says so. [OWNER: Clebmb] |
| R14 | Re-importing a large mod on every open is slow | Reading and converting a map repeats work when nothing changed | Slow reopen, wasted time. | **Answered in phase 11:** one saved import per layout with the source path, size, sha256 and toolkit version; the page shows the stamp and an Import again button. Not faster on the 118-room fixture: 24 to 30 ms from the copy against 22 to 35 ms from the file. [OWNER: Clebmb, phase 11] |

### 7.1 Open questions

| # | Question | How it gets answered |
| --- | --- | --- |
| O1 | Which file does the game pick when `Maps/` holds several `.cvr` files, and is `MAP_Base.cvr` excluded? | Phase 6 prepared the test, not the answer: no game run yet. `docs/RUNNING.md` section 6 has the commands and what to watch for. Still open. |
| O2 | Does the game reject a layout with a record it cannot place, or skip that record? | Phase 6 prepared the test, not the answer: no game run yet. `docs/RUNNING.md` section 6 makes a layout with one `GDN_000` room. Still open. |

---

## 8. Goal coverage

The owner's goals, and where each one lands.

| Goal (owner's words) | Where it is delivered |
| --- | --- |
| "a modding framework for it, that is easily accessible to both people and agents" | Core + CLI (phase 1), API (7), UI (8–9), MCP (10) |
| "modding tools with a UI, for humans, but also agent connection via MCP" | Phases 8, 9, 10, 11, 14 |
| "a headless framework for AI agents to use to mod the game" | Phases 1–7 and 10: every action is a command with JSON in and out |
| "a full custom content pipeline, easy to use for anyone, especially with agent tools" | Phases 15, 16, 17 |
| "should eventually support custom content of ANY kind, and game modifications of any kind" | Phase 12 gate, then 13–16; text and UI in a later phase after D9 |
| "User friendly map and modding tools for castlevania remembrance" | Phases 6–11, 14, 18 |

What done looks like, in one sentence: a person opens one app, sees the castle,
moves rooms and objects, adds an enemy with its own sprite, saves, presses Play,
and an agent can do the same work through MCP with the same commands and the same
validation.

---

# Part II — the next roadmap (phases 21–28)

Written 12 December 2026 from a read of this toolkit. Same rules as part I: one
item is one change with its tests, a number proves it, and any step that needs a
person says so.

**Why this order.** It is the order the owner asked for, and the code agrees with
it. Items 22 and 23 share one writer, so drops come after the property editor that
makes the writer. Item 26 already has its file and backup half in
`Cvr.Core.Mods`. Items 27 and 28 already have their core in `LayoutDiff` and
`SeedPick`, so they are views, not new formats. The one change is inside item 2:
first every property the package holds, labelled, then the named drops of item 3,
because a drop is a property whose name has to be read before it can be labelled.

Markers: **[BUILT]** done and proved here. **[HUMAN]** needs Clemb at the
keyboard. **[BLOCKED]** waits for a file or a game run.

## Phase 21 — Hooks for C# mods [BUILT]

A mod folder with a `mod.json` and one DLL loads in C#, asks for the events it
wants, and changes the outcome where that is safe. Five events: damage, item
pickup, door, chest opened, enemy killed. One example mod proves a hook fires.

**Done when** the example mod loads, five events fire through it, and a change it
makes to a call is the change the report shows. `docs/HOOKS.md` is the guide.

**Evidence, measured 12 December 2026:** the example mod loaded as one mod with 5
handlers, `cvr hook test` fired 5 events, 4 of them changed, 0 errors. Damage 10
became 5, a `Potion` pickup gave 2 instead of 1, a chest gave 3 `Gold` instead of
1, a door stayed open in `DAC_000` and shut in `TST_000`, and a kill was counted
without a change. A hook that throws in `ERR_000` lost only its own change: the
damage stayed 10 and the error was named.

**Tests:** 12 in `Cvr.Core.Tests/HookTests.cs`: the load of a real DLL, each of
the five events, the error guard, the unchanged path, an empty folder, a manifest
that names a file outside the folder, a manifest that names a missing file, and
the event names.

**Not wired:** the game never calls the host. A hook is proven in the toolkit, not
in a run. `docs/LOADER.md` says what the game would add.

## Phase 22 — Property editors for any placed thing [BUILT]

Pick an actor in a room and edit its real properties: enemy type, health, drops,
chest contents, flags. Each property is shown with the name the game has, and a
plain label beside it. Values are checked before a write, and the write goes
through the copy-and-verify path that `RoomEditor` already uses for a move.

**Done when** a property of one actor in `DAC_000` is changed in the page, the
copy is written, read back, and the new value is there while every other actor is
unchanged.

**Evidence, measured 12 December 2026 on the source project:**

| Actor | Properties | Writable | Read only |
| --- | --- | --- | --- |
| `BP_ItemChest_C_1` | 23 | 11 | 12 |
| `BP_EnemyPlaceholder_C_6` | 15 | 9 | 6 |

The chest shows `EventFlag` (`DAC_000_Item_0`) as "Chest event flag", `IsFacingLeft`
as "Facing left" and `MimicChance` as "Chance it is a mimic" but read only. The
enemy placeholder shows `DefaultSpawn` (`Skeleton`) and `DefaultWeight` (`2`),
which is how an enemy placeholder becomes a real enemy. A set of `DefaultWeight`
from 2 to 3 wrote a 68,461-byte copy that read back as 3, with all 16 actors in
their places. `POST /api/room/properties` and `POST /api/room/property` answer the
page for the same two reads, and a set of the chest flag over HTTP read back as
`DAC_000_Item_7`.

**One limit the read exposed:** the shipped build at `C:\Games\CVR\CVR` holds only
`Content\Paks`; its room maps are inside `CVR-Windows.ucas`. The loose `.umap`
files are in the source project `C:\Users\User\Documents\CVR`, so that is where a
property is proved. See D4 in [DECISIONS.md](DECISIONS.md).

**Tests:** 8 in `Cvr.Core.Tests/ActorPropertyTests.cs`: two label tests, a package
that is not there, an actor that is not there, the chest's own properties, a value
written to a copy and read back, a value a property cannot hold, and a property
this build only reads.

**[HUMAN]** the look of the panel: the page builds and the route answers, but
nobody has clicked it yet.

## Phase 23 — Drops [BUILT, part blocked]

Set what an enemy, a crate or a chest drops, how many, and the chance. Shown in
the room view with a marker on the actor that drops it.

**The tables were read first, as asked. What they hold, measured 12 December 2026
on the source project:**

| Table | File | Rows | Row struct | What a row holds |
| --- | --- | --- | --- | --- |
| Enemy drops | `DT_EnemyDropParameter` | 13 | `SEnemyDropParameter` | one `DropRatio` int per item, writable; 3 rows have no ratio |
| Candle and crate drops | `DT_CandleDropParameter` | 11 | `SCandleDropParameter` | `Sprite` (read only), `SpecialEffect` (read only), `EffectValue` double, `TimeLimit` double, `LowGravity` bool |
| Drop groups | `DT_CandleDropGroupParameter` | 6 | `SCandleDropGroupParameter` | group rows such as `Heart` |

A row is an item name, so `Potion` 27 and `PotionBig` 9 are weights, not a
chance out of 1. A column keeps a build suffix in the package
(`DropRatio_3_D48368B5…`) and the toolkit shows it as `DropRatio`.

**Built:** `Cvr.Core.Drops.DropTables` reads a table and sets one value of one row
in a copy. `cvr drop list` and `cvr drop set`, `GET /api/drops` and
`POST /api/drop`, and the **Drops** panel in the page all call that one reader.
`Potion.DropRatio` 27 → 30 wrote a 3,000-byte copy, 13 rows before and after, and
every other row read back the same.

**Not built, and why:**

- **No marker in the room view.** No table links an enemy to a drop row: the
  enemy placeholder holds `DefaultSpawn` and `DefaultWeight`, and the enemy drop
  table holds item weights, with no shared key. A marker would be a guess, so the
  page draws none. The chest's own item is its `EventFlag` property, which phase
  22 already shows.
- **No install for a table copy.** A drop copy is written to the toolkit's edits
  folder. `cvr mod install` and the install route move `.cvr` layouts only, and
  a shipped build keeps its tables inside `Content\Paks` (D4), so there is
  nowhere for a loose `.uasset` to go yet.
- **No chance rule.** `DropRatio` is a weight, and nothing read here says what it
  is a weight against. A 0-to-1 chance check would be invented.

**Tests:** 10 in `Cvr.Core.Tests/DropTests.cs`: the column name rule, an unknown
table, a table that is not there, the three real tables and their row counts, a
ratio written to a copy and read back, a value that is not a number, a row that is
not there, and a value that is not there.

## Phase 24 — Placement tools [BUILT]

Place an enemy, a prop or a drop by clicking in the room, move it, and move it to
another room. Rooms already exist, so this gives them contents.

**Done when** three actors are placed by a click, one is moved, one is moved to a
second room, and both packages read back with the counts expected.

**Built:** `RoomEditor.Place` copies an actor and its parts to a place that is
given, `cvr room place`, `POST /api/room/place` and a click on the map all call
it. **Place a copy** and **Move the picked one** are two buttons beside the actor
picker; a click in a room then puts the copy at that point, or moves the picked
actor there. The click is turned into the room's own world units with the tile
layer's world size, and a room whose size is not known refuses the click instead
of guessing.

**Evidence, measured 12 December 2026:** a copy of `BP_ItemChest_C_1` placed at
`(512, 0, 2048)` made `DAC_000` go from 16 actors to 17 and from 68,461 bytes to
71,257, with the other 15 actors unchanged and the file read back after the write.
The copy keeps the class and every part the original owns.

**One limit, stated in the page:** another room is given a copy only when it
already holds an actor of the same class, because this build does not add a new
class import to a package. The page says which class is missing and to pick a room
that has one. See D5 in [DECISIONS.md](DECISIONS.md).

**Tests:** 2 in `Cvr.Core.Tests/PlaceTests.cs`: an actor that is not there is
refused and nothing is written, and a placed copy lands at the place given while
every other actor stays and the written file reads back with one more actor.

**[HUMAN]** the click itself: the route answers and the page builds, but nobody
has clicked a room in a browser yet.

## Phase 25 — Tabs for custom content [BUILT, part marked]

His own tabs beside the map editor: content packs, textures and art, scripts. Each
lists what is on it, and each can add, remove and inspect one.

The page has four tabs: **Map editor** keeps everything it had, and **Packs**,
**Textures** and **Scripts** are shelves for the person's own work. A remove keeps
a copy in a `.removed` folder, so nothing is lost.

The three shelves live under the toolkit's own state folder, never in the game
folder: `%LOCALAPPDATA%\CvrModdingToolkit\content\packs|textures|scripts`, or
`<state>\content\...` when the server is given `--state`. The command line reads
the same folders with `--root`.

**Measured 12 December 2026:**

- A texture: `CVR.png` added as one file, 43,417 bytes, note `192×192 png` (the
  width and height come from the file header; there is no image library here).
- A pack: `pack-demo` added as 2 files, 43,565 bytes, note `pack Cozy Demo 1.0.0`,
  and its `mod.json` opens in full.
- The same texture added twice is refused: "textures already holds 'CVR.png'."
- A remove put the copy in `...\textures\.removed\20261212-162402-CVR.png` and the
  shelf then held 0 items.

**Marked, not built:**

- **No preview of a texture.** The tab shows a size, not the picture.
- **No install from a shelf.** A pack is copied into the shelf only; putting it in
  a game folder is still `cvr mod install`, which takes layout files (phase 26).
- **No search or sort control.** Items are listed by name.

**Tests:** 13 cases in `Cvr.Core.Tests/LibraryTests.cs`: the shelf names, a word that is
not a shelf, an empty shelf, a texture with its shape, a file of the wrong kind, a
duplicate name, a folder with no `mod.json`, a pack opened, a script opened, a
remove that keeps a copy, and an item that is not there.

## Phase 26 — Mod installer with rollback [BUILT, part marked]

Drop a mod folder or a zip, check it, install it into the game folder, and undo
the whole install in one click. A backup is made first, always.

A folder is packed first, so it is checked the same way an archive is. The install
keeps what was there as a `.bak`, writes the file, reads it back, and reports the
file count and byte size before and after.

**Measured 12 December 2026, on a temp game folder:**

```
$ cvr mod install /tmp/mod-one --game /tmp/cvr-game
packed /tmp/mod-one into an archive first, then checked it.
installed box 1.0.0: 1 file(s) written, 500 bytes. The same file(s) held 100 bytes before.
  kept      ...\cvr-game\Maps\LAYOUT.cvr.bak 100 bytes
  replaced  ...\cvr-game\Maps\LAYOUT.cvr 500 bytes

$ cvr mod undo box --game /tmp/cvr-game
undid box: 1 file(s) put back, 0 taken away. 1 file(s), 500 bytes before; 1 file(s), 100 bytes after.
  restored  ...\cvr-game\Maps\LAYOUT.cvr 100 bytes (was 500)
```

The same steps answer over HTTP: `/api/mods/install`, `/api/mods/undo`,
`/api/mods/uninstall`. The page's **Mods** list has an **Undo** button beside
**Remove**, and shows the counts it saw.

**One limit, stated in the page:** an undo goes back to the file the game shipped
with, never to another mod. A game file has one keeper (`.bak`), and a second
install does not replace it. That is the safer of the two for a game folder.

**Marked, not built:** a rollback of two installs at once, and an install of a room
package or a data table. Only `.cvr` layout files have an install path, and the
shipped build keeps its rooms and tables inside `Content\Paks` (D4).

**Tests:** 5 in `Cvr.Core.Tests/ModUndoTests.cs`: a folder packed first with its
bytes, an undo with its counts, an undo that takes away a new file, a mod that is
not installed, and a second install undone to the game's own file. D6 records the
shelf decision.

## Phase 27 — Changes view [BUILT, part marked]

The edited map beside the original, room by room, with a revert button. It reads
`LayoutDiff`, the same comparison the writer's diff already uses, so the page and
the file cannot tell two stories.

A **Changes** tab lists every room that differs, with the file on the left and the
layout on the right: place, save flag, size, type and music. **Put this room back**
reverts one room; **Revert the whole layout** loads the file again.

**Measured 12 December 2026** on `MAP_000.cvr` in the source project:

```
$ curl -X POST /api/save  { "room": "DAC_000", "save": true }
$ curl /api/changes
"total":1, "changed":1, "rooms":[{ "room":"DAC_000", "kind":"changed", "text":"DAC_000 changed: save",
  "before":{"x":-10,"z":2,"save":false,"width":2,"height":2,"type":"Normal","music":"BGM_DarkChapel"},
  "after":{"x":-10,"z":2,"save":true,"width":2,"height":2,"type":"Normal","music":"BGM_DarkChapel"},
  "canRevert":true }]
$ curl -X POST /api/changes/revert  { "room": "DAC_000" }
"reverts":"DAC_000", "was":"DAC_000 changed: save", "changes":{"total":0}
```

One revert took the layout from 1 change to 0. The write went to the session, not
to the game folder; the file on disk was only read.

**What a single-room revert covers:** a room the edit added (it is removed), a room
that moved (it goes back to its cell), and a changed save flag (it is set back).
**Marked, not built:** a removed room and any other field need **Revert the whole
layout**, and the page says that per row instead of doing half a job.

**Tests:** the room diff the page shows is `LayoutDiff`, covered by 8 tests in
`Cvr.Core.Tests/LayoutDiffTests.cs`. The revert path is covered by that core and by
the HTTP check above; no new unit test was added for it.

## Phase 28 — Seed browser [BUILT, order unproven]

Pick a seed, see the map it makes, keep the good ones. A **Seeds** tab takes a seed
text, shows the layout it picks, opens that map in the map editor, keeps the good
ones, and forgets the rest. Kept seeds live in `seeds.json` in the toolkit's state
folder.

**The pool order is still unproven, and the page says so in words at the top:**
"The pool order is not proven. The pool is in the order the folder reader returns.
One game run with a known seed confirms it." Every kept seed records
`orderProven: false` until a run changes it.

**Measured 12 December 2026:**

```
$ curl /api/seeds            -> count 0, orderProven false
$ curl -X POST /api/seed/keep { "text": "my-run-7" }
  kept { text: my-run-7, layout: MAP_Base.cvr, seed: 455518639, orderProven: false }
$ curl /api/seeds            -> count 1
$ curl -X POST /api/seed/forget { "text": "my-run-7" }  -> count 0
```

**Marked, not built:** the order proof. It needs one recorded game run with a
known seed and a listing of `Maps` in the order the game read it. **[HUMAN]**
**[BLOCKED]**

**Tests:** 5 in `Cvr.Core.Tests/SeedShelfTests.cs`: an empty shelf, two kept seeds
newest last, a text kept twice held once, a forget and a second forget, and a list
that will not read. The seed rule itself is covered by `SeedPickTests`.

## What needs your hands, in this part

| Item | Phase | Why |
| --- | --- | --- |
| Judge the property editor and the new tabs | 22, 25 | "Beautiful" is a human call, and only you know the labels you want |
| Place actors and judge the room flow | 24 | Layout quality is design, not validation |
| Install a mod into the shipped build and roll it back | 26 | Only you should write into `C:\Games\CVR` |
| One game run with a recorded seed and folder listing | 28 | That is the pool order proof |

## What stays blocked

Art decode is stopped by a limit, not by a missing file: the game keeps its Oodle
decoder inside `CVR-Win64-Shipping.exe` and exports none of it, and no `oo2core`
file exists on this machine at any path. It is named, it is not faked, and no page
draws a placeholder for it. See D3, D3a and D3b in [DECISIONS.md](DECISIONS.md).




---


## Seen, 12 December 2026

Nine phases were built before anyone saw the page. Then a headless run took ten
pictures with Playwright's own Chromium, on the source project, and I looked at
each one. `npm run shots` takes them again; they are in `docs/shots/`.

| Shot | What it shows |
| --- | --- |
| `01-tabs-and-map.png` | the tab bar over the map editor |
| `02-packs.png` | the Packs shelf with one pack |
| `03-textures.png` | the Textures shelf with a 192 × 192 png |
| `04-scripts.png` | the Scripts shelf with one `.cs` |
| `05-properties-chest.png` | 23 properties of a chest, 11 writable |
| `06-drops.png` | the enemy drop table, 13 rows |
| `07-placement.png` | a copy placed by number: 68,461 → 71,257 bytes |
| `08-changes.png` | the save flag beside the file, and **Put DAC_000 back** |
| `09-seeds.png` | a picked seed, and the pool order said to be unproven |
| `10-mods-undo.png` | one mod installed, with **Undo** beside **Remove** |

**What the pictures showed, and what changed:**

- **The shelves were empty.** The server read `<state>/packs` while the command
  line and the docs wrote `<state>/content/packs`. One root now: the shelves are
  under `<state>/content`.
- **A kept seed lost its text.** The list was read without the camelCase rule, so
  every kept seed came back empty. Fixed, with a test that reads a seed back.
- **The shelves looked like a form in the corner.** Now one centred column on the
  same ink as the map panels, a card per item, and an empty shelf that says what
  the shelf is for instead of a grey line.
- **A property name ran past the panel edge.** It ends in an ellipsis now.
- **The actor list was a dump.** It is four lines with its own scroll and "… N more".
- **A change line stretched across the page.** The count chip and the file it
  compares against now share one line, left aligned.
- **The place click could not work.** A click needs a room's size, and the size
  comes with room art, which needs the game's own Oodle decoder. The two click
  buttons are off with that reason in words, the typed **Copy actor** works, and
  the shot shows it. This raised the marks from 11 to 12.

---

# Part two — the rest of the game

Written 13 December 2026, from the plan approved on this day. Part one (phases 1 to 28) is built. This part covers the game beyond the layout: rooms, enemies, items, chests, flags, audio, text, saves, packaging, validation and the agent surface.

**Rules for every phase.** No Unreal Engine. Every panel works from files. Every write makes a copy, reads it back, compares it with what was there, and keeps a `.bak`. The source project comes first; `C:\Games\CVR` stays read-only until the loader and the pak work are proven. A test uses a real file from his game where one exists, and a small fixture otherwise.

## The shared base

| Piece | What it is | State |
| --- | --- | --- |
| Table engine | Any DataTable read through the property writer; one value set in a copy; read back; every other value compared; dry run | **Built** (phase 29). `Cvr.Core/Tables` |
| Package writer | Room, table and string copies, written and read back | Built for rooms and tables. Sound and string writers are not |
| Reference check | Music id, enemy class, item row, flag and string key looked up before a write | **Built** (phase 63). `Cvr.Core/Validation` |
| Edits folder and gate | Every copy lands in the toolkit's edits folder; install only after checks | **Built** (phase 64). `InstallGate`, `cvr gate`, `/api/gate` |

## Phases 29 to 67

| Phase | Tool | File or format | Test | UE | State |
| --- | --- | --- | --- | --- | --- |
| 29 | Room sheet | `DT_RoomParameter` (SRoomParameter) | real `DAC_000` row, edit and read back | no | **Built** |
| 30 | Layers | room `.umap`, `BP_RoomLayer` (3 in `DAC_000`) | real room, move a layer | no | **Built** |
| 31 | Starts and doors | `.umap` `BP_PlayerStart` and door actors, `DT_LogicParameter` | `DAC_000`: add a start, link a door | no | **Built** |
| 32 | Collision | room tile map, `TS_Collision` | read first, fixture after | no | **Built** |
| 33 | Room art | `*_BG1..BG4`, `*_FG` packages | real `DAC_000_BG1`; the source was searched: 0 of 11 tile sheets keep a PNG | no | Plan (**0 of 112 rooms**; the layers read, no picture) |
| 34 | Enemy sheet | `DT_EnemyParameter` (SEnemyParameter) | real `Skeleton` row | no | **Built** |
| 35 | Placement palette | `.umap` `BP_EnemyPlaceholder` (`DefaultSpawn`, `DefaultWeight`) | `DAC_000`: add a Skeleton | no | **Built** |
| 36 | Spawner rules | `DT_SpawnerParameter` | real `Zombie` and `MedusaHead` rows | no | **Built** |
| 37 | Patrol | `BT_*` trees and `BTT_*` tasks | real `BT_FleaMan`; view from the task blueprint | no | **Built** (read only) |
| 38 | Item sheets | 8 item tables and `DT_ItemParameter` | real `Potion` and weapon rows | no | **Built** |
| 39 | Drop grid | `DT_EnemyDrop`, `DT_CandleDrop`, `DT_CandleDropGroup` | real rows, 13/11/6 | no | **Built** (single values built in 23) |
| 40 | Enemy to item link | `DT_EnemyDropParameter`, `BP_Enemy` | real pool, 114 ratio units in 10 items | no | **Built** (read only) |
| 41 | Chest sheet | `.umap` `BP_ItemChest`: `EventFlag` into its logic row, `MimicChance`, sprite | real `DAC_000` chest | no | **Built** (`MimicChance` marked) |
| 42 | Container rules | candle and crate drop groups | real tables | no | **Built** |
| 43 | Flag browser | save `EventFlags`, `Object/RoomEvent`, `DT_LogicParameter` | 3 flags in `Data0.sav`, paired with 5 event assets | no | **Built** (read only; pairs, no write) |
| 44 | Progression graph | `DT_ProgressionParameter`, `DT_RequirementParameter`, `ProgressionList` of `Data0.sav` | 10 unlocks, 23 gates, 10 of 10 in the save | no | **Built** (read only; a map, no write) |
| 45 | Item graph | `DT_ItemParameter`, its 7 kind tables, `DT_EnemyDropParameter`, save lists | real `Potion` and `Knife` rows | no | **Built** (read only; one card per item). The row's earlier title was Logic editor: `DT_LogicParameter` is 229 rows with one field `Target` (`map` or empty), so it holds no door link to edit and no editor is built |
| 46 | Music sheet | `DT_MusicParameter` and room `MusicId` | real `BGM_DarkChapel`, preview in the page | no | **Built** |
| 47 | Sound assignment | `DT_*` rows and room or actor references | real rows | no | **Built** |
| 48 | Track replacement | `DOS_DarkChapel.uasset` (13,335,456 bytes), its WAV header and the bytes it stores | real track read, and the answer is no | optional | **Not built**: the audio is compressed, the WAV header declares 18,560,000 bytes and the package stores 13,325,272 at 8.00 bits per byte; no Ogg stream; a replacement needs the game's encoder |
| 49 | Art browser | the PNG a source texture keeps | 27 of 744 textures cut to a PNG | no | **Built (in part)**: 27 of 744 textures show; the other 717 keep no PNG stream and their pixels are the Oodle blob |
| 50 | Sprite replace | same-size PNG into a texture, in a copy | real `TEX_BoneArcher_Arrow` 32 × 6, 232 → 81 bytes, rest unchanged, read back | optional | **Built (in part)**: the same 27 can be replaced, at the same size only, in a copy; the 717 cannot, and no replacement is proved to load in the game |
| 51 | Flipbooks | `FB_*` PaperFlipbook, `SP_*` sprites | real `FB_DeathSigil`, 5 frames; pixels need the game's decoder | yes | **Built** (frames read, no picture) |
| 52 | String editor | `ST_GameText`, `ST_SystemText`, `ST_ScenarioText` | real keys, edit and read back | no | **Built** |
| 53 | Locres | `en/Game.locres` (83,758 bytes) | byte round-trip on a copy | no | **Built** |
| 54 | Where text shows | `UW_*` widgets, `DT_RichTextStyle`, `DT_RichTextImage` | `MenuText_Save` in two widgets | no | **Built** (read only) |
| 55 | Save reader | GVAS (`Data0.sav` 101,292; `System.sav` 1,787) | byte round-trip | no | [BUILT] tag: name, complete type name (name, count, inner types), size, flag byte (0x01 index, 0x02 GUID, 0x10 true), optional index, optional GUID, value; save 3, packages 522/1012, engine 5.4.4, 76 custom versions; both files round-trip |
| 56 | Save editor | items, flags, counts, upgrades | copies of `Data0.sav`: `DeathCount` 5 → 7; a flag set and cleared back to his bytes; an item and a progression entry added and removed back to his bytes; the panel shows 745 rows, the status bar 745 | yes | **Built** |
| 57 | Seed test run | a run with a known seed, on a copy | a run folder holding seed 7, the folder, the time and 2 input hashes, read back; one byte changed in one input is caught | no | **Built (prepared, not started)**: he starts the game once |
| 58 | Two runs compared | same seed, same result, or the difference by file and field | two runs on copies: one changed byte named at offset 100; two seeds say so first; `DeathCount` 5 against 7 named | no | **Built** |
| 59 | Pack v2 | layout, table rows, strings and art, with hashes | a temp pack, read back with the file list compared | no | **Built** (writer and reader; no panel) |
| 60 | Install to source | copy with `.bak`, then undo | a real 3-file pack on a temp project copy: 2 replaced, 1 added, every hash back after the undo | no | **Built** (no panel) |
| 61 | Pak and utoc | `CVR-Windows.utoc` and `.ucas` | read: version 6, 13,844 entries, 32,786 blocks, directory index 508,709 bytes with 1,621 plain `.uasset` names | no | **Read, not written** (D needs the encoder and a container writer) |
| 62 | Install into `C:\Games\CVR` | a real pak in `Content/Paks` (choice B), backup folder and restore | a version 11 pak with one edited table installed on a temp folder, read back, removed; the 5 packages unchanged | no | **Built in part**: the pak writer and install are proved; a mount needs the game's own cooked table, which is Oodle-compressed and stopped by the Oodle limit |
| 63 | Validation rules | music id, enemy class, item row, chest flag, door logic, duplicate room, room size, requirement, string, texture size | 0 errors on the untouched install; fixtures fail | no | **Built** |
| 64 | Install gate | dry-run every write, read back, list what stays unproven | same | no | **Built** |
| 65 | MCP tools | one tool per panel, same core calls | tests mirror the CLI | no | **Built** (for the panels that exist) |
| 66 | Resources and prompts | rooms, tables and saves as resources | `cvr://rooms`, `cvr://tables`, `cvr://save` read after one tool call; three prompts | no | **Built** |
| 67 | Write safety | edits folder only, explicit confirm, audit log | a refused write leaves no file; an outside path is refused by name; each write lands in `.cvr-audit.jsonl` | no | **Built** |

## Phase 29 — Room sheet [BUILT]

**What a person does.** Opens **Game data**, picks **Rooms**, picks a room, and changes its width, height, music, time limit or doors in place. Each value has the game's own name beside it and a word for its kind.

**File.** `Content/DataTable/DT_RoomParameter.uasset`, row struct `SRoomParameter`. A value keeps a build suffix in the package, so `RoomWidth_11_71F1…` shows as `RoomWidth`.

**What the table really holds.** The file has 119 rows, and a row holds only the values it sets. `DAC_000` holds five: `RoomWidth` 2, `RoomHeight` 2, `DoorList`, `MusicId` `BGM_DarkChapel`, `TimeLimit` 15. `Transition` holds `RoomOffsetX`, `RoomType` and `DoorList`. A row with no value for a sheet name simply does not show that name; nothing is invented.

**Test.** `TableTests` reads the real row and writes `RoomWidth` 2 → 3 into a copy. The copy reads back 3, the 119 row names are unchanged, the game's own file still reads 2, and every other value compares equal. The page shot `docs/shots/11-game-data-rooms.png` shows the same write and its note.

**Read only.** `RoomType` is an enum, and `DoorList` is an array: this build reads both and writes neither. A row that does not hold a value cannot have one added.

## Phase 53 — Locres [BUILT]

**What a person does.** Opens **Game data → Text** and picks **Game.locres** beside the three string tables, so the file that holds a line does not have to be known first. The picker, box, search, **Set text** and **Check only** are the same as phase 52.

**What the file holds, measured 13 December 2026.** 83,758 bytes, version 3, its text table at byte 51,227. Three namespaces in file order: `GameText` (1,307 keys), `ST_ScenarioText` (2) and `SystemText` (103) — 1,412 keys, the same count as the three string tables. The text table has 1,233 texts, and 78 of them are shared by more than one key.

**The layout this build reads.**

| Part | Bytes |
| --- | --- |
| Magic | 16 |
| Version | 1 (3) |
| Place of the text table | 8, an absolute offset |
| Entry count, namespace count | 4 + 4 |
| Per namespace | name hash, name, key count |
| Per key | key hash, key, source hash, text index |
| The text table | count, then each text and the count of keys that use it |

**Name hashes are checked, not trusted.** Version 3 keeps a CityHash64 value of each namespace name and each key, folded to 32 bits. This build computes that value and refuses a file where it does not match: all 2 namespaces and all 1,412 keys in his file match, so the check is real.

**Read then write with no change gives the input bytes.** The writer rebuilds the header, the same namespaces and keys with the same hashes, and the text table, then compares. A copy written with a key's own text has the same SHA-256 as his file, 83,758 bytes.

**A shared text is split, not shared.** 78 texts are used by more than one key. Writing one of them adds a new text for that key, lowers the old count by one, and leaves the other key alone; the test proves both keys then read their own text.

**A file that does not fit is refused with a sentence.** A cut file gives `ends at byte … but holds …; its size does not match`; a wrong first byte gives `does not start with the locres magic`; version 2 gives `states version 2, which this build does not read`; a name hash that does not match gives `keeps the hash … beside the key …, but its name hashes to …; the name does not match its hash`; a key that is not there gives `has no key named …`.

**What wins between the locres file and the string tables.** This build cannot tell which one the UI shows, and does not guess. It measured the two against each other instead: all 1,412 keys match and all 1,412 texts are equal, so today the question has no effect. The gate holds them equal with `LOCRES_DIFFERS`: a key that reads one way in the file and another in the tables is a warning that says to change both. His folder gives 0 errors, 0 warnings, 5 unproven.

**Not tested.** Only version 3 is read. Version 2 (CRC32 name hashes) and the legacy form with no magic and inline text are refused, not read; his game holds no such file, so neither is tested. The source hash beside each key is kept as it is and not recomputed, because it is Unreal's own string hash and nothing in this build compares it.

**Test.** `LocresTests` (8): the real file reads with 1,412 keys, the three namespaces in file order, the text table at byte 51,227 and 78 shared texts; a copy with no change has the same SHA-256; `ItemName_ThousandYearEgg` set to `Thousand Year Egg` reads back and his file is unchanged; a shared text splits and the sibling key keeps its own; a two-line text writes and reads back; a dry run keeps nothing; a cut file, a wrong magic, version 2, a wrong name hash and a missing key are refused with a sentence; and a key that reads two ways is a warning the gate gives, while his own folder gives none. `TextApiTests` (5): the locres file sits in the picker with the tables, reads 1,412 keys with their namespace, and a text checks in a copy and writes nothing. Shot: `docs/shots/30-locres.png`.

**Not built.** A key cannot be added or removed. The source hash is not recomputed. Only the `en` locale is picked; another culture would need its own file.

## Phase 52 — String editor [BUILT]

**What a person does.** Opens **Game data → Text**, picks one of the three string tables, types part of a key or its text, and picks a key. The text sits in one box to edit, and a longer text wraps in the box and in the list, so nothing is cut. **Set text** writes the value in a copy of the table and reads the copy back; **Check only** deletes the copy.

**What the real files hold, measured 13 December 2026.** The asset library returns each string table as raw bytes, so this build reads and writes that payload itself:

| Table | Bytes | Table id | Keys | First key |
| --- | --- | --- | --- | --- |
| ST_GameText | 223,905 | GameText | 1,307 | ItemName_QuickSlide |
| ST_SystemText | 19,507 | SystemText | 103 | MenuText_Save |
| ST_ScenarioText | 1,843 | ST_ScenarioText | 2 | IntroText_0 |

The payload is a 13-byte header of zeros, the table id, the key count, then that many key and value pairs, then 4 bytes of zeros. Every byte is read, so nothing is skipped; the page says so. The keys come out in the order the file keeps them.

**Read then write with no change gives the input bytes.** The writer rebuilds the payload and the library writes the package. For all three tables the rebuilt file has the same SHA-256 as the input, so the rebuild is exact and a value's length may change freely. That test comes before the panel, as asked.

**A file that does not fit is refused with a sentence.** A file cut inside the payload gives `'short.uasset' is not a package this build can open: …`; a key count that runs past the end gives `ST_ScenarioText holds a length of 99 at byte … which runs past the file; its size does not match. Nothing was read.`; a payload header that is not the 13 zero bytes gives `starts with a header this build does not read (…); its version does not match.` A key the table does not hold gives `ST_SystemText has no key named 'NoSuchKey', so nothing was written. A key cannot be added by this build.`

**The gate learns no new rule, and the unproven list does not move.** The gate reads the three tables now, so `STRING_KEY_MISSING` holds 1,412 real keys. It stays unproven for one reason only: no table this build reads names a string key. Rooms name a music track and chests name a save flag, and both are checked by their own rules. Nothing else in his game asks for a string key, so there is nothing to catch yet; when a table that names one is read, the same rule answers without a change.

**Test.** `StringTableTests` (7): the three real tables read with 1,307, 103 and 2 keys, the ids above, the first keys above, and nothing skipped; a copy written with each table's own first value has the same SHA-256 as the file; `MenuText_Save` set to `Continue` reads back, the other 102 keys are unchanged, and his own file still reads `Save`; a long two-line text writes and reads back with its line break; a dry run keeps no file; a cut file, a count that runs past the end and a wrong header are refused with a sentence. `TextApiTests` (3): `/api/strings` gives 103 keys in file order, a long text checks in a copy and writes nothing, and a missing key is a typed 400. The gate fixture: a key a table names and the tables do not hold is an error, a held key gives none, and with no reader it stays unproven. Shot: `docs/shots/29-text.png`.

**Not built.** A key cannot be added or removed, only its text changed. A text with a character above 127 is written as UTF-16, which no real value in these tables needs yet. Phase 53, the locres file, is its own turn.

## Phase 47 — Sound assignment [BUILT]

**What a person does.** Opens **Game data → Sound**, picks a room and a track, and sets the track the room plays. The room's `MusicId` is written with the table engine in a copy of `DT_RoomParameter`, and the copy is read back. **Check only** deletes the copy. A search box and a list of every room with its track sit under the form.

**What the real tables hold, measured 13 December 2026.** 119 room rows and 69 tracks. `DAC_000` plays `BGM_DarkChapel`; the whole DAC area plays the same track. 65 tracks are played by no room, and 8 room rows hold no `MusicId` at all; both counts are shown, and neither is called an error.

**The engine learns one small read.** `GameTables.ReadFile` reads a written table copy by its path, so a copy outside a game folder can be read back. `Read` calls it, so there is still one reader.

**The gate learns no rule, and the unproven list does not move.** A name a room does not hold is already an error through `MUSIC_MISSING`, which reads the same two tables. An unused track is not an error: the game holds tracks for scenes and for later areas, so a rule there would report 65 false problems. The assignment writes the same field the existing rule checks, so the check covers it.

**Test.** `SoundTests`: the real tables give 119 rooms and 69 tracks, `DAC_000` on `BGM_DarkChapel`, and the track's use list names the room; `DAC_000` set to `BGM_LostVillage` in a copy reads that track, `DAC_001` keeps `BGM_DarkChapel`, 119 rows stay, and the game's own row still reads `BGM_DarkChapel`; a dry run keeps no file; `BGM_NoSuchTrack` and the room `NO_000` are refused with a sentence that names each. Shot: `docs/shots/28-sound.png`.

**Not built.** A track cannot be played (no audio decoder), a room row cannot be added, and no other sound reference is assigned: the world's sound actors are not in a table this build reads.

## Phase 46 — Music sheet [BUILT]

**What a person does.** Opens **Game data → Tables → Music**, picks a track such as `BGM_DarkChapel`, and changes its loop points or its random group in place. The sheet is the phase 29 table engine, with the same cards, Set and **Check only**.

**What the table holds, measured 13 December 2026.** 69 rows, 225 writable values. `BGM_DarkChapel` holds the wave `DOS_DarkChapel`, `LoopStart` 745472, `LoopEnd` 4640001 and `RandomGroupId` 3. A room names one of these rows in its `MusicId`, and the room sheet and the gate already check that name.

**The engine reads one more shape.** A wave value is an object that points into the package's imports. Until now the table showed the word `object`; it now shows the name the value holds, so the sheet reads `DOS_DarkChapel`. This is a read of an import index the editor already handles for room actors, not a new writer.

**The gate learns one rule.** `MUSIC_LOOP_INVALID`: a track whose `LoopEnd` is not after its `LoopStart` is an error, because the game loops between the two samples. All 69 rows have a valid range, so the rule passes and the unproven list stays at 5.

**Test.** `MusicTests`: the sheet exists and the table has 69 rows; `BGM_DarkChapel` reads a range whose end is after its start; `LoopStart` + 1024 is written to a copy, the copy reads the new start with the same end and 69 rows, and the game's table still reads the old start; `soon` is refused with its own value and "nothing was written"; a fixture row that loops from 1000 to 500 fails the rule with the file, the row and `LoopEnd`, and a row that loops 500 to 1000 passes. Shot: `docs/shots/27-music.png`.

**Not built.** The page cannot play the track: the game stores it as a compressed wave inside a package, and this build has no audio decoder or player, so there is no preview. Changing the wave itself is not offered; only the loop points and the group are written.

## Phase 36 — Spawner rules [BUILT]

**What a person does.** Opens **Game data → Tables → Spawners**, picks a row such as `Zombie`, and changes the spawn radius, the safe zone, the off-screen switch, the maximum count or the delay in place. The sheet is the phase 29 table engine and has the same cards, Set and **Check only**; no new writer.

**What the table holds, measured 13 December 2026.** Nine rows, each named for an enemy: `Zombie` (SpawnRadius 500, MaxSpawnCount 5), `Ghoul`, `MedusaHead` (OffScreenSpawnV true, SpawnDelay 2, SpawnRadius 300, SafeZoneRadius 400, MaxSpawnCount 8), `GorgonHead`, `Ghost`, `Gelso`, `Altair`, `WingedGuard` and `WingedSkeleton`. A row holds only the values it sets, so `Zombie` shows two of the five names and nothing is invented.

**The gate learns one rule, and it passes.** `SPAWNER_ENEMY_UNKNOWN`: a spawner row whose name is not a row of `DT_EnemyParameter` is an error, because the row is the enemy the game spawns. All nine names are enemy rows on his install, so the rule finds nothing and the unproven list stays at 5. The enemy table is read by the same pass as before; `DT_SpawnerParameter` joins the tables the loader reads, which adds a few milliseconds. When the enemy table cannot be read, the rule says it cannot tell instead of passing.

**Test.** `SpawnerTests`: the sheet exists and the table has nine rows; the real `Zombie` reads 500 and 5, and `MedusaHead` reads 300, 400 and 8; `SpawnRadius` 500 → 600 is written to a copy of the table, the copy reads 600 with nine rows, `MaxSpawnCount` 5 and `MedusaHead` at 300, and the game's own table still reads 500; `wide` is refused with its own value and "nothing was written"; a fixture row named `NoSuchEnemy` fails the rule with `DT_SpawnerParameter.uasset` and the row, and the real tables raise none. Shot: `docs/shots/26-spawners.png`.

**Not built.** A spawner row cannot be added or deleted, and the sheet cannot be installed; the table engine says both, as it does for every sheet.

## Phase 35 — Placement palette [BUILT]

**What a person does.** Opens **Game data → Place**, picks a room of the open layout, and sees its enemy placeholders: the enemy each spawns, its weight and its place. The palette is the 73 rows of `DT_EnemyParameter`. A placement copies a placeholder that is already in the room to a typed place, sets `DefaultSpawn` to the enemy picked, sets `DefaultWeight` when a weight is typed, and reads the copy back. **Check only** deletes the copies.

**What the real room holds, measured 13 December 2026.** `DAC_000` has three placeholders: `BP_EnemyPlaceholder_C_6` spawning `Skeleton` at (864, 0, 608), `_C_7` spawning `Valkyrie` at (288, 0, 1408) and `_C_8` spawning `Skeleton` at (1984, 0, 1312), each with weight 2.

**The engine is used twice, not copied.** `RoomEditor.Place` copies the placeholder into a temporary package, and `RoomEditor.SetProperty` writes the enemy and the weight in the next copy. Both are the writers every room edit uses. `Place` gained a rotation switch: a start's capsule has no rotation, and a placement needs the copy without a turn.

**The gate learns no rule here, and the unproven list does not move.** The enemy a placeholder names is checkable, but not in the pass the gate already makes: reading one placeholder's `DefaultSpawn` opens its package again, and the rooms hold one to four placeholders each, so the check would add about ten seconds to every gate run. The panel checks the name against `DT_EnemyParameter` before it writes, and refuses a name the table does not hold. The roadmap row says this rather than hiding it. The untouched install still reports **0 errors, 5 unproven, 0 warnings**.

**Test.** `PlacementTests`: the real room reads its three placeholders and the palette holds `Skeleton` and `Ghoul`; `Ghoul` with weight 3 at (100, 0, 200) is placed in a copy, the copy reads four placeholders with the new one spawning `Ghoul` at that place, the other three keep their spawn, weight and place, and the game's room still reads three; a dry run keeps no file and no temporary copy; `NoSuchEnemy` is refused with "no row named" and a chest is refused with "not an enemy placeholder". Shot: `docs/shots/25-placements.png`.

**Not built.** A room with no placeholder cannot get its first one here; the panel says so. A placeholder cannot be deleted or turned, and its sprite scale is shown read only.

## Phase 43 — Flag browser [BUILT, READ ONLY]

**What was opened first, and what it holds.**

| Opened | Holds |
| --- | --- |
| `Saved/SaveGames/Data0.sav` (101,292 bytes) | `EventFlags` is a set of names with **3** values: `STR_000_Intro`, `FIRST_GAME_START`, `END_000_Item_2` |
| `DT_LogicParameter` (229 rows) | one field, `Target`; a row is a room or a door, such as `STR_000_Start` → `map`, `DAC_000_0_0_Left` → `map`, `STR_000_1_0_Right` → none |
| `Object/RoomEvent` (5 packages) | an event asset is `BP_<flag>.uasset`, so its name is the flag: `BP_STR_000_Intro`, `BP_END_002_Dracula`, `BP_DraculaStone`, `BP_DraculaThreeStones`, `BP_DraculaWineglass` |

**So the logic table pairs with no flag.** No row of `DT_LogicParameter` holds a flag field: 0 of 229. A row names a room and a target, which is a door, not a flag. The row says this with the number, rather than putting two columns side by side and letting the reader believe a pairing.

**The pairing is the save against the room events.** One card per flag, in one of four states.

| Flag | The save | The assets | State |
| --- | --- | --- | --- |
| `STR_000_Intro` | holds it | `BP_STR_000_Intro`, `GM_Main` | paired |
| `FIRST_GAME_START` | holds it | none | in the save, no asset names it |
| `END_000_Item_2` | holds it | none | in the save, no asset names it |
| `END_002_Dracula` | does not hold it | `BP_END_002_Dracula` | an asset names it, the save never set it |
| `DraculaStone`, `DraculaThreeStones`, `DraculaWineglass` | does not hold it | their own `BP_` asset | an asset names it, the save never set it |

The panel says this in one line above the cards: "The save holds 3 flag(s); 5 event asset(s) name one; 2 flag(s) are in the save with no asset naming them, and 4 event flag(s) are named by an asset and not set in the save." An orphan card is marked with a line down its left side, and **Orphans only** hides the paired ones.

**A whole name, not a piece of one.** The first run paired `DraculaStone` with `BP_DraculaThreeStones`, because one name is inside the other. The reader now needs the bytes before and after a name to be outside `A-Za-z0-9_`, and a test holds that: `DraculaStone` pairs with `BP_DraculaStone` and with nothing else.

**Read only, and nothing changes.** This view reads the save, the event packages and the table, and writes nothing; the panel says so in its blurb.

**A file that does not fit is refused with a sentence.** No save gives `there is no save at '…', so the flags were not read. A save of this game is Saved/SaveGames/Data0.sav.`; a save with no `EventFlags` gives `'Data0.sav' holds no EventFlags property, so there is no flag to pair`; a save that cannot be read names the reason.

**The gate learns no rule, and the row says why.** "A flag in the save with no asset naming it" is not a fault: a chest or the game's own code can set a flag, and his save holds two such flags that are on the normal path. A rule on that would warn on a good save. The chest rule of phase 42 already checks the flags that a chest sets, and it stays.

**Not tested.** A flag whose name the game builds at run time would look absent; nothing in this save shows such a name. Only `EventFlags` is read: a bool property such as `FirstTimeFlag` is not a flag of this list. Only the `Object/RoomEvent` and `System/GameMode` folders are searched for a name, so an asset elsewhere that names a flag is not paired.

**Test.** `FlagPairTests` (7): the save holds 3 flags and is 101,292 bytes; `STR_000_Intro` pairs with `BP_STR_000_Intro` and `GM_Main`; `FIRST_GAME_START` is in the save with no asset; `END_002_Dracula` is named by an asset and not in the save; `DraculaStone` pairs only with its own asset; the logic table is 229 rows with 0 flag fields; a game with no save is refused with a sentence. `FlagApiTests` (2): the route pairs the real save with the real assets, and a game with no save is a typed error. Shot: `docs/shots/36-flags.png`.

**Not built.** No flag can be set, cleared or added here, and no event asset is changed.

## Phase 45 — Item graph [BUILT, READ ONLY]

**The phase was asked for as an item graph, and that is what it is.** The roadmap row here said "Logic editor" over `DT_LogicParameter`. That table is read (229 rows, one field `Target`, every target `map` or empty), but it holds no door link to edit, so no editor was built and none is claimed.

**The four questions, answered from the files before any panel.**

| Question | Answer |
| --- | --- |
| What does an item's use point at? | A weapon or a special row holds a `SpawnClass`, a soft object path. `Knife` names `/Game/Character/Player/Soma/Weapon/Knife/BP_Knife`, so the class is `BP_Knife_C` and its package is `Content/Character/Player/Soma/Weapon/Knife/BP_Knife.uasset`, which is there. 103 weapon rows and 76 special rows name a class this way. A consumable row holds `EffectValue` and `TimeLimit`, and its `SpecialEffect` is empty in all 119 rows. |
| Does the save hold it? | Yes: the save has eight item lists and they hold **745** names between them, the same count as `DT_ItemParameter`. `Potion` sits in `ConsumableList`, which holds 119 names. The panel says "the save's list", not "you own it": a list holds every row of its kind. |
| What does an item name that has no row? | Nothing: every class a kind row names has a package. 0 of them is broken. |
| **A pool or a save list that names an item with no row** | **0** here: the 13 pool rows are all `DT_ItemParameter` rows, and every name a save list holds is a row. The fault is still a fault on the card, with its own sentence, so a mod that names an item it does not ship shows there. |

**The shape: one card answers "what is this and what uses it".** Five parts in one card:

1. **What it is** — the base row: `IconIndex`, `ItemLimit`, `ItemType`, tier and exclusivity.
2. **Its kind row** — which of the 7 kind tables holds it, and what that row says.
3. **What it points at** — the class of a weapon or a special, with "package found" or "no package".
4. **Where it can drop** — the pool rows named after it, each with its weight and its share of the pool. `Potion` is 27 of 114, so 23.7%.
5. **What holds it** — the save lists that hold the name, with their counts.

**The fault is on the card, in the panel's own words.** A name a pool holds with no row says: *"A drop pool names this item and DT_ItemParameter holds no row for it. A run that rolls this drop has nothing to give, which is the fault that breaks a run."* A name a save list holds with no row says which list. A class with no package says the class and the path. The head line also counts every such name for the whole game.

**A candle drop is a pickup, not an item**, and the card says so rather than leaving a reader to wonder: `HeartSmall` is a `DT_CandleDropParameter` row, no kind table holds it, and `DT_ItemParameter` does not.

**A file that does not fit is refused with a sentence.** No `Content` folder: `the game has no Content folder at '…', so no item was read.` A missing table names itself: `the item graph needs DT_ItemParameter, and no table at '…'` — the tool's own sentence is kept as it is.

**The gate learns no rule, and the row says why.** The fault lives on the card. The gate's facts hold room packages and save flags, not the item tables; a rule there would widen a record that ten test files build by hand, and his tables have no such name to catch. A mod that ships a pool row naming a missing item is the case to watch, and that is a table, not an install the gate proves.

**Not tested.** `IconIndex` is a number into an icon atlas; this build does not resolve which picture it is. Only the first `.sav` is read. A chest holds an `EventFlag`, not an item name, so a chest's item is not in this graph; nothing in a chest names an item row, which is why the chest half of the fourth question has no row to show.

**Test.** `ItemGraphTests` (8): `Potion` gives its base row (limit 9), one kind row, the pool at 27 (23.7%) and `ConsumableList`; `Knife` names `BP_Knife_C` and its package is found; no name a pool or a save list holds is without a row; a candle name is a pickup; a name nothing uses is a card with no fault; the fault rule names a reference with no row; a game with no table and a game with no `Content` are each refused with a sentence. `ItemApiTests` (3): the route gives `Potion` with its pool and list, a name with no row is a card and not an error, and a call with no name is a typed error. Shot: `docs/shots/38-items.png`.

**Not built.** No item is given, taken or changed, no pool row is written, and no save is written.

## Phase 44 — Progression graph [BUILT, READ ONLY]

**The three questions, answered from the tables and the save before any panel.**

| Question | Answer |
| --- | --- |
| What does a requirement row require? | One field, `Requirement_4_<guid>`, an array of strings. **One array item is one way through**, and the names inside it, joined by a comma, are **all** needed. `Height` is `[DoubleJump]` and `[HighJump]`: either one. `Height++` is `[DoubleJump,HighJump]`: both. `ThreeStones` is `[EbonyStone,CrimsonStone,PhilosopherStone]`: all three. `SlideTunnelOrWallTraverseAndHeight` is four ways through: `QuickSlide,DoubleJump` or `QuickSlide,HighJump` or `PhantomDash,DoubleJump` or `PhantomDash,HighJump`. |
| Does the save's flags answer it? | **No.** A requirement names an unlock, not an event flag. The save answers it in another property: `ProgressionList`, which holds **10** names, the same 10 as `DT_ProgressionParameter`. So every one of the 23 gates is open in his save, and the row says the property it came from, not "flags". |
| Can a requirement name something with no row anywhere? | **Not here.** The requirement rows use exactly 10 names, `DT_ProgressionParameter` holds exactly those 10 rows, 0 names are missing and 0 rows are unused. The reader keeps the check, so a modded row that names an unlock with no row shows as **unproven**, not as met. |

**The shape: a map, not a table.** One card per unlock, in the order `ProgressionList` keeps them, joined by a spine with an arrow from card to card. Each card says its place ("2 of 10") and the gates it opens. A gate shows as a small chip under every unlock it names, with what the rest of that way needs:

- `Divekick` under `DoubleJump`: "on its own"
- `Height` under `DoubleJump` and under `HighJump`: "one of 2 ways"
- `Height++` under both: "with HighJump" and "with DoubleJump"
- `WaterPlungeAndHeightOrReach` under `DoubleJump`: "one of 3 ways"

An unlock the save does not hold still shows a card, marked "not in the save", so a card is never missing from the map.

**Unproven, never guessed.** A gate is open only when the save holds every name of one way through. It is closed when the save holds the list and no way is complete. It is **unproven** when it names an unlock with no row, or when the save holds no `ProgressionList`, or when there is no save at all; the panel says which of these happened.

**What cannot be shown, and the panel says so.** Which door or room asks for a gate is in no table: every row of `DT_LogicParameter` names a room and a target of `map` (227 rows) or nothing (2 rows), and no table field holds a gate's name. The names live in the game's own code (`BP_Player`, `BP_Soma`, `BP_Dracula`), and this build does not read code. So a gate here says what the save holds, not that a door opens.

**A file that does not fit is refused with a sentence.** No `Content` folder gives `the game has no Content folder at '…', so no requirement was read.`; a missing table names it (`the game holds no DT_ProgressionParameter.uasset under 'Content'…`). A game with the tables and no save is not refused: it shows the map with every gate unproven and a note that there is no save.

**The gate learns no rule.** A requirement that names an unlock with no row is a table a mod would ship, and the panel already marks it unproven. The gate checks what the toolkit installs, and no install writes these two tables, so a rule there would pass on every file it sees. The chest rule of phase 42 still checks the flags a chest sets.

**Not tested.** `SpecialEffect` and `EffectValue` on the three stones are read as two values of the row, and nothing links them to a requirement. A save whose `ProgressionList` holds a name outside the table shows that card marked "the progression table holds no row with this name" (the code path exists; his save has no such name). Only the first `.sav` in `Saved/SaveGames` is read.

**Test.** `ProgressionTests` (7): the save holds 10 of 10 and all 23 gates are open; `Height` gives two one-name ways, `Height++` one way of two names and `ThreeStones` one way of three; no gate names a missing unlock; the cards follow the save's order and `DoubleJump` opens `Divekick` alone and `Height++` with `HighJump`; a game with the tables and no save leaves 23 unproven; a game with no table and a game with no `Content` are each refused with a sentence. `ProgressionApiTests` (2): the route shows the 10 unlocks and 23 open gates, and a game with no tables is a typed error. Shot: `docs/shots/37-unlocks.png`.

**Not built.** No unlock can be gained or taken here, no requirement changed, and no save is written.

## Phases 49 and 50 — Art browser and sprite replace [BUILT IN PART: 27 OF 744 TEXTURES]

**What the source project holds.** `C:\Users\User\Documents\CVR\Content` has 744 texture assets, and **27 of them keep the artist's PNG inside the package**, after the cooked data. Those 27 cut out whole, and they are the art these two phases are built on:

| Texture | Pixels | File bytes |
| --- | --- | --- |
| `Character/Boss/Dracula/Texture/TEX_DraculaRisingRay_Tail.uasset` | 6 × 22 | 11106 |
| `Character/Enemy/BlackPanther/Texture/TEX_BlackPantherMorph_Drop.uasset` | 6 × 8 | 10892 |
| `Character/Enemy/BoneArcher/Texture/TEX_BoneArcher_Arrow.uasset` | 32 × 6 | 10286 |
| `Character/Enemy/ChosenUne/Texture/TEX_ChosenUne_Leaves.uasset` | 24 × 7 | 10373 |
| `Character/Enemy/KillerClown/Texture/TEX_KillerClownCardArrow.uasset` | 24 × 7 | 10367 |
| `Character/Enemy/Necromancer/Texture/TEX_NecromancerEffect.uasset` | 10 × 5 | 11056 |
| `Character/Enemy/Ripper/Texture/TEX_Ripper_Knife.uasset` | 16 × 6 | 10850 |
| `Character/Enemy/WingedGuard/Texture/TEX_WingedGuardSpear.uasset` | 63 × 6 | 11206 |
| `Character/Enemy/WingedSkeleton/Texture/TEX_WingedSkeleton_Spear.uasset` | 63 × 6 | 11144 |
| `Character/Player/Charlotte/Special/Texture/TEX_SpellCharge.uasset` | 5 × 32 | 10593 |
| `Character/Player/Soma/Special/Texture/TEX_CaveTrollTongue.uasset` | 16 × 2 | 10532 |
| `Character/Player/Soma/Special/Texture/TEX_WhipTail.uasset` | 16 × 5 | 10646 |
| `Character/Player/Soma/Weapon/Misc/Texture/TEX_PlayerShotshell.uasset` | 5 × 6 | 10126 |
| `Character/Player/Soma/Weapon/Rapier/Texture/TEX_PlayerSwordWhip_Sparkle.uasset` | 14 × 7 | 11022 |
| `Object/DamageTrap/FallingSpike/Texture/TEX_ChainLink.uasset` | 6 × 130 | 10506 |
| `Object/RoomEvent/Texture/TEX_IntroDracula_Wineglass.uasset` | 5 × 11 | 10929 |
| `UI/Config/Texture/TEX_ConfigSeparator.uasset` | 27 × 1 | 10572 |
| `UI/Guide/Texture/TEX_GuideSeparator.uasset` | 1 × 27 | 9976 |
| `UI/HUD/Texture/TEX_EffectIcon.uasset` | 76 × 7 | 10798 |
| `UI/HUD/Texture/TEX_EmptyBar.uasset` | 64 × 3 | 10518 |
| `UI/HUD/Texture/TEX_HealthBar.uasset` | 64 × 3 | 9742 |
| `UI/HUD/Texture/TEX_MagicBar.uasset` | 64 × 3 | 9724 |
| `UI/HUD/Texture/TEX_Star.uasset` | 7 × 7 | 10830 |
| `UI/Map/Texture/TEX_MapReticle.uasset` | 7 × 7 | 10089 |
| `UI/Map/Texture/TEX_PlayerIcon_Inner.uasset` | 4 × 4 | 9500 |
| `UI/Pause/Texture/TEX_ScrollBar.uasset` | 9 × 5 | 10133 |
| `UI/Widget/Texture/TEX_SpeelChargeFrame.uasset` | 10 × 4 | 9984 |

The other **717** keep no PNG: 656 hold the signature and not a PNG stream (phase 33's paragraph says what that form is), and 61 hold no picture at all. Every character sheet, every boss sheet and every background sheet is among the 717, so the art that a modder usually wants is not here.

**What is built.** Three commands, one core class (`TextureArt`), and a rule for each:

| Command | What it does |
| --- | --- |
| `cvr art list --game <folder> [--folder <path>] [--json]` | lists all 744 textures with size, whether a PNG cuts out, and the pixel size; 6 s for the whole project |
| `cvr art show --game <folder> --file <path> --out <file.png>` | cuts the PNG out and writes it, with its SHA-256 |
| `cvr art replace --game <folder> --file <path> --png <file.png> --out <copy.uasset>` | writes a same-size PNG over the one in a **copy** of the package |

**Phase 49 — the art browser: 27 of 744 textures show.** Three were cut and looked at: `TEX_BoneArcher_Arrow` 32 × 6, 232 bytes (a wooden arrow shaft), `TEX_ChainLink` 6 × 130, 459 bytes (a chain), `TEX_HealthBar` 64 × 3, 86 bytes. What it cannot show: any of the 717, and that includes the 535 Soma sprite textures and the 11 area tile sheets. The page's **Textures** shelf is still an empty shelf; the browser is in the terminal.

**Phase 50 — sprite replacement: 27 of 744 can be replaced, at the same size only.** A real run: a 32 × 6 PNG of one colour over the 232-byte one in `TEX_BoneArcher_Arrow` gave 10,135 bytes from 10,286, with three checks: the PNG's own length in the copy, every other byte unchanged, and the new PNG read back from the copy. The game folder was not touched: the copy went to the temp folder. What it cannot do: replace any of the 717 (their pixels cannot be read, so a same-size check has nothing to measure), change a texture's size, or prove the game loads the copy — that needs a reimport or a cook, and this build does neither.

**Refusals, each with a sentence.** A texture without a PNG: "keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture…". A PNG of another size: "keeps a 300 × 60 PNG, and the picture given is 16 × 6; a texture is replaced at the same size, so nothing was written." A path outside `Content`: "… is not inside the project's Content folder." A file that is not a PNG is refused before anything is written.

**Test.** `TextureArtTests` (7): 744 textures listed and at least 20 keep a PNG, and no texture without a PNG guesses a size; the arrow cuts at 32 × 6 with a PNG signature and under 4,096 bytes; a tile sheet is refused with the Oodle sentence; a same-size PNG is written into a copy and read back, with the length it should have; a 16 × 6 PNG is refused and writes no file; a path outside `Content` is refused; a PNG with three bytes between its signature and its first chunk is still read (the form the editor writes).

**Small change to the PNG reader.** `PngSource` now looks for the first chunk header in the eight bytes after the signature and leaves those filler bytes out of the picture it returns. It found no new art in this project — the 656 signature files are still refused — but it is what the editor writes beside a real PNG, so the reader accepts it.

## Phase 48 — Track replacement [NOT BUILT: THE AUDIO IS COMPRESSED]

**The row asked a question first: can the bytes be swapped at all? The answer is no, and these are the numbers.**

| What was read | The number |
| --- | --- |
| `Content/Sound/Music/DOS_DarkChapel.uasset` | 13,335,456 bytes |
| A WAV header inside it, at offset 10,140 | `RIFF`, `WAVE`, `fmt ` of 16 bytes, 2 channels, 44,100 Hz, 16 bits, then `data` |
| The size that header declares | **18,560,000** bytes, which is 4,640,000 frames of 4 bytes — the exact `TotalSamples` of the row |
| The bytes the package actually stores | **13,325,272**, from the end of the WAV header to the end of the file |
| Those stored bytes | **8.00 bits per byte** of entropy, 0.44% zeros: even over all 256 values, which PCM is not |
| The row itself | `SoundGroup` 0, `NumChannels` 2, `SampleRate` 44,100, `Duration` 105.215416 s, `TotalSamples` 4,640,000 |
| An Ogg stream | **None**: no `OggS` anywhere in the file, and none of `RADA`, `BINK`, `FSB5`, `MSAD` either |

**What that means.** The header is a plain PCM header, and the bytes after it are not PCM: they are compressed with a codec this build cannot name. A replacement needs three things this build does not have: a decoder to know what is there, the same encoder to make a matching stream, and a rewrite of the WAV size fields and the block header that wraps them. A new track of another length would move every size and offset after it, which is a re-cook, not a swap.

**So the phase is not built, and no picture was drawn.** A waveform drawn from 8.00-bit bytes is not the music; it would be a picture that only looks like proof. A preview is worth having only if it plays, and this one cannot play here.

**What was built instead: a reader that measures and refuses.** `MusicTracks.Read` gives the facts above for one track; `MusicTracks.Replace` refuses every call with the sentence that carries the two sizes and the reason, and writes nothing. It has no panel and no route, because a panel that cannot write or play has nothing to add to phase 46's music sheet, which shows the loop points of the same track.

**A file that does not fit is refused with a sentence.** No `Content` folder: `the game has no Content folder at '…', so no track was read.` No track: `there is no track named '…' under Content/Sound, so nothing was read.` A file with no RIFF header: `'…' holds no RIFF header, so this build cannot tell what its audio is.` No source for a replacement: `there is no file at '…', so nothing was replaced.`

**What would unblock it.** The game's audio encoder, the codec name of the stream, and a writer that can change the sizes around it. Until then this row stays not built, and `C:GamesCVR` stays untouched.

**Test.** `MusicTrackTests` (6): the real track gives 13,335,456 bytes, 2 channels, 44,100 Hz, 18,560,000 declared and less stored, 105.215416 s, 4,640,000 samples, entropy above 7.9 and no Ogg; the refusal names both sizes; a replacement is refused and writes no file; a missing source is refused; a cut copy of 9,000 bytes is refused with its own sentence; a track that is not there is refused by name. No shot: there is nothing to look at.

**Not built.** No byte of any music package is written, and no preview exists.

## Phase 61 — The game's own container [READ, NOT WRITTEN]

**What was read.** `C:\Games\CVR\CVR\Content\Paks` holds five packages. Two carry the game's data, and this is what their headers say.

| Field | `CVR-Windows.utoc` | `global.utoc` |
| --- | --- | --- |
| Bytes | 1,691,425 | 611 |
| Magic | `-==--==--==--==-` | `-==--==--==--==-` |
| Version | 6 | 6 |
| Header size | 144 | 144 |
| Entries | **13,844** | 1 |
| Compressed block entries | **32,786**, each **12** bytes | 34 |
| Compression methods | 1, name length 32 | 0, name length 32 |
| Block size | **65,536** | 65,536 |
| Directory index | **508,709** bytes, at offset 1,182,716 | 0 |
| Partitions | 1 | 1 |
| Container id | `0a038ab56cbe99fc` | zeros |
| Signature hash | 20 zero bytes | 20 zero bytes |
| Two fields at 84 and 88 | read as 6,922 and -1, meaning not confirmed here | 0 and -1 |

**The file list is readable.** The directory index is **not compressed and not encrypted**: it starts with plain text, `SP_Soma_Fist_Air_2.uasset`, `DOS_STRM_V1_SOMA_007B_.uasset`, `FB_Soma_Rapier.uasset`, `MI_FlameMine.uasset`. It holds **1,621** names ending `.uasset` and **2,614** readable runs, including `.ubulk` names such as `DOS_PLY_BITE.ubulk`. That is why an encrypted container is ruled out for this file: an encrypted index would not read as names.

**What this does not give.** The name table holds file names, not folders: it holds no `/Game/` string, and the folder tree sits in the entry array, which this build has not parsed. The data itself is compressed: `CVR-Windows.ucas` is **617,695,360** bytes in 32,786 blocks of at most 65,536, and the method name is not stored as text this build can read.

**What a D install would require, with numbers.**
1. A writer for the container: **13,844** entries, **32,786** block entries of 12 bytes, and the **508,709**-byte directory index, all rebuilt so the game reads the new files.
2. The same block compression the game uses, which needs the encoder: no block may be written in another format, or the game will not read it.
3. A backup of the game's own five files before any write: **628,160,673** bytes, which the backup of phase 62 can hold.
4. The container id and the signature: the id is `0a038ab56cbe99fc` and the signature is 20 zero bytes. A rewritten container keeps both, or the game may refuse it.

So D is not a copy: it is a rebuild of two files, 628 MB beside them, and it waits on the encoder. Nothing was written.

**Test.** None: a read is all this phase can do without a writer, and no byte of these files was changed. The numbers above were read from the two headers and the directory index.

## Phase 62 — Install into the installed game [BUILT IN PART: A PAK, NOT YET KNOWN TO LOAD]

**The backup and the restore are built, and were proved on the installed game with one file.**

| Step | What happened |
| --- | --- |
| Before | `C:\Games\CVR\CVR\Content\Paks` held 5 files: `CVR-Windows.pak` 10,611,629, `CVR-Windows.ucas` 617,695,360, `CVR-Windows.utoc` 1,691,425, `global.ucas` 2,191,648, `global.utoc` 611 |
| One file in | `~~toolkit-backup-test.txt`, 28 bytes, written into that folder and nowhere else |
| Backup | `GameBackup.Save` copied it to a temp folder, with its size and hash in `backup.json` |
| Removed | the file was deleted, and the folder held the 5 packages again |
| Restore | `GameBackup.Restore` put the 28 bytes back: 1 file restored, 0 missing, the hash equal |
| After | the file was removed again, and all 5 packages have the same SHA-256, size and date as before |

The five hashes before and after are the same: `49a8ed3a…` `.pak`, `6f74713e…` `.ucas`, `d693a348…` `.utoc`, `63e2225d…` `global.ucas`, `46a7db3e…` `global.utoc`. Nothing else was installed, and the folder holds its 5 files again.

**Choice B is the answer, and B now writes a real engine pak.** Clebmb chose B on 13 December 2026: a mod goes into `C:\Games\CVR\CVR\Content\Paks` as **one pak beside `CVR-Windows.pak`**, so the engine can mount it. Nothing the game shipped is written over, and `CVR-Windows.pak` is never rebuilt on any path. The first build wrote a `.cvrmod` there, which the game cannot read; that was wrong, and this replaces it.

| What B does | How |
| --- | --- |
| Where | `CVR/Content/Paks`, beside `CVR-Windows.pak` |
| The name | `ZZZ_toolkit_<name>_P.pak`. It sorts after `CVR-Windows.pak`, and the `_P` marks a patch pak, which the engine mounts after the pak it patches |
| The format | the engine's pak, **version 11**, the version `CVR-Windows.pak` uses: a 221-byte footer, a primary index, a path hash index and a full directory index, each with its own SHA-1 |
| The mount point | `../../../`, the same as the game's own pak, so an entry `CVR/Content/…` lands at `../../../CVR/Content/…` |
| The files inside | stored, not compressed: a 53-byte local header, then the bytes, with a SHA-1 of those bytes in the header. No Oodle, so no encoder is needed |
| A name cannot collide | an existing file under that name with other bytes is a refusal, so a game file can never be written |
| Before the write | the pak is read: its footer, its version, its mount point, its three hashes and every entry |
| Read back | the written file is read twice: its bytes are hashed, and it is parsed as a pak and compared file for file with the one that went in; a difference removes it and says so |
| The same bytes twice | the second install writes nothing, and says nothing was written |
| Undo | removes that one file and only that one: a name without `ZZZ_toolkit_`, or without `_P.pak`, is refused before anything is deleted |
| The game's own files | not opened for writing, not rebuilt; the other packages keep their bytes and their dates |
| The backup | the backup and restore of this phase still stand beside it, and neither runs on its own |

**The pak, byte for byte.** Built from one edited asset, and installed on his own folder:

| Field | The number |
| --- | --- |
| Header version | **11**, read from the footer, the same as `CVR-Windows.pak` |
| Mount point | `../../../` |
| Entry list | **1 file**: `CVR/Content/DataTable/DT_EnemyParameter.uasset`, at pak offset **0**, payload at **53**, **58,734 bytes**, sha256 `0453ba985a89edc5d67463f9fe47ba10a12edb9137e567c89d3544fcb1388ea6` |
| Size | **59,222 bytes**: 58,734 bytes of data, a 53-byte local header, and the rest index and footer |
| Where the index starts | entry data 0 to 58,787, the primary index at **58,787** for **126** bytes, then the path hash index, the full directory index, then the 221-byte footer |
| sha256 of the pak | `afd5f18a3d143c5882cacc7e41fbd5fcb1fcac014e7ab967304b6944c5a6025a` |
| The edit inside | `Skeleton` `MaxHealth` **500 → 50,000**, at byte offset **18,581** of the asset (`F4 01` → `50 C3`, little endian); the file is 58,734 bytes before and after |
| The other rows | 73 rows before and after, and every other value compares equal |

| Step on his folder | The number |
| --- | --- |
| Before | `C:\Games\CVR\CVR\Content\Paks` held 5 files |
| Install | `cvr paks install skeleton_tough.pak --game C:\Games\CVR\CVR` wrote `C:\Games\CVR\CVR\Content\Paks\ZZZ_toolkit_skeleton_tough_P.pak`, 59,222 bytes, and read it back as a version 11 pak with its one entry |
| The file stayed | this one is **left in place** for the game run; the earlier one-file proof was taken away again |
| The game's own | the five packages keep their exact bytes and their 29 Oct 14:39 dates |

**The run cannot happen yet, and the wrong asset was caught before it did.** The pak above held the source project's `DT_EnemyParameter.uasset`, and the game reads cooked packages, so a run would have blamed the pak for a package it cannot use. That pak was taken out of `C:\Games\CVR\CVR\Content\Paks` again, and the folder holds its 5 files. The game's own copy cannot stand in for it either:

| Where the game keeps it | What was found |
| --- | --- |
| `CVR-Windows.pak` | **1,573 files, and none ends `.uasset`**: 351 are Oodle and 1,222 are stored, and they are engine resources (`res`, `png`, `svg`, `uplugin`, `ini`, `ttf`, `ufont`, `locres`) |
| `CVR-Windows.utoc` and `.ucas` | the game's own content: **13,844** entries in **617,695,360** bytes, and the container's own method table names **Oodle**, the string sitting at offset **725,832** of the `.utoc` |

So the cooked `DT_EnemyParameter.uasset` is Oodle-compressed inside the container. Its exact size is not readable yet: that number sits in the container's per-entry record, and phase 61 read only the header and the name table. Reading it, editing `MaxHealth`, and packing it wait on the same file as the art: `oo2core_win64.dll` version **2.9.12** beside `cvr.dll`. The run waits on that too.

**A sentence for each refusal.** No pak: `there is no pak at '…', so nothing was installed.` A file that does not end in `.pak`: `'…' does not end in .pak, so the game will not mount it.` A file that is not a pak: `this file holds no pak magic number near its end, so it is not a pak this build reads.` A pak of another version: `… is pak version N; this build reads version 11.` A game folder with no pak folder: `… holds no Content/Paks folder, so a mod has nowhere to go.` A name that is already there with other bytes: `Content/Paks already holds '…', and its bytes are not this pak's, so it was not written over. Nothing was written.` A write that does not read back: `'…' was written with sha256 …, and not the … it holds, so it was removed. The folder holds what it held before.` A write that does not parse back: `'…' was written, and it does not read back with the N file(s) and the mount point it was made with, so it was removed.` A name this build did not write: `'…' does not start with ZZZ_toolkit_, so this build did not write it and will not touch it.` A name without the suffix: `'…' does not end in _P.pak, so it is not a patch pak this build put in Content/Paks.` A file that is not there: `'…' is not in Content/Paks, so there is nothing to remove.`

**Panel.** The Mods panel holds a block, **Install into the game's Content/Paks**. It says where a mod goes, the file's name and why it sorts after the game's own, the version and the mount point the build writes, that the game is **not yet known to load it**, and that **Remove** takes away the one file and nothing else. After a write it shows the path, the version, the mount point, every entry with its offset, the size, the hash and the read back.

**Not ticked.** This row stays **built in part**. The toolkit writes the pak and proves its bytes, and only the game can prove it mounts. No roadmap item is ticked for the mount, and no run is asked for until the game's own cooked table can be read.

**Test.** `PakFileTests` (3): a pak reads back with its version, its mount point and its entries, and its payloads compare byte for byte; one flipped byte in an entry is caught by its own SHA-1; a path outside the mount point, a drive letter and two files of one name are refused. `PakInstallTests` (6): a pak goes in as one file and reads back the same; a file of the game's own under the name is refused, with nothing written; the same pak twice writes nothing the second time; undo removes the one file and the folder holds exactly what it held; three names this build did not write are refused before anything is deleted; a file that is not a pak is refused with nothing installed.

**Refusals of the backup and the restore, each with a sentence.** No folder: `there is no folder at '…', so nothing was backed up.` A name that is not a file: `'…' is not a file in '…', so it was not backed up.` A path outside the game: `'…' is outside '…', so it was not touched.` No backup manifest: `there is no backup.json at '…', so nothing was restored.` A backup whose copy is gone: 1 missing, and the restore says it is not ok.

**Test.** `GameBackupTests` (7) on a temp game folder: a saved file is put back and its neighbour is not touched, a file already the same says `same`, and five refusals. `GameFolderProofTests` (1, runs only when `CVR_PROOF_GAMES=1`): the one-file proof above on `C:\Games\CVR`.

**Not built.** Whether the game mounts this pak, because the game's own cooked table cannot be read yet; and the `.utoc` and `.ucas` reader of phase 61, which would give that table. Choices C and D are not built either, and stay in `BLOCKED.md` as they are: not chosen, here if B fails.

## Phase 60 — Install to source [BUILT]

**What it does.** Takes a pack v2 and writes its files into a source project folder. A file the pack replaces gets a copy beside it as `<name>.bak` first. Every write is read back at once, and the bytes and the hash must be the ones the pack holds, or the install stops with a sentence. The install writes a journal, `install.json`, which names each file, what happened to it, its hash before and its hash after.

**Proof on a temp copy, with a real pack.** A temp project holds three files, and a pack holds three files: two that replace one each, and one that is new.

| Step | The number |
| --- | --- |
| Install | 3 files: **2 replaced**, **1 added**, **3 read back the same** |
| Backups | `Maps/MAP_000.cvr.bak` and `Content/DataTable/DT_RoomParameter.uasset.bak`, each holding the old bytes |
| A file no mod touches | `Maps/MAP_001.cvr` keeps its hash through the install |
| Undo | **2 restored**, **1 removed**, **0 could not be undone** |
| After the undo | every file has the hash it had before the install, both `.bak` files are gone, and `install.json` is gone |

**Undo has one sentence per failure.** A `.bak` that is gone: *"'…' was replaced by the install, and its .bak is gone, so the old bytes cannot be put back."* An added file that is gone: *"'…' was added by the install, and it is no longer there, so there is nothing to remove."* A `.bak` whose bytes changed: *"'…' has a .bak whose hash is …, and the journal says …, so it was not put back."* A write that does not read back: *"'…' was put back, and it reads back with a hash the journal does not name."* No journal at all: *"there is no install.json at '…', so there is no install to undo."* A path outside the folder: *"'…' is outside '…', so it was not written."*

**Not built.** No panel, and no install into the installed game: that is phase 62, and it waits on the loader choice. This install runs on a project folder only.

**Test.** `SourceInstallTests` (6): the install, the backups and the undo with every hash equal; a `.bak` gone; an added file gone; a `.bak` whose bytes changed; an undo with no journal; a pack that names a path outside the project.

## Phase 59 — Pack v2 [BUILT]

**What a pack v2 holds.** The archive of pack v1, plus `parts.json`, which says what each file is for. Four kinds: `layout`, `table`, `string`, `art`. A part must name a file that `mod.json` already lists, so a pack still says what it holds in one place.

**Proof on a temp folder.** A fixture with four files packs into `chests-v2.cvrmod`: 4 files, 4 parts, and every part carries the size and the hash of its file. The writer reads the archive back at once, and `PackV2.SameFiles` compares both lists name for name and hash for hash: they match. A byte turned over inside a part makes `ModPack.Check` name that file as `changed`.

**A sentence for each refusal.** An unknown kind: `'music' is not a part kind; use layout, table, string or art.` A part naming a file the manifest does not list: `… and mod.json does not list that file.` Two parts with one name: `two parts are called '…', so a reader could not tell them apart.` No parts file: `the mod folder holds no parts.json, so there is no part to pack.` No parts in it: `parts.json names no part, so the pack would say nothing about its files.` A write that does not read back the same: `… was written, and the read back does not match what was packed.` No pack at a path: `there is no pack at '…', so nothing was read.`

**Not built.** No panel: the Packs page lists pack v1 mods, and a v2 pack installs through the same reader, so a page of its own would show nothing new. No install, and no unpack to a folder.

**Test.** `PackV2Tests` (6): the round trip with both lists equal, a changed byte named, and four refusals.

## Phase 58 — Two runs compared [BUILT]

**What it does.** Compares two recorded runs. The same seed and the same inputs come out as one sentence with the seed named once: *"both runs used seed 7 and the same 1 input hash(es)"*. A different seed is said first, and nothing else is compared after it: *"the seeds differ: 7 and 8. The inputs were not compared, so nothing here says the content changed."*

**A changed input is named down to the byte.** Two runs whose copies of `save.sav` differ give *"save.sav has hash 9f2c1a44b3d0… in one run and 3a1b7c02e19d… in the other, first differing byte at offset 100: 0x2b and 0x2a"*.

**Two saves are compared by what a person changes.** `CompareSaves` reads both saves and names each difference: *"DeathCount is 5 in the first run and 7 in the second"*, *"ConsumableList holds Potion in the first run and not in the second"*, *"EventFlags holds STR_000_Intro in the first run and not in the second"*. Two saves that hold the same values give no line.

**What it does not claim.** Nothing says a seed changes the game's own randomiser. Two runs of his, made by him, are what would show it.

**Test.** `SeedRunCompareTests` (6): same seed and inputs, one changed input with its offset, two seeds said first even when an input also differs, only `DeathCount` differing, a list entry differing, and two saves with no difference.

## Phase 57 — Seed test run [PREPARED, NOT STARTED]

**What it does.** A run is a folder. It holds the seed, the game folder, the time, and a hash of every input file the run touched, written before the run. Reading it back gives the same seed and the same hashes, and checking it against the files as they are now names every input that changed.

**What is proved.** On fixture files, six tests: a run records seed 7 and two input hashes and reads back the same seed, folder, time and hashes; a run with no change says *"seed 7: every one of the 1 input(s) holds the hash it had before the run"*; **one byte changed in one input** is caught, with the file named, its size the same and its hash different, and the sentence *"1 of the 2 input(s) changed after the run"*; two runs with seed 7 hold the same seed and inputs; a run with seed 8 says *"the seeds differ: 7 and 8"*; a seed of −2 is refused with its range; a folder with no run says *"there is no run at …"*.

**What it does not do.** It does not start the game. Nothing here claims that a seed changes the game's own randomiser, because no run has been made and no result compared. The panel says so in its own words.

**What he does once.** On the Save tab, choose a seed and press **Record a run with this seed**. Then start the game once himself with that seed and play. The panel reads the recorded inputs again and says, run by run, which of them changed after the run. Two runs with the same seed can then be compared (phase 58).

**Panel.** The Save tab holds a **Seed test run** block: the sentence, the number of input files that would be recorded, the seed box, the button, and one line per recorded run. The shot `39-save.png` shows it with *"3 input file(s) would be recorded"* and the seed box at 0.

**Test.** `SeedRunTests` (6).

## Phase 56 — Save editor [PART BUILT]

**What was read before any write.** `Data0.sav` is 101,292 bytes with 28 properties. The four the row asks about are not alike, and that changes what a write can be.

| Property | Type | Bytes of value | What it holds |
| --- | --- | --- | --- |
| `DeathCount` | `IntProperty` | 4 | `5` |
| `EventFlags` | `SetProperty(NameProperty)` | 66 | 4 unknown bytes, then a count of **3**, then names: `STR_000_Intro`, `FIRST_GAME_START`, `END_000_Item_2` |
| `ConsumableList` | `ArrayProperty(StructProperty(SInventoryParameter))` | 11,684 | 119 entries, each one `ItemName` with a name such as `ItemName_2_35C06986…` |
| `ProgressionList` | the same array shape | — | 10 names, one `ItemName` each |

**An item has no count here.** Each entry of a list is one name, and nothing in the entry holds a number: the save says an item is in the list, not how many. So "an item's count" cannot be written, and the honest change is whether the item is in the list. The panel will say that in its own words when it ships.

**What is built.** Two writes, both on a copy:

1. **A copy that proves itself.** `SaveEdit.Copy` writes the copy and reads it back: same length (101,292), same SHA-256, and `Gvas.Read` parses it. That is the no-change round trip this toolkit starts every writer with.
2. **`DeathCount` in place.** `SaveEdit.SetDeaths` replaces the 4 value bytes without moving anything, then reads the copy back: `DeathCount` holds the new number, and all **27** other properties have the same value bytes as before. The file is 101,292 bytes before and after.

**A value out of range is refused with the range named.** `-1` gives *"a death count of -1 is out of range: this build writes 0 to 999999."* `1,000,000` gives the same sentence with its number. The same path for source and output gives *"the output is the same file as the source, and this build writes a copy: give another path."* A save that is not there gives *"there is no save at '…', so nothing was written."* In every case no file is written.

**The length-changing write.** A flag, an item and a progression entry change the length of the save, so `SaveSplice` writes the property's size field again and moves every byte after it. The value starts where the next property starts minus its old length; the size field sits 4 bytes before the value, plus 4 for an index and 16 for a guid. The whole file is read back, and every other property is compared byte for byte.

**The test that catches a wrong size field: the same value written again.** `SameValue` writes `EventFlags` (66 bytes) and `ConsumableList` (11,684 bytes) back as they were, and each copy has the **same SHA-256 and the same 101,292 bytes as his file**. A size field written wrong would move the bytes after it and fail this.

| Write on a copy | Bytes | Read back |
| --- | --- | --- |
| `TEST_56_FLAG` added to `EventFlags` | 101,292 → **101,310** (3 → 4 flags) | 4 flags, `DeathCount` still 5 |
| A real `DT_ItemParameter` row added to `ConsumableList` | 119 → **120** entries | the name is there; `EventFlags`, `ProgressionList` and `DeathCount` hold the same bytes |
| That row added to `ProgressionList` | 10 → **11** entries | the name is there |
| Each of them then removed | back to **101,292** | **the same SHA-256 as his file** |

**Refusals, each in its own sentence.** A flag already set: *"the flag 'STR_000_Intro' is already set in 'Data0.sav', so it was not set again."* A flag not there to clear: *"'NOT_A_FLAG' is not set in 'Data0.sav', so there is nothing to clear; it holds 3: STR_000_Intro, FIRST_GAME_START, END_000_Item_2."* An item already in the list: *"'…' is already in ConsumableList, so it was not added again."* An item not there to remove: *"'NOT_A_REAL_ROW' is not in ConsumableList, so there is nothing to remove."* A name that is not a row: *"'NOT_A_REAL_ROW' is not a row of DT_ItemParameter, which holds 745 row(s), so it was not added."* No file is written in any of these.

**The panel, and the picture.** The panel was blank for one run because the route was never registered (`404 no route for GET /api/save-edit`), and its row count read 0 while the status bar read 745. The cause was two paths: the panel asked for `Item/DT_ItemParameter` and the table sits at `Content/DataTable/DT_ItemParameter.uasset`, which `ItemGraph` resolves through `GameTables.PathOf(gameFolder, "DT_ItemParameter")`. The panel now takes its names from `ItemGraph.RowNames`, the same read the status bar uses. The shot shows **745 rows**, the same as the status bar, and the intro on the panel's full width. A folder with no item table gives: *"The item table could not be read from '…', so the picker offers the 119 names the save holds: no table at '…ContentDataTableDT_ItemParameter.uasset'."* The count test makes a fixture copy of the table folder, so the tests no longer pass on a missing install.

**Test.** `SaveEditTests` (6) and `SaveSpliceTests` (10): the copy; `DeathCount` 5 → 7 with 27 properties compared; the set and the array written back with the same bytes; a flag, an item and a progression entry added and removed to the same bytes; five refusals; the two out-of-range counts; the same path; a missing save.

## Phase 54 — Where text shows [BUILT, READ ONLY]

**The question, answered first: does anything in the game name a string key?** Yes. Two widget packages name `MenuText_Save`, and each of them also holds the name `ST_SystemText` beside it.

| Widget package | Times it names the key | Table name in the same file |
| --- | --- | --- |
| `Content/UI/Guide/UW_GuideEntry.uasset` (103,505 bytes) | 2 | `ST_SystemText` |
| `Content/UI/HUD/Message/UW_SelectableAction.uasset` (105,571 bytes) | 3 | `ST_SystemText` |

So the key `MenuText_Save` shows the word **Save** in those two widgets. That is a real answer, read from his files.

**What the rich-text tables hold.** `DT_RichTextStyle` has 1 row, `Default`, with 11 fields and **no text field**: Font, ColorAndOpacity, ShadowOffset, ShadowColorAndOpacity, SelectedBackgroundColor, HighlightColor, HighlightShape, StrikeBrush, UnderlineBrush, TransformPolicy, OverflowPolicy. `DT_RichTextImage` has 134 rows with 12 fields and no text field either: they name images and their settings. A rich-text table is a style, not a sentence, so it is not where a text shows.

**How the lookup works, and its limit.** The **Where** view takes a key, finds its text and table, then reads every `UW_*` and `WBP_*` package and reports each one whose bytes hold the key, with the table names that appear beside it. The limit is real and the panel states it: most of the 1,412 keys are named by the game's code, which this build cannot read. `ItemName_QuickSlide` is such a key: it is in `ST_GameText` and no widget names it, so the view says exactly that.

**A key that does not fit is refused with a sentence.** No key gives `no string table holds the key 'X', so there is no text to look up`; a game with no `Content` gives `no Content folder at …`; a request with no key at all is a typed 400, `a key is needed, for example MenuText_Save`.

**Read only, and nothing changes.** This view reads packages and writes nothing; the panel says so in its blurb and at its foot.

**The gate learns no rule, and the row says why.** A check would ask "is every key shown?", and the only honest answer is that a widget is not the only way a key shows: the code shows most of them. That rule would be wrong on his folder rather than silent, so the gate does not learn it, and the view answers what it can see.

**Not tested.** The occurrence count is a count of the key's bytes, so it counts places a widget stores the key, not the number of times a player sees the text. A key held in a widget as literal text rather than as a table key is not found, and no widget in this game does that for `MenuText_Save`. PaperZD, materials and blueprints that are not widgets were not searched.

**Test.** `TextShowsTests` (5): `MenuText_Save` is in `ST_SystemText` and shows in exactly `UW_GuideEntry` and `UW_SelectableAction`, each with `ST_SystemText` beside it; `ItemName_QuickSlide` shows in none and the sentence says so; `DT_RichTextStyle` has 1 row, no text field, and Font and ColorAndOpacity among its fields; a key no table holds, and a folder with no `Content`, are refused with a sentence. `TextShowsApiTests` (2): the route reads the widget and the style, and an unknown key is a typed error. Shot: `docs/shots/35-text-shows.png`.

**Not built.** No key, widget or text is changed here. A key's text is changed in the Text view (phase 52), which writes a copy and reads it back.

## Phase 51 — Flipbooks [BUILT: FRAMES READ, PIXELS BLOCKED]

**What one book holds, read first.** `FB_DeathSigil.uasset`, 12,353 bytes, holds two exports: `PackageMetaData` and one `PaperFlipbook` of 408 bytes. The book is not a PaperZD asset; it is a Paper2D `PaperFlipbook`.

| What | Value |
| --- | --- |
| Frames | 5 keyframes, each one sprite and a run of 1 |
| Sprites | `SP_DeathSigil_0` to `SP_DeathSigil_4`, in `Content/Character/Boss/Death/Sprite` |
| Sheet | `TEX_DeathSigil`, in a **sibling** folder `Content/Character/Boss/Death/Texture` |
| PNG inside the book | none |
| PNG inside the sheet | none |
| Rate | no `FramesPerSecond` property in the file, so the panel says "no rate in the file" |

**Frames are reachable, pixels are not.** The frames, their sprite names and their run lengths are plain properties, so the **Frames** view shows them: five rows of `frame 1 · SP_DeathSigil_0 · runs 1`, with the sprite path under each. The picture is not drawn. The sheet `TEX_DeathSigil` keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture, so it needs the same library as phase 33.

**One block, not two.** `BLOCKED.md` item 29 already asks for `oo2core_win64.dll` 2.9.12. It now names the flipbook sheets on the same line, so there is one thing to do and one place to read it. The panel repeats it in its own words under the frames.

**Read only, and nothing changes.** A flipbook is an asset; this build changes no asset. The panel says so at its foot, and a test reads the book and every sheet from a temp copy of the real files.

**A name that does not fit is refused with a sentence.** A name with no file gives `the game has no flipbook named 'X': there is no file of that name under Content`; a name on two files gives `the name 'X' is on 2 files, so the flipbook was not guessed`; a package that is not a book, `SP_DeathSigil_0`, gives `holds no PaperFlipbook export, so nothing was read` and names the classes it does hold.

**The gate learns no rule, and the row says why.** 874 flipbooks exist, and every fault this view can see (a frame with no sprite, a sprite with no sheet) is a fault in his own art files that the game would also fail to draw. Reading them all would cost the gate more than the 2 s it holds now, for a rule that is silent on his folder; the view answers the same question on the book he picks.

**Not tested.** Only the first frame's sheet is looked at, so a book whose later frames use another sheet would show the first one's state. No game run has shown the frame rate, because the property is absent: how fast the book plays is the engine's default here, and this build does not claim a number for it. A PaperZD animation, the other kind of animation asset, was not opened; this game's flipbooks are Paper2D.

**Test.** `FlipbookTests` (6): 874 books listed with `FB_DeathSigil` among them; its 5 frames with `SP_DeathSigil_0` and `/Game/Character/Boss/Death/Sprite/SP_DeathSigil_0`; the pixel sentence names Oodle and `oo2core_win64.dll 2.9.12` and does not claim the pixels are reachable; an unknown name, a folder with no `Content` and a package that is not a book are refused with a sentence. `FlipbookApiTests` (2): the route lists and reads the book, and an unknown name is a typed error. Shot: `docs/shots/34-flipbooks.png`.

**Not built.** No frame, sprite or run length can be changed, and no picture is drawn until the library is there.

## Phase 40 — Enemy to item link [BUILT, READ ONLY]

**What the link is.** `DT_EnemyDropParameter` is one pool of items, and `BP_Enemy` picks from it. No table names a single enemy beside that pool: `DT_EnemyParameter` has 73 rows and no drop field, so the pool belongs to the enemy class, not to one enemy row.

**What the pool holds, measured 13 December 2026.** 13 rows; 10 hold a `DropRatio`, and they add to **114**.

| Item | Ratio | Share of 114 |
| --- | --- | --- |
| Potion | 27 | 23.7% |
| Tonic | 27 | 23.7% |
| PotionBig | 9 | 7.9% |
| TonicBig | 9 | 7.9% |
| AntiVenom | 9 | 7.9% |
| UncursePotion | 9 | 7.9% |
| Stonebreaker | 9 | 7.9% |
| StrengthRestore | 9 | 7.9% |
| PotionSuper | 3 | 2.6% |
| TonicSuper | 3 | 2.6% |

Three rows hold no `DropRatio` and are not in the pool: `GreatElixir`, `MiracleCure`, `MedicineJar`.

**What `DropRatio` weighs — the answer, and what stays unread.** It weighs one item against the others in this one pool. Potion holds 27 of 114 units, so its share is 23.7%. It is **not a percent**: the ten values add past 100, and the candle groups of the same game (`DT_CandleDropGroupParameter`, 6 rows) hold a ratio of 256 in all, one of them 200. The other half is the chance that a drop happens at all: `BP_Enemy` holds `BaseItemDropRate` **0.05** and `GoldenItemDropRate` **0.5**, both 0 to 1.

The pick itself is bytecode. Its function `SpawnRandomDrop` keeps `TotalDropRatio`, `CurrentDropRate` and `RandomFloat`, and the package calls `Divide_DoubleDouble`, `Multiply_DoubleDouble`, `Greater_DoubleDouble` and `RandomFloat`. Its 8,176 bytes hold no `100.0` and no `1.0` constant, so nothing in the function normalises by a hundred. What this build cannot see is the comparison: **the panel shows a share, never a chance**, and the row marks it. A game run with a counted drop, or a disassembly of the function, is what would turn the share into a measured chance.

**The rando Blueprint does not answer it.** `BP_RandoManager` (2,148,937 bytes, 32 function graphs) randomises the items of checks, and its bytes never name `DropRatio`; the word occurs only in `BP_Enemy`, the two drop tables, the candle blueprint and the two row structs. So the rando manager is not the place to look.

**The panel says it in one sentence.** Above the table, in a green note: "10 items share a pool of 114 units, and the enemy's own rate decides whether a drop happens at all: 0.05 of the time, or 0.5 for a golden drop. When it does, the game picks one item by its share of the pool, so Potion comes up about four times as often as PotionSuper." The arithmetic sits under it for anyone who wants it.

**Read only, and nothing changes.** The pool is a table and the two rates are a blueprint default; this build writes neither here. A test reads the pool and the rates over HTTP from a temp copy of the real files, and the panel ends with "This view writes nothing."

**A file that does not fit is refused with a sentence.** A game with no `DT_EnemyDropParameter` gives `there is no file at …, so the table was not read`; a table with no row gives `DT_EnemyDropParameter holds no row, so there is no drop pool to read`; a missing `BP_Enemy` gives `there is no file at …, so the two drop rates were not read`, and the pool is still shown.

**The gate learns no rule, and the row says why.** A ratio of 0 or a negative one is the only failure that could be checked, and it would need the blueprint's own logic to say it is wrong. His pool answers 10 items and a total of 114, so the rule would be silent; the panel shows the same numbers and names the three rows that hold none.

**Not tested.** The comparison is not read, so the share is arithmetic and not a measured frequency. Only `DropRatio` is used: a row that holds another field would not be seen, and this pool holds only that one. The candle pool is read for its ratio alone.

**Test.** `DropPoolTests` (5): 13 rows, 10 with a ratio, total 114, Potion 27 and 23.7%, the three rows with none, `BaseItemDropRate` 0.05 and `GoldenItemDropRate` 0.5, 256 across the candle groups, and a game with no pool refused with a sentence. `DropPoolApiTests` (2): the route reads the pool and the rates from real files, and an empty game keeps the read honest. Shot: `docs/shots/33-drop-pool.png`.

**Not built.** No ratio, no rate and no item of the pool can be changed here. A ratio would be a table write, which phase 39 already does, and the enemy's rate is a blueprint default, which this build does not write.

## Phase 37 — Patrol [BUILT, READ ONLY]

**Where the patrol is.** Not on the enemy placeholder: it is in the enemy's behaviour tree. A tree is a `BT_*` package beside the enemy, and a patrol is a task inside it. The task's own numbers sit in its blueprint, a `BTT_*` package.

**What the game holds, measured 13 December 2026.** 12 trees name a patrol, read in 195 ms to 251 ms.

| Tree | Patrol task | Its numbers |
| --- | --- | --- |
| `BT_FleaMan` | `BTT_FleaManPatrol_C_0` under `BTComposite_SimpleParallel_0` | HighJumpRate 0.3, LowForwardRate 0.4, HighForwardRate 0.7, LowJumpRange1 0.2 to 0.5, HighJumpRange1 0.7 to 1 |
| `BT_AutomatonZX`, `BT_BlackPanther`, `BT_ChosenUne`, `BT_DeadHound` and the rest | `BTT_MoveForward_C` | MovementRate 1 |
| `BT_DeadMate`, `BT_GraveDigger` | 1 and 2 patrol tasks | MovementRate 1 |

The tree `BT_FleaMan` is 16,021 bytes and holds 9 nodes: a root, two selectors, a simple parallel, two decorators, a service, and the patrol, animation and wait tasks. `BTT_FleaManPatrol` is 144,271 bytes and is a blueprint, so its numbers are the defaults of `Default__BTT_FleaManPatrol_C`. A shared task is not beside its tree: `BTT_MoveForward` sits at `Content/Character/Enemy/Common/AI/Task`, and the reader finds it by name under `Content`.

**Read only, and it says so.** The numbers are blueprint defaults, and this build writes no blueprint. The panel states that in its own words at the foot of the view, so no one looks for a box to edit.

**Nothing is written, so the proof is the file.** The read opens each package and changes nothing: a test hashes `BT_FleaMan.uasset` before and after a full read of every tree and gets the same SHA-256.

**A tree that does not fit is refused with a sentence.** A folder with no `Content` gives `the game has no Content folder at …`; a package that cannot be opened gives `'X.uasset' (n bytes) is not a package this build can open`, and the rest of the trees are still read.

**The gate learns no rule, and the row says why.** Patrol is a property of an enemy's brain, not of a room or a table the game boots from, and a tree that names a task whose blueprint is missing is the only failure shape that could be checked. It is 0 on his folder, and reading 12 trees costs about 200 ms of a 2 s gate for a rule that would stay silent; the view reports the same thing when he opens it.

**Not tested.** A tree is only opened when the word `Patrol` occurs in its bytes, so a patrol with another name is not seen: nothing in the game suggests one, and this build does not claim to know. A task whose number is a struct other than a Min and Max pair is not shown, and only the `Default__` export is read, not a value set in the tree itself.

**Test.** `PatrolTests` (7): 12 trees read with `BT_FleaMan` holding one patrol task; the task's numbers are 0.3, 0.7 and a range; a shared `BTT_MoveForward` gives MovementRate 1; a read leaves the file's SHA-256 unchanged; a folder with no trees gives an empty list and no note; a folder with no `Content` is refused with a sentence; each node names its parent. `PatrolApiTests` (2): the route reads the tree and the task's numbers, and an empty game gives an empty list. Shot: `docs/shots/32-patrol.png`.

**Not built.** No patrol value can be changed, and a tree cannot be made or edited.

## Phase 33 — Room art [BLOCKED]

**What was read.** `DAC_000_BG1` names the tile set `TS_DAC`, and `TS_DAC` imports one sheet, `/Game/Level/DAC/Tileset/Texture/TEX_Tileset_DAC`, plus an emissive sheet. The packages are real and read fine; the pixels are not in a form this build can decode.

**What the sheet holds, measured 13 December 2026.** `TEX_Tileset_DAC.uasset`, 291,843 bytes, holds three exports; the `Texture2D` export is 1,208 bytes and the pixels are in the bulk data after it, 278,958 bytes.

| What | Value |
| --- | --- |
| Source size | 1350 × 576 pixels, 1 slice, 1 mip |
| Tiles it feeds | `TS_DAC` 75 × 32 tiles → 18 × 18 pixels each |
| PNG inside the package | none: the signature does not occur in the file |
| Source format | 0 of the texture source enum |
| Compression | `OodleTextureSdkVersion` = **2.9.12** |
| Emissive sheet | `TEX_Tileset_DAC_Emissive.uasset`, 15,452 bytes, same form |

**Why it is blocked.** The pixels are compressed with Oodle Texture, and only Oodle's own library unpacks them. That library is `oo2core_win64.dll`, and the version must match 2.9.12: Oodle refuses a block written by another version. The toolkit does not ship it and cannot download it.

**What the panel says now, in its own words.** The **Room art** view keeps its `no-image` state for each layer, with this reason: "the sheet … keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture; this build decodes no image from it. A build that reads it needs oo2core_win64.dll 2.9.12 beside cvr.dll." No grey box is drawn.

**The source project, searched for the art (13 December 2026).** `C:\Users\User\Documents\CVR\Content` holds 10,423 `.uasset`, 116 `.umap`, and **no** `.png` or `.tga` beside them: the only pictures in the project are the launcher's `CVR.png` (43,417 bytes), `seed-panel.png` (316,177) and plugin icons, and none of them is game art.

| What was counted in `Content` | Number |
| --- | --- |
| texture assets (a `Texture/` path or a `TEX_` name) | **744** |
| keep a PNG that cuts out whole | **27** (listed under phase 49) |
| hold the PNG signature but not a PNG stream | 656 |
| hold no PNG signature at all | 61 |
| carry `OodleTextureSdkVersion` | 738 |
| tile sheets, `TEX_Tileset_*` | **11** |
| tile sheets that keep a PNG | **0** |
| room maps, `Level/<area>/<area>_NNN.umap` | **112** (DAC 27, END 3, MET 49, STR 1, UMZ 32) |
| rooms whose layers have a picture | **0** |

**Why the source does not help here.** A room's `*_BG1` and `*_FG` packages name a tile sheet, and the 11 sheets (5 area sheets, their emissive copies, the two `Common` collision sheets and the transition sheet) keep no PNG: their pixels are the Oodle blob, exactly as in the shipped build. So the room art is in no readable form on either side, and **0 of 112 rooms** can be drawn. The one sheet's numbers at the top of this section still hold.

The 656 files with a signature are the ones that look like art and are not: the signature, then three bytes, then an `IHDR` whose data is 11 bytes instead of 13, so a standard reader stops at the second chunk. `TEX_DeathSigil`, 17,554 bytes, keeps it at offset 13,966: `89 50 4e 47 0d 0a 1a 0a | 00 01 2a | 00 00 00 0d | IHDR | 01 2c 00 00 00 3c 08 06 00 00 00`. Nothing is decoded from that form, and the reader says so instead of cutting a broken picture.

**The one thing that unblocks it.** Put `oo2core_win64.dll` 2.9.12 in the folder that holds `cvr.dll`. Then the reader can decompress one block at a time, decode the BC7 or BC1 blocks beneath it, and cut the tiles at 18 × 18.

**Not tested.** Nothing about the pixels was decoded, so the tile pitch of 18 pixels is arithmetic from the two sizes, not a read of a `TileWidth` property.

## Phase 32 — Collision [BUILT]

**What a person does.** Opens **Game data → Collision**, picks a room, and sees its foreground tile map: the map size, the thickness, each layer with its cells and how many carry a collision shape, and the tile sets behind them. The thickness sits in one box; **Set thickness** writes it in a copy of the foreground package and reads the copy back, and **Check only** deletes the copy.

**What the real room holds, measured 13 December 2026.** `DAC_000_FG.uasset`, 320,469 bytes: a 48×28 tile map of 16×16 tiles, thickness 64, two tile layers.

| Layer | Cells used | Cells with a shape | Tile set |
| --- | --- | --- | --- |
| PaperTileLayer_2 | 327 of 1,344 | 327 | TS_Collision |
| PaperTileLayer_3 | 351 of 1,344 | 0 | TS_DAC |

`TS_Collision` is an 8×8 tile set with 51 tiles that hold 51 shapes; `TS_DAC` is 75×32 and holds no shape. Both layers state `bLayerCollides = False`, so the collision comes from the tile shapes, not the layer flag. The map's body setup holds 321 box elements, 6 convex elements and a trace flag of 0.

**Read then write with no change gives the input bytes.** The writer loads the package, sets one float, and the library writes it. A copy set to the thickness it already has is byte for byte the file, 320,469 bytes: the test compares SHA-256 before it compares anything else.

**A file that does not fit is refused with a sentence.** A room with no foreground map gives `has no foreground tile map: there is no file at …`; `DAC_003` is such a room. A thickness of 0 or 5000 gives `is not a thickness this build writes; it writes 0.01 to 4096`. An output that is the game's own file gives `a copy is written beside the project, never over the game's own file`. A missing tile set gives `uses the tile set …, and there is no file at …, so its collision was not read`.

**The gate learns no rule, and the row says why.** The check is real but not cheap: reading one foreground package takes about 0.1 s, and a layout names 113 rooms, so checking every room took the gate from about 2 s to 15 s. That price is not worth a rule that stays silent on his folder, so the thickness is checked where it is changed, by the panel and **Check only**, and the gate does not read the foreground maps. Separately, the gate now takes about 7 s, because it reads the three string tables and the locres file of phases 52 and 53 for their own rules.

**What the panel cannot write, in its own words.** "A cell collides when its tile set gives that tile a collision shape. This build reads those shapes and writes the map's thickness only. The layer collision flags and the per-tile collision shapes are read, not written." The body setup is named the same way.

**Not tested.** Only the format of his tile maps is read: a map with no `AllocatedCells`, or with a cell that names an export instead of an import, is not in his game and is not covered. The tile shapes are counted, not measured: this build does not give their box size or vertices, so a shape that is a polygon is counted as one like a box.

**Test.** `CollisionTests` (6): `DAC_000` reads 48×28 tiles of 16×16 with thickness 64, two layers, both tile sets, and 327 colliding cells; a copy with no change has the same SHA-256; a thickness of 48 writes and reads back with every layer and cell count equal and his file unchanged; a dry run keeps nothing; a room with no foreground, a thickness of 0, a thickness of 5000 and a copy over the game's file are refused with a sentence; and a cell count against its tile set agrees with the layer it sits in. `CollisionApiTests` (3): the route reads the room, a thickness checks in a copy and writes nothing, and a thickness of 0 is a typed 400. Shot: `docs/shots/31-collision.png`.

**Not built.** The tile shapes and the layer collision flags are read only. A room with no foreground map cannot be given one.

## Phase 31 — Starts and doors [BUILT]

**What a person does.** Opens **Game data → Starts**, picks a room of the open layout, and sees its player starts and the door links the logic table names for it. A start is added by copying a start already in the room to the place that is typed; the copy and the read-back are the room editor's. **Check only** deletes the copy. The door links are shown, not made.

**What the real room holds, measured 13 December 2026.** `DAC_000` has one start, `PlayerStart_3` at (512, 0, 220), and three door links: `DAC_000_0_0_Left`, `DAC_000_1_0_Right` and `DAC_000_1_1_Right`, each with `Target` `map`. No room package holds a door actor: a door is a cell in the room row's `DoorList` plus a logic row that names the cell.

**The gate learns one rule.** `ROOM_START_MISSING`: a room of the layout that holds no `BP_PlayerStart` is an error, because the game has no place to put the player when the room opens. The rule reads the same package pass as the chest rule, so it costs no extra time: 113 packages for 118 room names, about 2.4 seconds in total. On his install every room that was read holds a start, so the rule passes and the unproven list stays at 5. A package the gate could not read keeps the rule unproven with the count and the first names.

**Test.** `StartTests`: the real room reads its one start and three door links with target `map`; `PlayerStart_3_copy` at (100, 0, 200) is added to a copy, the copy reads two starts with the original still at (512, 0, 220), and the game's room still reads one; a dry run keeps no file; `BP_ItemChest_C_1` is refused with "not a player start" and no file is written; a fixture room with no start fails `ROOM_START_MISSING` with `DAC_000.umap` and the row, and `STR_000` and `END_000` read their starts. Shot: `docs/shots/24-starts.png`.

**Not built, and why.** Linking a door needs a value in the room row's `DoorList`, which is an array: the table engine reads the array as one read-only value and does not name its entries, and this build cannot add an array entry. A door actor does not exist in any of the rooms that were read, so there is nothing to move instead. The panel shows the logic rows that name the doors and says that it writes none. Adding a start copies an existing start; a room with no start cannot get its first one from this panel, and the gate reports it instead.

## Phase 30 — Layers [BUILT]

**What a person does.** Opens **Game data → Layers**, picks a room of the open layout, and sees one card per layer: the tile map it holds and the place of its tile-map part in x, y and z. A place is written to a copy of the room package, read back, and compared with the other two layers; **Check only** deletes the copy.

**What a layer is, measured 13 December 2026.** `DAC_000` holds three: `BP_RoomLayer_C_1` with `DAC_000_FG` at (32, 0.01, 1760), `_C_3` with `DAC_000_BG1` at (−159.667, −200, 1698.333) and `_C_4` with `DAC_000_BG2` at (−351.333, −400, 1956.667). The layer actor holds no place of its own: its `PaperTileMap` part does. The panel shows the part's place, not a zero from the actor root, and moves that part.

**The engine learns one small step.** `RoomEditor.MovePart` moves a named part of an actor: it finds the part through the actor's own property, then uses the same place write, copy, read-back and comparison every other room edit uses. `RoomLayers` reads and calls it. No new writer.

**The gate learns no rule from layers, and the unproven list shrinks by one.** A layer is art, and this build reads no rule about where art sits. The chest flag rule is the change here: the gate now reads the room packages of the layout for chests, 113 packages for 118 room names because the five `Transition` names share one package. It reads them side by side in about two seconds, so a gate run on his install takes about 2.3 seconds. `CHEST_FLAG_EMPTY` is now a real answer rather than unproven: every chest it read has a flag, so the untouched install reports **0 errors, 5 unproven, 0 warnings**. If a package of the layout cannot be read, or no layout is named, the rule says that in its own words instead of passing.

**Test.** `LayerTests`: the real room holds the three layers named above with a tile map each and a place off the zero point; `BP_RoomLayer_C_1` x 32 → 48 is written to a copy, the copy reads back 48 while the other two keep their places, and the game's own package still reads 32; a dry run keeps no file; `BP_ItemChest_C_1` and a name that is not there are both refused with a sentence. `ChestTests` changes too: a fixture with no package read is unproven, and a fixture chest with no flag is an error. Shot: `docs/shots/23-layers.png`.

**Not built.** A layer cannot be added, deleted or turned by this panel, and a tile map cannot be swapped; the room editor has no move for a whole room's art. The panel says what it does and does nothing else.

## Phase 34 — Enemy sheet [BUILT]

**What a person does.** Picks **Enemies**, picks an enemy, and changes health, attack, defence, experience, weight or flags. The sheet groups them as Life, Attack, Defence, Experience and weight, Kind, and Resistance.

**File.** `Content/DataTable/DT_EnemyParameter.uasset`, row struct `SEnemyParameter`, 73 rows, 1,027 writable values. `Skeleton` holds 18 values: `MaxHealth` 500, `MaxPhysicalAttack` 230, `Weight` 2, `IsRandom` true, and `SpawnClass` as an asset reference this build reads only.

**Test.** `TableTests` reads the real `Skeleton` row and checks a writable health and a read-only spawn class. The page shot `docs/shots/12-game-data-enemies.png` shows the row.

**Not built yet.** A new row cannot be added, a value cannot be deleted, and a table copy cannot be installed in the game. The panel says all three.

## Phase 38 — Item sheets [BUILT]

**What a person does.** Opens **Game data → Tables**, picks **Items**, **Weapons**, **Armour**, **Accessories**, **Consumables**, **Food**, **Progression items**, **Special items** or **Upgrades**, and changes a value in place. Each sheet has its groups, its cards, a Set button and the **Check only** switch. The writer is the same `GameTables` engine phase 29 uses: no new writer.

**What the tables hold, measured 13 December 2026.** The catalogue `DT_ItemParameter` has 745 rows: `IconIndex` int, `ItemType` (enum, read only), `ItemLimit`, `ColorScheme`, `ItemTier`, `Exclusivity` (read only). The eight kind tables: weapons 153 rows (`AttackValue` 22 on `LeatherWhip`), accessories 222, armour 104, consumables 119 (`Potion` `EffectValue` 0.1), food 99, progression 10, special 132, upgrades 5. Every one of the 944 kind-table rows has a catalogue row of the same name; nothing is missing today.

**The gate learns one rule.** `ITEM_KIND_ROW_MISSING`: a row of a kind table with no row of the same name in `DT_ItemParameter` is an error, and the message names the kind file, the row and that the catalogue is what the game lists an item from. On his install it finds nothing, so the list of unproven things does not grow or shrink from this phase. A kind table the loader could not read says so as unproven instead of passing.

**Test.** `ItemSheetTests`: every item table has a sheet; the real `LeatherWhip.AttackValue` 22 → 30 is written to a copy, the copy reads back 30 with all 153 rows and every other value equal, and the game's own table still reads 22; `AttackValue` `strong` is refused with a sentence that contains the value and "nothing was written"; a fixture whose weapon row is not in the catalogue fails the rule with the file and row; the real tables raise no `ITEM_KIND_ROW_MISSING`. Shot: `docs/shots/19-items-weapons.png`.

## Phase 39 — Drop grid [BUILT]

**What a person does.** Opens **Game data → Drops**, picks one of the three tables in the rail, and edits a cell in a grid: a row is an item or a pickup effect, a column is a value. Each cell has Set, and the panel has **Check only**. The writer is `DropTables.Set`, the phase 23 reader, with a dry run added now: the copy is written to a temporary file, read back and compared, then deleted when the check is on.

**What the tables hold, measured 13 December 2026.** Enemy drops 13 rows, one `DropRatio` each; 10 rows have a ratio and 3 (`GreatElixir`, `MiracleCure`, `MedicineJar`) have none, so their cell is empty and not invented. Candle and crate drops 11 rows with `Sprite` and `SpecialEffect` read only, `EffectValue`, `TimeLimit` and `LowGravity` writable. Drop groups 6 rows with `CommonDrop`, `RareDrop` and `DropRatio`.

**The gate learns nothing new, and the list does not change.** The enemy table's items were already checked by `ITEM_ROW_MISSING` since phase 63. The candle table names pickup effects (`HeartSmall`, `OneUp`), which have no item row, so checking them as items would report 11 false errors; they are not checked, and the grid says why. A drop row that names no item still fails the gate: nothing about this phase made a new name checkable, so no unproven rule was resolved.

**Test.** `DropTests` adds a dry run that names the value, keeps nothing and leaves the game's table at 27, and a fixture whose drop row is `NoSuchItem` fails `ITEM_ROW_MISSING` naming `DT_EnemyDropParameter.uasset` and the row. The phase 23 tests still edit a real row and read it back, refuse a value that is not a number, and cover the unknown table, row and value. Shot: `docs/shots/20-drops-grid.png`.

## Phase 41 — Chest sheet [BUILT]

**What a person does.** Opens **Game data → Chests**, picks a room of the open layout, and sees one card per chest: the event flag it sets, which way it faces, the mimic chance and the sprite. The flag and the facing are written to a copy of the room package, read back and compared. **Check only** deletes the copy.

**What the real chest holds.** `DAC_000` holds one chest, `BP_ItemChest_C_1`: `EventFlag` `DAC_000_Item_0`, `IsFacingLeft` true, sprite `Sprite`. `MimicChance` is a shape this build does not read (kind `other`, no value), so the card says so and never writes it; `MimicChance` and `MimicStream` are listed as read only.

**The gate learns one rule.** `CHEST_FLAG_EMPTY` is an error for a chest with no flag, because nothing says what opening it gives. When this phase was built the gate read no room package, so the rule was **unproven** and the list went from 5 to 6. Phase 30 fixed that: the gate now reads every room package of the layout, so the rule is an error or a pass. `CHEST_FLAG_NO_LOGIC` stays unproven: `DT_LogicParameter` has no `_Item` row at all (its `DAC_000` rows are `DAC_000_0_0_Left`, `DAC_000_1_0_Right` and `DAC_000_1_1_Right`), so a chest flag cannot be paired with a logic row by name. The untouched install reports **0 errors, 5 unproven, 0 warnings**.

**Test.** `ChestTests`: the real chest reads its flag and sprite and says the mimic chance is unread; `EventFlag` `DAC_000_Item_0` → `DAC_000_Item_9` is written to a copy, the copy reads back the new flag, the room still reads the old one, and every other property is compared by the room editor; a dry run keeps no file; `MimicChance` is refused with a sentence that names it; a fixture chest with no flag fails the rule with `DAC_000.umap` and the actor, and a fixture with no chest read is unproven. Shot: `docs/shots/21-chests.png`.

## Phase 42 — Container rules [BUILT]

**What a person does.** Opens **Game data → Tables → Containers** and changes a group: its common drop, its rare drop or the weight between them. The sheet is the table engine with a new sheet, so it has the same cards, Set and **Check only** as rooms and items. The **Drops** grid still holds the candle table itself.

**What the table holds.** Six groups: `Heart` (200), `StrUp`, `IntUp`, `ConUp`, `MndUp` (14 each) and `OneUp`. Each names a `CommonDrop` and a `RareDrop`; `OneUp` names `OneUp` twice and holds no weight. The candle table holds 11 rows, and every name a group uses is one of them today.

**The gate learns one rule.** `CONTAINER_DROP_MISSING`: a group's `CommonDrop` or `RareDrop` that is not a row of `DT_CandleDropParameter` is an error, with the group file, the group row and the field in the message. On his install it finds nothing, so the unproven list stays at six: none of the six depended on the group or candle table, and nothing here could resolve one. A group table or candle table the loader could not read says so as unproven rather than passing.

**Test.** `ContainerTests`: the sheet lists `CommonDrop` and `RareDrop`; the real `StrUp` weight 14 → 16 is written to a copy, the copy reads back 16 with six rows and the same other values, and the game's own table still reads 14; `often` is refused with its own name and "nothing was written"; the real groups raise no `CONTAINER_DROP_MISSING`; a fixture whose `RareDrop` is `NoSuchHeart` fails with the file, the row and the field. Shot: `docs/shots/22-containers.png`.

## Phase 55 — Save reader [BUILT]

**What a person does.** Opens **Game data**, picks **Saves**, and reads either save without Unreal: the class and engine, the flags as one searchable list with a count, the item lists with their counts, and the counts and names such as `FirstTimeFlag` and `DeathCount`. The panel says **Read only** in two places, and there is no button that writes.

**Files.** `Saved/SaveGames/Data0.sav` (101,292 bytes, `BP_GameSave_C`, 28 properties) and `System.sav` (1,787 bytes, `BP_SystemSave_C`, 1 property). No file is opened for writing, so there is no `.bak` to make.

**Versions read.** Save version 3, package versions 522 (UE4) and 1012 (UE5, where the complete type name arrived), engine 5.4.4 on branch `++UE5+Release-5.4`, custom version format 3 with 76 entries, save classes `/Game/System/Save/BP_GameSave.BP_GameSave_C` and `/Game/System/Save/BP_SystemSave.BP_SystemSave_C`. A file with another save version, another custom version format or a package below 1012 is refused with a sentence that names the number and the offset.

**The tag layout found.** Each property is:

| Field | How it is written |
| --- | --- |
| Name | FString; `None` ends the list |
| Type | complete type name: FString, int32 count, then that many nested type names, such as `SetProperty(NameProperty)` or `ArrayProperty(StructProperty(SInventoryParameter(/Game/System/Struct/Global/SInventoryParameter)))` |
| Size | int32, the bytes of the value only; a boolean writes 0 |
| Flags | uint8: `0x01` an array index follows, `0x02` a 16-byte property GUID follows, `0x10` a boolean is true |
| Index, GUID | int32 and 16 bytes, each only when its flag is set |
| Value | `Size` bytes: an array is a count then values, a set is a removed count, a count then values, a map is a removed count, a count then key and value pairs, and one element of a struct array is a tag list of its own that ends with `None` |

A zero byte sits between the save class and the first property in both files; it is kept and written back, not skipped. Reading then writing both files gives their own bytes.

**Not built yet.** Nothing writes a save (phase 56). `RandomRooms` (a map of `SDynamicRoomParameter`) and `PlayTime` (a `Timespan`) are kept byte for byte and listed as not read; no value is guessed. These two files hold no `HiddenWalls` property of their own: the name appears as one of the four `GuideUnlocks` entries in `System.sav`, and the panel says so.

## Phase 63 — Validation rules [BUILT]

**What a person does.** Runs `cvr gate --game <folder>`, opens **Game data → Gate**, or asks an MCP client. The gate reads the game's own tables, the save, the open layout and any texture folder, runs every rule, and says for each finding the file, the row and the field.

**The rules.** `MUSIC_MISSING` (a room's `MusicId` has no `DT_MusicParameter` row), `ENEMY_CLASS_UNKNOWN` (a `SpawnClass` package is not in `Content`), `ITEM_ROW_MISSING` (an enemy drop or a save item list names no `DT_ItemParameter` row), `ITEM_KIND_ROW_MISSING` (phase 38: a kind table row has no catalogue row), `CONTAINER_DROP_MISSING` (phase 42: a container group names a drop the candle table does not hold), `CHEST_FLAG_NO_LOGIC` (a save `_Item` flag has no `DT_LogicParameter` row), `CHEST_FLAG_EMPTY` (phase 41: a chest with no flag; unproven while the gate opens no room package), `DOOR_NOWHERE` (the layout rules already catch this and the gate carries it), `ROOM_NAME_DUPLICATE`, `ROOM_SIZE_MISMATCH` (the sheet's width and height against the layout's, with the sheet default 1x1), `REQUIREMENT_DANGLING`, `STRING_KEY_MISSING`, `TEXTURE_NOT_POWER_OF_TWO`.

**"I cannot tell" is a level of its own.** `FindingLevel.Unproven` is neither a pass nor a warning. It means the value behind the rule was not read, so the rule never counts it as clean. On the untouched install four rules say so:

- `STRING_KEY_MISSING`: no string-table reader is built (phases 52 and 53).
- `REQUIREMENT_DANGLING`: no table this build reads names a requirement.
- `CHEST_FLAG_NO_LOGIC`: the save's `END_000_Item_2` has no logic row, `DAC_000_Item_0` has no logic row either, and `DT_LogicParameter` holds no `_Item` row at all, so the plan's pairing of a chest flag to a row is unconfirmed.
- `CHEST_FLAG_EMPTY`: the chest reader exists (phase 41) but reads one room at a time, and the gate opens no room package, so it cannot tell.
- `ENEMY_CLASS_UNKNOWN` for `Death` and `Death2nd`: their `SpawnClass` holds no path this build can read.

The untouched install therefore reports **0 errors, 6 unproven, 0 warnings** and a verdict that does not call the result clean. (The fifth, `CHEST_FLAG_EMPTY`, arrived with phase 41; the list did not shrink, and phase 41 says why.)

**Test.** `GameValidationTests`: a clean facts set gives nothing; one fixture per rule fails that rule (and only that rule's message is checked, so a rule that silently passes is caught); a texture 100x128 and a room 3x3 against a 2x2 sheet are errors; a room the sheet leaves at 1x1 passes; the real folder has 0 errors and lists its unproven rules. Facts are built in memory, so no test needs a game folder; the real-folder test skips when there is none.

## Phase 64 — Install gate [BUILT]

**What a person does.** Runs the gate before an install. It dry-runs every pending write, reads the copy back, compares it with what was there, and lists what stayed unproven. Nothing installs while an error stands.

**What it does with a write.** When the in-memory project differs from the layout on disk, the gate writes the project to a temporary `.cvr` (in `%TEMP%`, never in the game folder), reads it back, validates the copy with the layout rules, and reports **proven** or **unproven** with a sentence. A layout the gate cannot read leaves the write unproven and blocks, because nothing was proved. A `.bak` is not made for a temporary file, and nothing is left behind.

**Test.** `GateTests`: the untouched install passes with 0 errors and no pending write; a fixture with one bad music row blocks with 1 error that names file, row and field; a pending save-flag write is proved by the temp copy; a layout path that does not exist leaves the write unproven and blocks. The suite runs in sequence, because two readers of the same package collide on the file lock.

**Seen.** `docs/shots/17-game-data-gate.png` is the gate on the real folder: 0 errors, 6 unproven, 1/1 pending write proved, verdict **No error stands**. `docs/shots/18-game-data-gate-blocked.png` is the same gate on a copy whose `DT_RoomParameter` row `DAC_000` names `BGM_NoSuchTrack`: 1 error, verdict **Blocked**, and the message names the table, the row and the field.

## Phase 65 — MCP tools [BUILT for the panels that exist]

**What a person does.** Points an MCP client at `cvr mcp --stdio` (or the HTTP endpoint) and uses the same panels an agent can: `table_list`, `table_show`, `table_set` and `save_read`. The other panels have no tool yet, because they have no panel yet.

**Same core, one route.** Each tool calls the same core the CLI route calls: `GameTables.Catalog`, `GameTables.Read`, `GameTables.Set`, `Gvas.Read`. A set is a **dry run by default**: it writes a temporary copy, reads it back, compares every other value, and keeps nothing. A kept copy needs `dryRun: false` and an `output` outside the game's table folder; the game's own table is never written. A save read writes nothing at all.

**Test.** `McpClientTests` lists every tool against its CLI route (`table list`, `table show`, `table set`, `save info`) and fails on a missing or extra tool (25 now). A second test calls all four on the real game: the catalog counts, `DAC_000` in the room table, a set with no `dryRun` returns `dryRun: true`, `written: false` and leaves no file, and the save read round-trips.

## Phase 66 — Resources and prompts [BUILT]

**What a person does.** Points an agent at the server and lets it read what a tool has already seen, without a tool call: `cvr://rooms`, `cvr://tables` and `cvr://save`, beside the four resources that were there. A third prompt, `read_game_data`, walks an agent through them for a question about the game's rooms, tables or save.

**What each one holds.** `cvr://rooms` lists every room of the last layout or project read: its name, area, cell, save flag and whether the base map has details for it. `cvr://tables` holds the catalogue of the last game folder a table tool read, and the last table whose rows were read with up to 50 row names. `cvr://save` holds the last save read: class, engine, byte count, property count and whether reading then writing gives the same bytes, with `readOnly: true` beside it. Each one says in words what to call when it is still empty, so an agent is never left with a blank answer.

**Test.** `McpClientTests` lists the seven resources and finds the three new ones, reads `cvr://rooms` after `layout_info` and finds `STR_000` and the save flag, reads `cvr://tables` and `cvr://save`, and lists the three prompts by name.

## Phase 67 — Write safety [BUILT]

**What a person does.** Nothing: the gate is in the server. Every writing tool passes one check before it writes: `WriteGuard.Check`.

**The three rules.** A write lands only **inside the edit folder** — `CVR_EDIT_ROOT` when it is set, and the folder the server was started in otherwise. A write happens only with **`confirm: true`**; without it the tool refuses, names the file it would have written, and leaves nothing behind. And every write that happens is **logged**: one JSON line in `.cvr-audit.jsonl` inside the edit folder, with the time, the tool, the file, its byte count and its SHA-256.

**Which tools it covers.** Every tool that writes: `layout_export`, `layout_import`, `layout_new`, `layout_move`, `layout_add`, `layout_pair`, `layout_duplicate`, `layout_remove`, `layout_save`, `room_move`, `room_duplicate`, `room_delete`, `room_install`, and a kept `table_set`. A table dry run needs no confirm, because it keeps nothing.

**Test.** Three tests on the real server: a `layout_move` with no confirm returns an error that says "only with confirm true" and leaves no file; a write to a path outside the edit folder returns an error that names the folder, and leaves no file; and a write that succeeds adds a line to the log with the tool, the file name, the byte count and a SHA-256.

## What the plan does not know

- Whether `DT_RoomParameter` is read at runtime, or only by the map pipeline. Read `CVR_Instance` and `BP_RoomManager`, then test one row in a development build.
- How a chest's `EventFlag` becomes its item: read `BP_ItemChest` and the `DT_LogicParameter` fields.
- What `DropRatio` weighs against: read `BP_RandoManager`.
- Whether patrol data exists at all: read the enemy Blueprints.
- The collision shape of a room: read room exports.
- Whether a save that is written by the toolkit, without the engine, is accepted by the game: needs phase 56 and a copy of a save.
- Whether the game reads StringTables or `.locres`: read `DefaultGame.ini` and the UI assets.
- The sound package layout: read `DOS_DarkChapel.uasset` with UAssetAPI, try extraction on a copy.
- Texture compression: stopped by a limit, not a missing file: the game keeps its Oodle decoder inside its executable and exports none of it.
- The shipped build container: its files are named with a size and not a usable place, and the data behind them is Oodle-compressed; see BLOCKED.md.
- The loader: A, B, C or D is still the owner's call.

## Part two, seen

The new page was looked at on 13 December 2026. A headless run took `docs/shots/11-game-data-rooms.png` and `12-game-data-enemies.png` with Playwright's own Chromium; your Edge was not opened, and the run reported no page errors. The shots showed the table rail and the sheet cut at the bottom edge, a word split in the row column, and a read-only value showing a C# type name. All three are fixed: the columns scroll inside the card, the meta line breaks between values, and a shape this build only reads now shows its kind.

The gate was looked at on the same day: `17-game-data-gate.png` (the real folder, 0 errors, 5 unproven, verdict **No error stands**) and `18-game-data-gate-blocked.png` (a copy with a music id that does not exist, 1 error, verdict **Blocked**). Both name the file, the row and the field, and both keep the unproven list apart from the errors. One thing showed and was accepted: the gate takes a few seconds on the real folder, so the panel says it is reading rather than showing an empty result.

## First three builds, in this order

1. **Table engine and phase 29.** One primitive opens room, enemy, item, music, spawner and logic rows. Built.
2. **Save reader (55).** The riskiest unknown. Read-only first, then a copy. It unlocks flags and the seed test run.
3. **Validation gate (63 and 64).** Every later write depends on it, so a mod that would break the game is caught before install. Built, with phase 65 on top.

UE is needed for none of the first three.
