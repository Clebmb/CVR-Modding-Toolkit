# Agents: the MCP server

`cvr mcp` serves this toolkit over the Model Context Protocol, so an agent can
read and edit a castle layout with no editor running. It uses the official C#
SDK (`ModelContextProtocol.AspNetCore` 2.4.1) and the same core code as the CLI
and the page.

## Start it

```
cvr mcp                  # stdio: JSON-RPC on stdin and stdout
cvr mcp --http           # HTTP on 127.0.0.1:1748 at /mcp
cvr mcp --http --port 1750
```

stdio is the usual shape: the agent starts the process and talks to it. Logs go
to stderr, so stdout carries the protocol only.

For an agent that reads a configuration file, the entry looks like this:

```json
{
  "command": "C:/path/to/cvr.exe",
  "args": ["mcp"]
}
```

For a client that speaks HTTP, point it at `http://127.0.0.1:1748/mcp`. The
endpoint binds to `127.0.0.1` only.

## Tools

Every tool has one CLI command behind it. Nothing is implemented twice.

| Tool | CLI command | What it does |
| --- | --- | --- |
| `layout_info` | `layout info` | rooms, save rooms, areas, first room |
| `layout_validate` | `layout validate` | findings with code, level, room and offset |
| `layout_export` | `layout export` | `.cvr` to a JSON project |
| `layout_import` | `layout import` | JSON project to `.cvr`, with `.bak`, force rule |
| `layout_move` | `layout move` | move a room to a cell |
| `layout_add` | `layout add` | add a room to an area |
| `layout_duplicate` | `layout duplicate` | copy a room to the next free name |
| `layout_remove` | `layout remove` | remove a room |
| `layout_save` | `layout save` | set or clear the save flag |
| `layout_diff` | `layout diff` | added, removed, moved and changed rooms |
| `index_build` | `index build` | what the game folder holds |
| `areas` | `areas` | the 14 area codes and their colours |

Paths are full paths. Every edit tool takes an `output` path and writes a new
file; nothing is edited in place. `layout_import` refuses a layout with errors
unless `force` is true, and keeps an existing file at the output path as `.bak`.

## Resources

| URI | What it holds |
| --- | --- |
| `cvr://format` | `docs/FORMATS.md`, the file format and its rules |
| `cvr://areas` | the area codes with colours and shipped counts |
| `cvr://layout` | the last layout a tool touched in this session |
| `cvr://index` | the last content index a tool built |

## Prompts

- `plan_layout_change` — the steps for a change, from reading the layout to
  showing the diff.
- `audit_layout` — read one layout and report what is wrong, errors first.

## A session that works

```
1. layout_info     path=C:/work/MAP_000.cvr
2. layout_export   path=C:/work/MAP_000.cvr  output=C:/work/MAP_000.json
3. layout_validate path=C:/work/MAP_000.cvr
4. layout_move     path=C:/work/MAP_000.json room=DAC_005 x=24 z=-6 output=C:/work/step1.json
5. layout_validate path=C:/work/step1.json
6. layout_diff     before=C:/work/MAP_000.json after=C:/work/step1.json
7. layout_import   path=C:/work/step1.json output=C:/work/MAP_000.cvr force=false
```

Step 5 is the one to read: a room moved out of the castle leaves its doors
facing no room, which is `DOOR_NO_ROOM`, an error. Fix that before step 7, or
name a different cell.

## Rules for an agent

- Never write into a game's `Maps` folder unless the person names that file.
  Write to a work folder and let them copy it.
- Run `layout_validate` after every edit, and read the findings.
- Do not use `force` to get past an error you do not understand. Say what the
  error is and what would fix it.
- Keep the base map untouched: `layout_export` reads it, nothing writes it.
- Say which file each step wrote, with its full path.

## Tests

`dotnet test tools/Cvr.sln` runs the MCP harness in `tools/Cvr.Mcp.Tests`: a real
MCP client over HTTP and over stdio, every tool called, the resources and
prompts listed, and a ten-step agent run whose file is read back and checked.
