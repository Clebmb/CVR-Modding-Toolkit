# Formats

Written from the code in `tools/Cvr.Core`. If this page and the code disagree,
the code is right and this page has a bug.

## Run layout file (`.cvr`)

The game reads these files at `BeginPlay`: it takes the project directory, adds
`Maps`, lists every file with the extension `CVR`, and reads one of them (see
section 1.5.1 of the [roadmap](ROADMAP.md)). The file holds no geometry. It says
which rooms exist in a run and where each room sits on the castle map.

### Bytes

| Offset | Size | Type | Meaning |
| --- | --- | --- | --- |
| 0 | 6 | ASCII | the header `CVRMAP` |
| 6 | 1 | `uint8` | name length in bytes, 0 to 255 |
| 7 | name length | ASCII | room name |
| ... | 4 | `int32` big-endian | grid X of the room origin |
| ... | 4 | `int32` big-endian | grid Z of the room origin |
| ... | 1 | `uint8` | save room flag: 0 or 1, any non-zero byte reads as true |

After the header come records back to back until the end of the file. One record
is `10 + name length` bytes. There is no room count, no version number, no
checksum, no padding and no terminator. The file ends where the records end.

The smallest valid file is 6 bytes: the header and no rooms
(`Maps/MAP_Base.cvr`).

### Room names

Two shapes are in use:

- `<AREA>_<index>`, for example `DAC_007`. The area is the part before the
  underscore.
- `Transition.<n>`, for example `Transition.5`, for a connection room. There is
  also a bare `Transition` room. The area of all of these is `Transition`.

Areas in the shipped maps: `STR`, `DAC`, `UMZ`, `MET`, `END`, plus `Transition`.
Area codes reserved for later areas, from the Map Builder's colour table: `GDN`,
`DGH`, `TWR`, `CRC`, `SND`, `TOP`, `PRS`, `MNS`, `LIB`.

### What the file does not hold

Room size, doors, music, time limit, gimmicks, gameplay logic, the room's asset
path, or the area name. The game derives all of that from the room name and its
own data tables.

### Reading

`CvrLayoutReader.Read` keeps the file order and records the byte offset of every
record, so an error can name the place it happened. Rules:

- A file shorter than the header is an error at offset 0.
- A header other than `CVRMAP` is an error at offset 0. The message shows the 6
  bytes it found.
- A record that runs past the end of the file is an error at the offset where
  that record starts, and the message says how many bytes it needed and how many
  were left. This covers a cut name, cut coordinates and a length byte that
  claims more than the file holds.
- A name byte outside ASCII (`0x80` and up) is an error at that byte's offset,
  because the format holds ASCII names and a lossy read could not be written
  back.

Empty names are not rejected by the reader or the writer. Nothing in the toolkit
writes one, and phase 4 validation reports them.

### Writing

`CvrLayoutWriter.Write` emits the header and one record per room, in list order.
It never adds a byte that the format does not define.

- A name longer than 255 bytes cannot be written, because the length field is
  one byte.
- A name with a character above `0x7F` cannot be written, for the same reason
  the reader refuses one: the format cannot carry it.
- The save flag is always written as `0` or `1`.
- Nothing else is written: no backup file, no temporary file, no trailing byte.

`CvrLayoutWriter.Write(layout, path)` writes the path it is given and no other
path. The tool has no default output: `cvr layout write` needs `--out`, so a file
in a game folder changes only when a person names it.

Reading a file and writing it back gives the same bytes. That holds for
`MAP_000.cvr`, `MAP_001.cvr` and `MAP_Base.cvr`, which the tests check with a
byte comparison and a SHA-256 digest.

## Project document (`.json`)

`cvr layout export` writes one, and `cvr layout import` reads it. It holds the
same rooms as a layout, plus what the base map knows about each room, so a person
or an agent can see the whole picture in one readable file.

### Shape

```json
{
  "format": "cvr-project",
  "formatVersion": 1,
  "sourceLayout": "MAP_000.cvr",
  "rooms": [
    {
      "name": "STR_000",
      "x": 0,
      "z": 0,
      "save": false,
      "details": {
        "width": 2,
        "height": 1,
        "type": "Normal",
        "doors": [ { "x": 1, "z": 0, "direction": "Right" } ],
        "music": "None",
        "timeLimit": 10,
        "noGimmicks": true,
        "endgame": false
      }
    }
  ]
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `format` | yes | always `cvr-project` |
| `formatVersion` | yes | `1`; any other number is refused |
| `sourceLayout` | no | name of the layout the project came from |
| `rooms[].name` | yes | room name, checked by the grammar below |
| `rooms[].x`, `rooms[].z` | yes | grid position, as in `.cvr` |
| `rooms[].save` | no | save room flag, default false |
| `rooms[].details` | no | base map data, or absent when the base map has no such room |
| `details.width`, `details.height` | no | room size in tiles, default 1 |
| `details.type` | no | `Normal`, `Boss` or `Transition`, default `Normal` |
| `details.doors` | no | list of `{ "x", "z", "direction" }`, default empty; direction is `Left`, `Right`, `Down` or `Up` |
| `details.music` | no | music id, default `None` |
| `details.timeLimit` | no | minutes, default 0 |
| `details.noGimmicks`, `details.endgame` | no | flags, default false |

An unknown property is refused, so a typo like `"sav"` cannot be dropped in
silence. Export always writes every field it knows, so export then import gives
the same `.cvr` bytes.

`details` is dropped when a `.cvr` is written, because the file cannot hold it.
It stays in the project.

### Room name grammar

One function decides this, `RoomName.TryParse`. The project reader, the exporter
and the importer all use it.

| Shape | Example | Rule |
| --- | --- | --- |
| area room | `DAC_007` | three capital letters from `area_color.json`, an underscore, exactly three digits |
| transition | `Transition.5` | `Transition`, a dot, one to three digits with no leading zero |
| master transition | `Transition` | the bare name, index 0 |

Anything else is refused, and the message names the room and the reason. The
`layout info` command still reads such a file, because the game may accept names
this build has not seen.

### Area codes and the next index

`area_color.json` (Map Builder) lists 14 codes. `shipped-areas.json` records the
five the game uses, `STR`, `DAC`, `UMZ`, `MET` and `END`, with the level count
from the game tree. The other nine stay valid names and are marked reserved:
`GDN`, `DGH`, `TWR`, `CRC`, `SND`, `TOP`, `PRS`, `MNS`, `LIB`. `cvr areas` prints
all 14 with their colour and that mark.

`RoomPool.NextIndex(area)` returns the first free number from 0 up, the same rule
as the Map Builder's `get_available_room_index`: a number freed by a deleted room
is used before a new one is handed out.

## Content index (`content-index.json`)

The index of a game folder. It is written only to the user's cache, at
`%LOCALAPPDATA%\CvrModdingToolkit\index\content-index-<hash>.json`, where the
hash is the first 16 hex digits of the SHA-256 of the full game folder path. The
game folder is never written to.

Every list is sorted, so two builds of one folder give the same bytes.

| Property | Meaning |
| --- | --- |
| `format` | `cvr-content-index` |
| `formatVersion` | 1 |
| `gameFolder` | full path of the game folder |
| `buildStamp` | `ProjectVersion` from `Config/DefaultGame.ini`, or `unknown` |
| `engineVersion` | `EngineAssociation` from the `.uproject`, or `unknown` |
| `fingerprint` | see below |
| `packageCount` | level packages, room and other together |
| `areas[]` | `{ "code", "rooms" }`, one per area folder with room packages |
| `rooms[]` | `{ "name", "area", "package" }`, package path from the game folder |
| `unusedPackages[]` | level packages that are not rooms, for example `Title` |
| `dataTables[]`, `structs[]`, `music[]` | asset names, from file names |
| `assets[]` | `{ "kind", "count" }` for `map`, `dataTable`, `struct` and `sound` |

A room package is `Content/Level/<ARE>/<ARE>_<nnn>.umap`. The single
`Content/Level/Transition/Transition.umap` serves every transition room. Any
other level package goes to `unusedPackages`.

The fingerprint is a SHA-256 of the game folder path and, for each of
`Content/Level`, `Content/DataTable`, `Content/System/Struct` and
`Content/Sound`, the file count, the total bytes and the newest write time, plus
the write time of `Config/DefaultGame.ini`. A cache whose fingerprint differs
from the folder is thrown away before use.
