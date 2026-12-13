using System.ComponentModel;
using System.Text.Json;
using Cvr.Core.Authoring;
using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Install;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// The toolkit as MCP tools. Every one calls the same core code as a CLI command,
/// so an agent and a person produce the same file from the same input.
/// </summary>
[McpServerToolType]
public static class LayoutTools
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerTool(Name = "layout_info", ReadOnly = true, Idempotent = true)]
    [Description("Read a .cvr layout or a .json project and say what is in it: rooms, save rooms, areas and the first room.")]
    public static string LayoutInfo([Description("A .cvr layout file or a .json project file.")] string path)
    {
        Project project = Remember(ReadProject(path), path);

        return Text(new
        {
            path = Full(path),
            kind = Kind(path),
            rooms = project.RoomCount,
            saveRooms = project.SaveRoomCount,
            areas = project.Areas.Select(area => new { area = area.Area, rooms = area.Rooms }),
            roomsWithoutBaseData = project.RoomsWithoutDetails,
            firstRoom = project.Rooms.Count == 0 ? null : new { name = project.Rooms[0].Name.Text, x = project.Rooms[0].X, z = project.Rooms[0].Z },
        });
    }

    [McpServerTool(Name = "layout_validate", ReadOnly = true, Idempotent = true)]
    [Description("Check a layout for problems. Each finding has a code, a level, the room and the byte offset. An error means the game would break; a warning means it still loads.")]
    public static string LayoutValidate(
        [Description("A .cvr layout file or a .json project file.")] string path,
        [Description("Optional game folder. With it, a layout room with no package is an error.")] string? game = null)
    {
        Project project = Remember(ReadProject(path), path);
        CachedIndex? content = game is null ? null : BuildIndex(game, refresh: false);
        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(project), ToolData.Registry, ToolData.Pool, content?.Index);

        return Text(new
        {
            path = Full(path),
            rooms = project.RoomCount,
            errors = report.ErrorCount,
            warnings = report.WarningCount,
            clean = report.IsClean,
            findings = report.Findings.Select(finding => new
            {
                code = finding.Code,
                level = finding.LevelName,
                room = finding.RoomName,
                offset = finding.Offset,
                message = finding.Message,
            }),
        });
    }

    [McpServerTool(Name = "layout_export", ReadOnly = false, Idempotent = true)]
    [Description("Turn a .cvr layout into a readable JSON project you can edit as text.")]
    public static string LayoutExport(
        [Description("The .cvr layout to read.")] string path,
        [Description("Where to write the .json project.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_export");
        Layout layout = ReadLayout(path);
        ConversionReport conversion = ProjectConverter.FromLayout(layout, ToolData.Registry, ToolData.Pool);

        if (!conversion.CanWrite)
        {
            throw new McpException($"'{path}' has rooms this build cannot place, so the project would be incomplete.");
        }

        Remember(conversion.Project, target);
        WriteText(target, "the project");

        ProjectJson.Write(conversion.Project, target);

        byte[] written = File.ReadAllBytes(target);
        WriteGuard.Record("layout_export", target, written.Length, FileBackup.HashBytes(written));

        return Text(new { output = target, rooms = conversion.Project.RoomCount, saveRooms = conversion.Project.SaveRoomCount, audit = WriteGuard.LogName });
    }

    [McpServerTool(Name = "layout_import", ReadOnly = false, Idempotent = false)]
    [Description("Turn a JSON project back into a .cvr layout. It refuses a project with errors unless force is true, and keeps an existing file at the output path as .bak.")]
    public static string LayoutImport(
        [Description("The .json project to read.")] string path,
        [Description("Where to write the .cvr layout.")] string output,
        [Description("Write even when the validator finds errors. Default false.")] bool force = false,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_import");
        Project project = ReadProject(path);
        ValidationReport report = Validate(project);

        return WriteLayout(project, report, target, force);
    }

    [McpServerTool(Name = "layout_install", ReadOnly = false, Idempotent = false)]
    [Description("Install a layout into the game's Maps folder, the file the game reads. It keeps the file it replaces as a backup, writes only with confirm true, and records the write in the audit log. This is the one write that lands in the running game without a cook.")]
    public static string LayoutInstall(
        [Description("The .json project or .cvr layout to install.")] string path,
        [Description("File name inside Maps, for example MAP_000.cvr.")] string name,
        [Description("The game folder that holds Maps. Default: CVR_GAME.")] string? game = null,
        [Description("Install even when the validator finds errors. Default false.")] bool force = false,
        [Description("Write into the game folder. False changes nothing and names the file it would write.")] bool confirm = false)
    {
        string? folder = game ?? Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new McpException("layout_install needs a game folder: pass game, or set CVR_GAME to the folder that holds Maps.");
        }

        string root = Full(folder);
        string maps = System.IO.Path.Combine(root, "Maps");

        if (!confirm)
        {
            throw new McpException(
                $"layout_install would write '{name}' into '{maps}' and keep the file it replaces as a backup, and nothing was written. Call it again with confirm true when the change is the one you want.");
        }

        Project project = ReadProject(path);
        ValidationReport report = Validate(project);

        if (report.HasErrors && !force)
        {
            throw new McpException($"the layout has {report.ErrorCount} error(s), so nothing was installed. Pass force true to install it anyway.");
        }

        byte[] bytes = CvrLayoutWriter.Write(ProjectConverter.ToLayout(project));

        InstallReport install;

        try
        {
            install = GameInstall.Install(root, bytes, name, project.RoomCount);
        }
        catch (IOException error)
        {
            throw new McpException($"the install did not complete: {error.Message}");
        }

        WriteGuard.Record("layout_install", install.Path, install.Bytes, install.Sha256);

        return Text(new
        {
            game = install.GameFolder,
            maps = install.MapsFolder,
            fileName = install.FileName,
            path = install.Path,
            bytes = install.Bytes,
            sha256 = install.Sha256,
            rooms = install.Rooms,
            unchanged = install.Unchanged,
            summary = install.Summary(),
            backup = install.Backup is null ? null : new { path = install.Backup.Path, sha256 = install.Backup.Sha256, bytes = install.Backup.Bytes },
        });
    }

    [McpServerTool(Name = "layout_move", ReadOnly = false, Idempotent = false)]
    [Description("Move one room to a new cell and write the edited project to a new file.")]
    public static string LayoutMove(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Room name, for example DAC_005.")] string room,
        [Description("New cell X.")] int x,
        [Description("New cell Z.")] int z,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_move");
        Project before = ReadProject(path);
        Project after = Edit(before, project => LayoutEditor.Move(project, room, x, z), $"moved {room} to ({x}, {z})");

        return SaveProject(after, target, $"{room} moved from ({LayoutEditor.Find(before, room).X}, {LayoutEditor.Find(before, room).Z}) to ({x}, {z})", "layout_move");
    }

    [McpServerTool(Name = "layout_add", ReadOnly = false, Idempotent = false)]
    [Description("Add a room to an area on a cell. The name is the area code and the first free number. Give a width, a height and doors to make a room with a size you chose; leave them out and the base map fills in size and doors when it knows the room.")]
    public static string LayoutAdd(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Area code, for example DAC, MET or UMZ.")] string area,
        [Description("Cell X.")] int x,
        [Description("Cell Z.")] int z,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Room width in tiles. Leave out to use the base map.")] int? width = null,
        [Description("Room height in tiles. Leave out to use the base map.")] int? height = null,
        [Description("Doors as side:x,z, for example left:0,0. Repeat for each door.")] string[]? doors = null,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_add");
        Project before = ReadProject(path);
        RoomSpec? spec = Spec(width, height, doors);
        Project after = Edit(before, project => spec is null
            ? LayoutEditor.Add(project, area, x, z, ToolData.Registry, ToolData.Pool)
            : NewMap.Add(project, area, x, z, spec, ToolData.Registry, ToolData.Pool), $"added a {area} room at ({x}, {z})");

        return SaveProject(after, target, $"{after.Rooms[^1].Name.Text} added to {area} at ({x}, {z})", "layout_add");
    }

    [McpServerTool(Name = "layout_new", ReadOnly = false, Idempotent = true)]
    [Description("Make an empty layout file with no rooms, ready for layout_add and layout_pair. With a game folder, a name that is already in its Maps folder is refused, so a shipped layout is never replaced.")]
    public static string LayoutNew(
        [Description("File name of the new layout, for example NEW_000.cvr.")] string name,
        [Description("Where to write the .json project.")] string output,
        [Description("Optional game folder. With it, a name that is already in Maps is refused.")] string? game = null,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_new");

        try
        {
            if (game is not null)
            {
                NewMap.RefuseExisting(name, System.IO.Path.Combine(System.IO.Path.GetFullPath(game), "Maps"));
            }

            Project project = NewMap.Create(name);

            Remember(project, target);
            WriteText(target, "the project");
            ProjectJson.Write(project, target);

            byte[] written = File.ReadAllBytes(target);
            WriteGuard.Record("layout_new", target, written.Length, FileBackup.HashBytes(written));

            return Text(new
            {
                name = project.SourceLayout,
                output = target,
                rooms = 0,
                next = $"layout_add area=STR x=0 z=0 width=1 height=1 doors=[\"right:0,0\"] output={target}",
            });
        }
        catch (LayoutEditException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "layout_pair", ReadOnly = false, Idempotent = false)]
    [Description("Put a new room beside one that is there and pair their doors in one step. The new room is placed so a door of the room named and a door of the new room meet, so no door faces nothing. It refuses a side with no door, a room with no door on the facing side, and a cell that is taken.")]
    public static string LayoutPair(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Room to place the new room beside, for example STR_000.")] string room,
        [Description("Side of that room: left, right, up or down.")] string side,
        [Description("Area code of the new room, for example DAC.")] string area,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Width of the new room in tiles. Default 1.")] int width = 1,
        [Description("Height of the new room in tiles. Default 1.")] int height = 1,
        [Description("Doors of the new room as side:x,z. Leave out for one door facing the room named.")] string[]? doors = null,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_pair");
        Project before = ReadProject(path);

        Project after = Edit(before, project => NewMap.Pair(project, room, Sides.Of(side), area, Spec(width, height, doors), ToolData.Registry, ToolData.Pool), $"paired a {area} room beside {room}");

        ValidationReport report = Validate(after);
        ProjectRoom placed = after.Rooms[^1];

        return SaveProject(after, target, $"{placed.Name.Text} placed at ({placed.X}, {placed.Z}) beside {room}, {report.ErrorCount} error(s)", "layout_pair");
    }

    private static RoomSpec? Spec(int? width, int? height, string[]? doors)
    {
        if (width is null && height is null && (doors is null || doors.Length == 0)) return null;

        var list = new List<Door>();

        foreach (string text in doors ?? Array.Empty<string>())
        {
            list.Add(DoorOf(text));
        }

        return RoomSpec.With(width ?? 1, height ?? 1, list.ToArray());
    }

    private static Door DoorOf(string text)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        string[] cell = colon > 0 ? text[(colon + 1)..].Split(',') : Array.Empty<string>();

        if (colon <= 0 || cell.Length != 2
            || !int.TryParse(cell[0], out int x)
            || !int.TryParse(cell[1], out int z))
        {
            throw new McpException($"'{text}' is not a door; write it as side:x,z, for example left:0,0.");
        }

        return new Door(x, z, Sides.Of(text[..colon]));
    }

    [McpServerTool(Name = "layout_duplicate", ReadOnly = false, Idempotent = false)]
    [Description("Copy a room: the next free name in its area, on the nearest free cell beside it.")]
    public static string LayoutDuplicate(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Room name to copy, for example DAC_005.")] string room,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_duplicate");
        Project before = ReadProject(path);
        Project after = Edit(before, project => LayoutEditor.Duplicate(project, room, ToolData.Registry, ToolData.Pool), $"duplicated {room}");

        return SaveProject(after, target, $"{after.Rooms[^1].Name.Text} copied from {room} at ({after.Rooms[^1].X}, {after.Rooms[^1].Z})", "layout_duplicate");
    }

    [McpServerTool(Name = "layout_remove", ReadOnly = false, Idempotent = false)]
    [Description("Remove one room and write the edited project to a new file.")]
    public static string LayoutRemove(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Room name to remove.")] string room,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_remove");
        Project before = ReadProject(path);
        ProjectRoom was = LayoutEditor.Find(before, room);
        Project after = Edit(before, project => LayoutEditor.Remove(project, room), $"removed {room}");

        return SaveProject(after, target, $"{room} removed from ({was.X}, {was.Z})", "layout_remove");
    }

    [McpServerTool(Name = "layout_save", ReadOnly = false, Idempotent = false)]
    [Description("Set or clear the save room flag on one room.")]
    public static string LayoutSave(
        [Description("The .json project or .cvr layout to start from.")] string path,
        [Description("Room name.")] string room,
        [Description("True for a save room, false for a normal one.")] bool save,
        [Description("Where to write the edited .json project.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "layout_save");
        Project before = ReadProject(path);
        Project after = Edit(before, project => LayoutEditor.SetSave(project, room, save), save ? $"made {room} a save room" : $"cleared the save flag on {room}");

        return SaveProject(after, target, $"{room} save flag {(save ? "set" : "cleared")}", "layout_save");
    }

    [McpServerTool(Name = "layout_diff", ReadOnly = true, Idempotent = true)]
    [Description("Compare two layouts and list the rooms added, removed, moved and changed, before then after.")]
    public static string CompareLayouts(
        [Description("The layout before the change.")] string before,
        [Description("The layout after the change.")] string after)
    {
        Project first = ReadProject(before);
        Project second = ReadProject(after);
        LayoutDiffResult diff = LayoutDiff.Compare(first, second);

        return Text(new
        {
            before = Full(before),
            after = Full(after),
            beforeRooms = first.RoomCount,
            afterRooms = second.RoomCount,
            total = diff.Total,
            added = diff.Added,
            removed = diff.Removed,
            moved = diff.Moved,
            changed = diff.Changed,
            changes = diff.Changes.Select(change => new
            {
                kind = change.Kind.ToString().ToLowerInvariant(),
                room = change.Room,
                fromX = change.FromX,
                fromZ = change.FromZ,
                toX = change.ToX,
                toZ = change.ToZ,
                fields = change.Fields,
                text = change.Describe(),
            }),
        });
    }

    [McpServerTool(Name = "index_build", ReadOnly = true, Idempotent = true)]
    [Description("Read a game folder and say what is in it: build stamp, packages, rooms, areas, data tables, structs and music. Reads file names only.")]
    public static string IndexBuild(
        [Description("The game folder, the one with Content, Config and Maps.")] string game,
        [Description("Build the index again instead of using the cache. Default false.")] bool refresh = false)
    {
        CachedIndex content = BuildIndex(game, refresh);

        return Text(new
        {
            game = content.Index.GameFolder,
            buildStamp = content.Index.BuildStamp,
            engine = content.Index.EngineVersion,
            packages = content.Index.PackageCount,
            rooms = content.Index.Rooms.Count,
            areas = content.Index.Areas.ToDictionary(area => area.Code, area => area.Rooms),
            dataTables = content.Index.DataTables.Count,
            structs = content.Index.Structs.Count,
            music = content.Index.Music.Count,
            unusedPackages = content.Index.UnusedPackages,
            cached = content.FromCache,
            milliseconds = (long)content.Elapsed.TotalMilliseconds,
        });
    }

    [McpServerTool(Name = "areas", ReadOnly = true, Idempotent = true)]
    [Description("The 14 area codes with their name and colour, and whether the shipped game has rooms for them.")]
    public static string Areas()
    {
        return Text(ToolData.Registry.Areas.Select(area => new
        {
            code = area.Code,
            hex = area.Hex,
            shipped = area.InShippedGame,
            shippedRooms = area.ShippedRooms,
        }));
    }

    /// <summary>The four sides, read from the words a person or an agent writes.</summary>
    private static class Sides
    {
        public static Direction Of(string text) => text.Trim().ToLowerInvariant() switch
        {
            "left" => Direction.Left,
            "right" => Direction.Right,
            "up" => Direction.Up,
            "down" => Direction.Down,
            _ => throw new McpException($"'{text}' is not a side; write left, right, up or down."),
        };
    }

    private static Project Edit(Project before, Func<Project, Project> change, string label)
    {
        ArgumentNullException.ThrowIfNull(change);

        try
        {
            return change(before);
        }
        catch (LayoutEditException error)
        {
            throw new McpException($"{label} failed: {error.Message}");
        }
    }

    private static string SaveProject(Project project, string output, string change, string tool)
    {
        ValidationReport report = Validate(project);

        Remember(project, output);
        WriteText(output, "the project");

        ProjectJson.Write(project, output);

        byte[] written = File.ReadAllBytes(output);
        WriteGuard.Record(tool, output, written.Length, FileBackup.HashBytes(written));

        return Text(new
        {
            output = Full(output),
            audit = WriteGuard.LogName,
            change,
            rooms = project.RoomCount,
            saveRooms = project.SaveRoomCount,
            errors = report.ErrorCount,
            warnings = report.WarningCount,
            findings = report.Findings.Select(finding => new { code = finding.Code, level = finding.LevelName, room = finding.RoomName, message = finding.Message }),
        });
    }

    private static string WriteLayout(Project project, ValidationReport report, string output, bool force)
    {
        if (report.HasErrors && !force)
        {
            throw new McpException($"the layout has {report.ErrorCount} error(s); call again with force true to write it anyway.");
        }

        string target = Full(output);

        if (!target.EndsWith(".cvr", StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException("the output must end in .cvr.");
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);

        BackupRecord? backup = FileBackup.Create(target);

        CvrLayoutWriter.Write(ProjectConverter.ToLayout(project), target);

        byte[] written = File.ReadAllBytes(target);
        WriteGuard.Record("layout_import", target, written.Length, FileBackup.HashBytes(written));

        return Text(new
        {
            path = target,
            bytes = written.Length,
            sha256 = FileBackup.HashBytes(written),
            audit = WriteGuard.LogName,
            backup = backup is null ? null : new { path = backup.Path, sha256 = backup.Sha256 },
            errors = report.ErrorCount,
            warnings = report.WarningCount,
        });
    }

    private static ValidationReport Validate(Project project) =>
        LayoutValidator.Validate(ValidationInput.FromProject(project), ToolData.Registry, ToolData.Pool);

    private static Project ReadProject(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new McpException("a file path is needed.");

        if (!File.Exists(path)) throw new McpException($"no file at '{Full(path)}'.");

        try
        {
            return string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
                ? ProjectJson.Read(path, ToolData.Registry)
                : ProjectConverter.FromLayout(ReadLayout(path), ToolData.Registry, ToolData.Pool).Project;
        }
        catch (ProjectFormatException error)
        {
            throw new McpException(error.Message);
        }
        catch (LayoutFormatException error)
        {
            throw new McpException(error.Message);
        }
    }

    private static Layout ReadLayout(string path)
    {
        if (!File.Exists(path)) throw new McpException($"no file at '{Full(path)}'.");

        try
        {
            return CvrLayoutReader.Read(path);
        }
        catch (LayoutFormatException error)
        {
            throw new McpException(error.Message);
        }
    }

    private static CachedIndex BuildIndex(string game, bool refresh)
    {
        try
        {
            CachedIndex content = ContentIndexCache.LoadOrBuild(Full(game), refresh);

            ToolData.LastIndex = new
            {
                game = content.Index.GameFolder,
                buildStamp = content.Index.BuildStamp,
                packages = content.Index.PackageCount,
                rooms = content.Index.Rooms.Count,
            };

            return content;
        }
        catch (DirectoryNotFoundException error)
        {
            throw new McpException(error.Message);
        }
        catch (IOException error)
        {
            throw new McpException($"cannot read the game folder: {error.Message}");
        }
    }

    private static Project Remember(Project project, string path)
    {
        ToolData.LastLayout = Full(path);
        ToolData.LastRooms = project.Rooms.Select(room => new
        {
            name = room.Name.Text,
            area = room.Name.Area,
            x = room.X,
            z = room.Z,
            save = room.Save,
            details = room.Details is not null,
        }).ToArray();

        return project;
    }

    private static void WriteText(string path, string what)
    {
        string? folder = System.IO.Path.GetDirectoryName(Full(path));

        if (folder is null) throw new McpException($"'{path}' is not a file path.");

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (IOException error)
        {
            throw new McpException($"cannot make the folder for {what}: {error.Message}");
        }
    }

    private static string Kind(string path) =>
        string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ? "project" : "layout";

    private static string Full(string path) => System.IO.Path.GetFullPath(path);

    private static string Text(object value) => JsonSerializer.Serialize(value, Json);
}
