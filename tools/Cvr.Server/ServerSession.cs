using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;

namespace Cvr.Server;

/// <summary>One map as the page lists it.</summary>
public sealed record MapSummary(string Name, int Rooms, int SaveRooms, long Bytes, int Errors, int Warnings);

/// <summary>An edit the page asked for, refused with a message the page can show.</summary>
public sealed class SessionException : Exception
{
    public SessionException(string code, string message, int status = 400)
        : base(message)
    {
        Code = code;
        Status = status;
    }

    public string Code { get; }

    public int Status { get; }
}

/// <summary>
/// What the server holds between requests: the game folder, its content index,
/// and one open layout with its history. Every change goes through here, so two
/// requests cannot edit the same layout at once.
/// </summary>
public sealed class ServerSession
{
    private readonly AreaRegistry _registry;
    private readonly RoomPool _pool;
    private readonly string? _cacheFolder;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    private LayoutHistory? _history;
    private Project? _baseline;

    public ServerSession(AreaRegistry registry, RoomPool pool, string? cacheFolder = null)
    {
        _registry = registry;
        _pool = pool;
        _cacheFolder = cacheFolder;
    }

    public string? GameFolder { get; private set; }

    public CachedIndex? Content { get; private set; }

    public string? LayoutName { get; private set; }

    public string? LayoutPath { get; private set; }

    /// <summary>The open layout as it stands now, edits included.</summary>
    public Project? Project => _history?.Current;

    /// <summary>True when the open layout differs from the file it came from.</summary>
    public bool Dirty => _history is not null && !ReferenceEquals(_history.Current, _baseline);

    /// <summary>Connect a game folder. The index comes from the cache when it still matches.</summary>
    public object Connect(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        string root = System.IO.Path.GetFullPath(folder);

        if (!Directory.Exists(root))
        {
            throw new SessionException("game_folder_not_found", $"no folder at '{root}'");
        }

        CachedIndex content;

        try
        {
            content = ContentIndexCache.LoadOrBuild(root, cacheFolder: _cacheFolder);
        }
        catch (DirectoryNotFoundException error)
        {
            throw new SessionException("not_a_game_folder", error.Message);
        }
        catch (IOException error)
        {
            throw new SessionException("game_folder_unreadable", $"cannot read the game folder: {error.Message}");
        }

        lock (_gate)
        {
            GameFolder = root;
            Content = content;
            _history = null;
            _baseline = null;
            LayoutName = null;
            LayoutPath = null;
        }

        return State();
    }

    /// <summary>Every layout file in the game folder's Maps folder, read once for its counts.</summary>
    public object Maps()
    {
        string folder = MapsFolder();

        var maps = new List<MapSummary>();

        foreach (string file in Directory.EnumerateFiles(folder, "*.cvr").OrderBy(path => path, StringComparer.Ordinal))
        {
            try
            {
                Layout layout = CvrLayoutReader.Read(file);
                ValidationReport report = LayoutValidator.Validate(ValidationInput.FromLayout(layout, _pool), _registry, _pool, Content?.Index);

                maps.Add(new MapSummary(System.IO.Path.GetFileName(file), layout.RoomCount, layout.SaveRoomCount, layout.ByteLength, report.ErrorCount, report.WarningCount));
            }
            catch (LayoutFormatException)
            {
                maps.Add(new MapSummary(System.IO.Path.GetFileName(file), 0, 0, new FileInfo(file).Length, 0, 0));
            }
        }

        return new { folder, maps };
    }

    /// <summary>Open one layout from the game folder and start a fresh history.</summary>
    public object Open(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name.IndexOfAny(new[] { '/', '\\' }) >= 0 || !name.EndsWith(".cvr", StringComparison.OrdinalIgnoreCase))
        {
            throw new SessionException("bad_layout_name", $"'{name}' is not a layout file name.");
        }

        string path = System.IO.Path.Combine(MapsFolder(), name);

        if (!File.Exists(path))
        {
            throw new SessionException("layout_not_found", $"no layout at '{path}'", 404);
        }

        Layout layout = CvrLayoutReader.Read(path);
        ConversionReport conversion = ProjectConverter.FromLayout(layout, _registry, _pool);

        if (!conversion.CanWrite)
        {
            throw new SessionException("layout_unreadable", $"'{name}' has rooms this build cannot place.");
        }

        lock (_gate)
        {
            LayoutName = name;
            LayoutPath = path;
            _history = new LayoutHistory(conversion.Project);
            _baseline = _history.Current;
        }

        return State();
    }

    /// <summary>
    /// Move a room. A cell that another room already covers is refused here, with
    /// the name of that room, so the page can say why instead of leaving a layout
    /// with two rooms on one cell.
    /// </summary>
    public object Move(string room, int x, int z) => Edit(
        $"moved {room} to ({x}, {z})",
        project => LayoutEditor.Move(project, room, x, z),
        project =>
        {
            ProjectRoom? occupant = LayoutEditor.Occupant(project, room, x, z);

            if (occupant is not null)
            {
                throw new SessionException(
                    "cell_occupied",
                    $"cell ({x}, {z}) is taken by {occupant.Name.Text}; move that room first, or pick a free cell.");
            }
        });

    public object Add(string area, int x, int z) => Edit($"added a {area} room at ({x}, {z})", project => LayoutEditor.Add(project, area, x, z, _registry, _pool));

    public object Duplicate(string room) => Edit($"duplicated {room}", project => LayoutEditor.Duplicate(project, room, _registry, _pool));

    public object Remove(string room) => Edit($"removed {room}", project => LayoutEditor.Remove(project, room));

    public object SetSave(string room, bool save) => Edit(save ? $"made {room} a save room" : $"cleared the save flag on {room}", project => LayoutEditor.SetSave(project, room, save));

    /// <summary>Take the last change back.</summary>
    public object Undo()
    {
        lock (_gate)
        {
            LayoutHistory history = RequireHistory();

            if (history.Undo() is null)
            {
                throw new SessionException("nothing_to_undo", "there is no change to undo.");
            }

            return State();
        }
    }

    /// <summary>Put the last undone change back.</summary>
    public object Redo()
    {
        lock (_gate)
        {
            LayoutHistory history = RequireHistory();

            if (history.Redo() is null)
            {
                throw new SessionException("nothing_to_redo", "there is no change to redo.");
            }

            return State();
        }
    }

    /// <summary>
    /// Compare the open layout with a file on disk, by default the file it came
    /// from. Every room the edit added, removed, moved or changed is listed.
    /// </summary>
    public object Diff(string? path)
    {
        Project project;
        Project other;
        string compared;

        lock (_gate)
        {
            project = Project ?? throw new SessionException("no_layout", "open a layout first.");
            compared = string.IsNullOrWhiteSpace(path) ? LayoutPath ?? string.Empty : System.IO.Path.GetFullPath(path);
        }

        if (string.IsNullOrWhiteSpace(compared))
        {
            throw new SessionException("no_diff_source", "the layout has no file to compare with.");
        }

        try
        {
            other = ReadProject(compared);
        }
        catch (FileNotFoundException)
        {
            throw new SessionException("diff_file_missing", $"no file at '{compared}'", 404);
        }
        catch (LayoutFormatException error)
        {
            throw new SessionException("diff_file_unreadable", error.Message);
        }
        catch (ProjectFormatException error)
        {
            throw new SessionException("diff_file_unreadable", error.Message);
        }

        LayoutDiffResult result = LayoutDiff.Compare(other, project);

        return new
        {
            against = compared,
            total = result.Total,
            added = result.Added,
            removed = result.Removed,
            moved = result.Moved,
            changed = result.Changed,
            changes = result.Changes.Select(change => new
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
        };
    }

    /// <summary>Load the open layout from disk again and drop the edits.</summary>
    public object Revert()
    {
        string name;

        lock (_gate)
        {
            name = LayoutName ?? throw new SessionException("no_layout", "open a layout first.");
        }

        return Open(name);
    }

    /// <summary>
    /// Write the open layout to a path the page names. Nothing goes to the game
    /// folder unless that path is inside it. A file that is there is kept as .bak.
    /// </summary>
    public async Task<object> WriteAsync(string? output, bool force)
    {
        Project project;
        string? source;

        lock (_gate)
        {
            project = Project ?? throw new SessionException("no_layout", "open a layout first.");
            source = LayoutPath;
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            throw new SessionException("no_output", "a write needs the full path of the file to write.");
        }

        string target = System.IO.Path.GetFullPath(output);

        if (!target.EndsWith(".cvr", StringComparison.OrdinalIgnoreCase))
        {
            throw new SessionException("bad_output", "the output must end in .cvr.");
        }

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(project), _registry, _pool, Content?.Index);

        if (report.HasErrors && !force)
        {
            throw new SessionException("layout_has_errors", $"the layout has {report.ErrorCount} error(s); tick force to write it anyway.");
        }

        await _writeGate.WaitAsync();

        try
        {
            string? folder = System.IO.Path.GetDirectoryName(target);

            if (folder is null)
            {
                throw new SessionException("bad_output", $"'{target}' is not a file path.");
            }

            Directory.CreateDirectory(folder);

            BackupRecord? backup = FileBackup.Create(target);

            CvrLayoutWriter.Write(ProjectConverter.ToLayout(project), target);

            byte[] written = File.ReadAllBytes(target);

            lock (_gate)
            {
                if (source is not null && string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
                {
                    _baseline = project;
                }
            }

            return new
            {
                path = target,
                bytes = written.Length,
                sha256 = FileBackup.HashBytes(written),
                backup = backup is null ? null : new { path = backup.Path, sha256 = backup.Sha256 },
                errors = report.ErrorCount,
                warnings = report.WarningCount,
                writtenIntoGameFolder = GameFolder is not null && target.StartsWith(System.IO.Path.Combine(GameFolder, "Maps"), StringComparison.OrdinalIgnoreCase),
            };
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public object State()
    {
        lock (_gate)
        {
            return new
            {
                game = GameFolder,
                index = IndexState(),
                areas = AreasState(),
                history = HistoryState(),
                layout = Project is null ? null : LayoutState(),
            };
        }
    }

    public object Index()
    {
        lock (_gate)
        {
            if (Content is null)
            {
                throw new SessionException("no_game", "connect a game folder first.");
            }

            ContentIndex index = Content.Index;

            List<string> missing = _pool.Rooms
                .Where(room => !index.HasPackageFor(room.Name))
                .Select(room => room.Name.Text)
                .ToList();

            return new
            {
                game = index.GameFolder,
                buildStamp = index.BuildStamp,
                engine = index.EngineVersion,
                packages = index.PackageCount,
                rooms = index.Rooms.Count,
                areas = index.Areas.ToDictionary(area => area.Code, area => area.Rooms),
                dataTables = index.DataTables.Count,
                structs = index.Structs.Count,
                music = index.Music.Count,
                unusedPackages = index.UnusedPackages,
                roomsWithoutPackage = missing,
                cached = Content.FromCache,
                milliseconds = (long)Content.Elapsed.TotalMilliseconds,
            };
        }
    }

    public object? IndexState()
    {
        if (Content is null) return null;

        ContentIndex index = Content.Index;

        return new
        {
            game = index.GameFolder,
            buildStamp = index.BuildStamp,
            engine = index.EngineVersion,
            packages = index.PackageCount,
            rooms = index.Rooms.Count,
            cached = Content.FromCache,
            milliseconds = (long)Content.Elapsed.TotalMilliseconds,
        };
    }

    public object AreasState() => _registry.Areas.Select(area => new
    {
        code = area.Code,
        hex = area.Hex,
        shipped = area.InShippedGame,
        rooms = area.ShippedRooms,
    }).ToArray();

    private object? HistoryState() => _history is null
        ? null
        : new
        {
            canUndo = _history.CanUndo,
            canRedo = _history.CanRedo,
            undoLabel = _history.UndoLabel,
            redoLabel = _history.RedoLabel,
            steps = _history.UndoCount,
            undone = _history.RedoCount,
        };

    private LayoutHistory RequireHistory() => _history ?? throw new SessionException("no_layout", "open a layout first.");

    private object Edit(string label, Func<Project, Project> change, Action<Project>? check = null)
    {
        lock (_gate)
        {
            LayoutHistory history = RequireHistory();

            check?.Invoke(history.Current);

            try
            {
                history.Apply(label, change);
            }
            catch (LayoutEditException error)
            {
                throw new SessionException("bad_edit", error.Message);
            }

            return State();
        }
    }

    private Project ReadProject(string path)
    {
        if (string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectJson.Read(path, _registry);
        }

        Layout layout = CvrLayoutReader.Read(path);

        return ProjectConverter.FromLayout(layout, _registry, _pool).Project;
    }

    private object LayoutState()
    {
        Project project = Project!;
        IReadOnlyList<Finding> findings = LayoutValidator.Validate(ValidationInput.FromProject(project), _registry, _pool, Content?.Index).Findings;
        var byRoom = findings
            .Where(finding => finding.RoomName.Length > 0)
            .GroupBy(finding => finding.RoomName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        var rooms = project.Rooms.Select(room => new
        {
            name = room.Name.Text,
            area = room.Name.Area,
            hex = _registry.Find(room.Name.Area)?.Hex ?? "#7a7a8a",
            x = room.X,
            z = room.Z,
            save = room.Save,
            width = room.Details?.Width ?? 1,
            height = room.Details?.Height ?? 1,
            type = room.Details?.Type.ToString() ?? "Unknown",
            music = room.Details?.Music ?? "None",
            findings = byRoom.TryGetValue(room.Name.Text, out List<Finding>? list)
                ? list.Select(Describe).ToArray()
                : Array.Empty<object>(),
        }).ToArray();

        return new
        {
            name = LayoutName,
            path = LayoutPath,
            suggestedOutput = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-mods", LayoutName ?? "layout.cvr"),
            dirty = Dirty,
            rooms = project.RoomCount,
            saveRooms = project.SaveRoomCount,
            areas = project.Areas.Select(area => new { code = area.Area, rooms = area.Rooms, hex = _registry.Find(area.Area)?.Hex ?? "#7a7a8a" }).ToArray(),
            roomList = rooms,
            findings = findings.Select(Describe).ToArray(),
        };
    }

    private static object Describe(Finding finding) => new
    {
        code = finding.Code,
        level = finding.IsError ? "error" : "warning",
        room = finding.RoomName,
        offset = finding.Offset,
        message = finding.Message,
    };

    private string MapsFolder()
    {
        string? game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        string folder = System.IO.Path.Combine(game, "Maps");

        if (!Directory.Exists(folder))
        {
            throw new SessionException("no_maps_folder", $"no Maps folder in '{game}'", 404);
        }

        return folder;
    }
}
