# The Unreal Editor plugin (optional, needs Unreal)

**The toolkit does not need Unreal Engine, and it does not need this plugin.**
Rooms are read and edited in C# with `UAssetAPI`: `cvr room actors`, `cvr room
move`, `cvr room duplicate` and `cvr room delete` move one actor, copy it, or
delete it in a copy of the package, and `cvr room install` puts the copy in the
game folder. No editor, no project file, no engine install.

The plugin is for the work that is easier inside the editor, and it is optional:

- seeing a room with the engine's own viewport, gizmos and snapping while you
  move an actor;
- changing what the engine serialises for a component or a blueprint default
  that the toolkit refuses to guess at;
- cooking a package for a build, which only the engine can do.

It is **source in this repo, and it is not compiled**. No Unreal Engine is
installed on the machine that wrote it, so no one has built it, opened it or seen
it run. The first build may need small fixes; that is expected. This page says
what to do and what to look for. Nothing in the toolkit waits for it.

It lives in `Plugins/CvrModding/`:

```
Plugins/CvrModding/
  CvrModding.uplugin                 the descriptor: one Editor module, engine 5.4
  Source/CvrModding/
    CvrModding.Build.cs              the modules it links
    CvrModding.h / .cpp              the module, the Window menu entry and the tab
    CvrModdingBridge.h / .cpp        runs the cvr toolkit and reads its JSON
    CvrModdingLibrary.h / .cpp       the Blueprint functions: eight actions and the folder
    SCvrModdingPanel.h / .cpp        the panel the menu opens
```

The plugin adds no code to the game. It is an editor module: it opens packages,
moves actors in a transaction and mounts a folder, and it does nothing at run time.
It asks the toolkit for every rule (`cvr editor layouts|rooms|room-path`), so a
room moved in the editor and a room moved by `cvr room move` follow the same
rules. The plugin is not a second implementation.

**Which folder to point it at.** The editor can only open *project* content. Point
the panel at the **source project** (`C:\Users\User\Documents\CVR`, the folder with
`CVR.uproject` and `Content\Level`). The shipped build (`C:\Games\CVR\CVR`) holds
cooked packages in `.ucas` files, and no editor can open those. You edit rooms in
the project; a layout for a playtest goes into the shipped build's `Maps` folder
with `cvr install`.

**What the plugin does and what the toolkit does.** Layouts, room names and the
room-to-package rule are answered by the `cvr` toolkit, so no rule is written
twice. The plugin runs `cvr editor layouts`, `cvr editor rooms` and
`cvr editor room-path`, reads the JSON and then does the editor work.

## 1. Put the folder in the project

Copy `Plugins/CvrModding` into the project's `Plugins` folder, so the file
`<project>/Plugins/CvrModding/CvrModding.uplugin` is there. If the project has no
`Plugins` folder, make one.

## 2. Tell the plugin where the toolkit is

The plugin looks for the toolkit in this order:

1. `CVR_CORE_EXE`, an environment variable, for example
   `C:\work\cvr.exe`.
2. `<project>/tools/Cvr.Cli/bin/Debug/net8.0/cvr.exe`, the repo build. This is the
   one that works today.
3. `cvr` on the system path.

Nothing else is needed: no NuGet package, no DLL to copy, nothing in the game
folder.

## 3. Generate project files and build

1. Right-click the `.uproject` and choose **Generate Visual Studio project files**.
   If that is not there, run
   `"%ProgramFiles%\Epic Games\UE_5.4\Engine\Build\BatchFiles\GenerateProjectFiles.bat" <project>.uproject -game -rocket -progress`
   from a Developer Command Prompt.
2. Open the solution and build **Development Editor**, or from the command line:
   `"%ProgramFiles%\Epic Games\UE_5.4\Engine\Build\BatchFiles\Build.bat" CVREditor Win64 Development -project="<project>.uproject" -waitmutex`
3. Read the first error, if any. The likely ones are an include that moved
   between 5.4 and 5.5, or an overload of `AddMenuEntry`. Both are one-line
   fixes in `CvrModding.cpp`.

The test suite checks the descriptor, the file list, the module list and the
function names. It cannot check that the C++ compiles.

## 4. Open the project

1. Start the editor with the project.
2. **Edit → Plugins**, search for **CVR Modding**. It is an editor plugin, so it is
   already enabled when the descriptor is in `Plugins/`. If the editor offers to
   restart, restart.
3. Look at the **Window** menu for **CVR Modding**. Click it. A dockable tab
   opens with a folder field, a layout field, a room field, an actor field and the
   action buttons.

If the menu entry is missing, the module did not load: open **Window → Output
Log**, filter on `CvrModding`, and read the error.

## 5. Prove each function

The panel prints every answer in the box at the bottom, so each step is one click.

| Function | What to do | What you should see |
| --- | --- | --- |
| Folder | Type `C:\Users\User\Documents\CVR`, press **Use this folder** | `folder: C:\Users\User\Documents\CVR` |
| `ListLayouts` | Press **List layouts** | `1 layout(s)`, then `MAP_000.cvr: 118 rooms, 11 save, 2040 bytes` |
| `ListRooms` | Type `C:\Users\User\Documents\CVR\Maps\MAP_000.cvr`, press **List rooms** | `118 room(s)`, then lines like `DAC_000 at -16,0 — …\Content\Level\DAC\DAC_000.umap` |
| Transition rooms | Press **List rooms**, look for a `Transition_…` line | every one names the same `Content\Level\Transition\Transition.umap` |
| `OpenRoom` | Type `DAC_000`, press **Open room** | the level editor opens `DAC_000`, and the outliner lists its actors |
| `ListActors` | Press **List actors** | `14 actor(s)` for `DAC_000`, then class, name and location |
| `MoveActor` | Select an actor name from the list, type it in the actor field, press **Move actor +100 Z** | `moved … to (x, y, z + 100) in one transaction`; the actor moves, and **Ctrl+Z** puts it back in one step |
| `SaveRoomPackage` | Press **Save package** | `before …`, `after …`, and `bytes changed: no` if you moved nothing, `yes` after a move |
| `MountMod` | Make a folder with a `Content` folder inside, type that folder, press **Mount mod** | `mounted … at /CvrMod/`; in the content browser, **Show Plugin Content** shows `/CvrMod/` |
| `UnmountMod` | Press **Unmount** | `unmounted /CvrMod/` |

A blueprint can call all of them: **Blueprint → CVR Modding**, under a class
library. The search box has them if the category is hard to find.

## 6. What this does not do

- It does not build the game, cook it or install anything. `cvr install` and
  `cvr mod install` do that.
- It does not add items, enemies, audio or text. Those need the loader, which is
  the decision in [LOADER.md](LOADER.md).
- It does not run in a packaged game. It is a module of type `Editor`.

## 7. If a step fails

- **`the toolkit did not start`**: the plugin cannot find `cvr.exe`. Set
  `CVR_CORE_EXE` to the full path and restart the editor.
- **`the toolkit gave no answer`**: the line shows the exact command to run in a
  terminal. Run it and read the error the toolkit prints.
- **`is not inside this Unreal project's Content folder`**: the folder field points
  at the shipped build or another copy. Point it at the project.
- **`no package at …`**: the layout names a room the project has no map for. The
  content index in the toolkit lists those rooms too.
