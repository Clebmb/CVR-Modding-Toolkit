# CVR Modding Toolkit

Tools for making mods for **Castlevania Remembrance**, a UE 5.4 fangame.

One set of tools, three ways in: a browser UI for people, a command line for
scripts, and an MCP server for agents. All of them call the same commands, so
they validate the same way and produce the same files.

Nothing is built yet. This repository holds the plan, one piece of research, and
the first code: a package reader that answers questions about the game without
opening the editor. The plan is in [docs/ROADMAP.md](docs/ROADMAP.md).

## What it will do

- Open the castle layout, move rooms, add and remove them, and write the `.cvr`
  file the game reads when a run starts.
- Check a layout before it is written: rooms on top of each other, doors with no
  partner, rooms the game does not have.
- Add sprites, enemies, items, audio and text through the same commands.
- Undo anything, and show the diff before a file changes.

## How it is put together

```
Cvr.Core        formats, model, validation and commands
Cvr.Cli         `cvr ...` for scripts and agents
Cvr.Host        local HTTP API, serves the UI, hosts the MCP server
ui/             React app, same API
ue/CVRModBridge Unreal 5.4 editor plugin, for the work only the editor can do
```

The core is C# on .NET 8. The game is a wall of `.uasset` packages, and reading
them outside the editor needs a package library that actually works. `UAssetAPI`
does, and it is C#, so the core is C# too. That one library then carries the CLI,
the server and the MCP host.

The UI is React, TypeScript, Vite, Tailwind and PixiJS. Colours, spacing and type
live in one tokens file, so the look can change without touching components.

## Requirements

- .NET 8 SDK
- Node 20 or newer, for the UI
- Unreal Engine 5.4.4 and Visual Studio 2022, only for the editor plugin
- Your own copy of Castlevania Remembrance 0.5.1, to test against real data

## Status

Planning, with the map format and the game's layout loader already worked out.
Phase 1 of the roadmap (read the three shipped layouts and print them) is next.

## Licence

MIT. See [LICENSE](LICENSE).

This repository contains no game content and no Konami assets. You point the
tools at your own copy of the game. Castlevania Remembrance is the work of
Lakifume and the people credited in its own repository; this toolkit is a
separate, unofficial project.

The map format and its editing rules were worked out in the [CVR Map
Builder](https://github.com/Lakifume/CVR-Map-Builder), which is also MIT.
