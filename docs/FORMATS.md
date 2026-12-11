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
