# Package probe

A small console app that opens a UE 5.4 package with UAssetAPI and prints the
name map, the imports, the exports, the default object properties and the text
inside each export. It answers questions about the game without the editor, and
it proves that UAssetAPI reads these packages, which the toolkit depends on.

## Run

```
dotnet run -- "C:/Games/CVR/Content/System/CVR_Instance.uasset"
dotnet run -- "C:/Games/CVR/Content/System/Manager/BP_RandoManager.uasset" --grep MapFile
dotnet run -- "C:/Games/CVR/Content/System/Manager/BP_RandoManager.uasset" --functions
dotnet run -- "C:/Games/CVR/Content/System/Manager/BP_RandoManager.uasset" --dump RandomizeRooms
```

`--functions` lists every compiled function with its instruction count, and
`--dump <name>` prints a function's bytecode one instruction per line, through
`UAssetAPI`'s `KismetSerializer`. The dump is how the randomizer's rule was read.

The first run restores `UAssetAPI` 1.1.0 from nuget.org.

## What it found

Game 0.5.1, 11 December 2026. The full write-up is section 1.5.1 of
[docs/ROADMAP.md](../../docs/ROADMAP.md).

- `CVR_Instance` carries the layout settings: `MapFileDirectory` = `Maps`,
  `MapFileExtension` = `CVR`, `MapFileHeader` = `CVRMAP`, plus `PixelsPerTile`,
  `ChunkWidth` and `ChunkHeight` for the in-game map screen.
- The file is not read there. `BP_RandoManager`, a manager Actor, imports
  `GetProjectDirectory` and `FindFiles` from the engine plugin
  `BlueprintFileUtils`, and `ReadExternalBinaryFile` from the game module. It
  reads a layout in `ParseExternalMapData`, which runs from `ReceiveBeginPlay`.
- Neither package contains a file name, and no package in the game contains
  `MAP_000` or `.cvr`. The folder listing is the layout pool.

## What it found in the randomizer

`BP_RandoManager`, 11 December 2026, from bytecode and the plugin source:

- `FL_Global.HashStringForMd5` seeds every stream: the first four bytes of
  `MD5(utf8(text))`, big-endian, as a signed 32-bit number. The blueprint passes
  a length of `int.MaxValue`, so only four bytes count.
- `GlobalStream` is seeded from `FL_Game.GetCurrentFilename`, which returns
  `CVR_Instance.GameSaveInstance.Filename`. `RoomStream` is seeded from that file
  name plus the room name, with no separator.
- `RandomizeRooms` fills `RandomMapPool` from the maps folder and makes one
  `Array_RandomFromStream` call, the engine's "Random Array Item from Stream".
  One draw fixes the layout, and the ubergraph resets the stream after it.

## Limits

The probe reads properties and text. It does not rebuild a Blueprint graph, so
node wiring is inferred from imports, function names and default values. The
order of a string join and the choice between several `.cvr` files are still
open; see the open questions in the roadmap.
