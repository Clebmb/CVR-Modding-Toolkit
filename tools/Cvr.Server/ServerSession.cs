using System.Diagnostics;
using Cvr.Core.Authoring;
using Cvr.Core.Content;
using Cvr.Core.Drops;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Install;
using Cvr.Core.Art;
using Cvr.Core.Rooms;
using Cvr.Core.Seeding;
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
/// <remarks>
/// Two files outlive the process, both under the toolkit's own folder: the
/// workspace file, which carries the session across a restart, and one saved
/// import per layout, so reopening a map does not convert it again.
/// </remarks>
public sealed partial class ServerSession
{
    private readonly AreaRegistry _registry;
    private readonly RoomPool _pool;
    private readonly string? _cacheFolder;
    private readonly WorkspaceStore? _workspace;
    private readonly ImportCache? _imports;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly RoomArtCache _art = new();

    private LayoutHistory? _history;
    private Project? _baseline;
    private ImportState? _import;
    private string? _seed;
    private string? _seedLayout;
    private string? _workspaceError;
    private bool _restoring;
    private bool _restored;
    private readonly string _state;

    public ServerSession(AreaRegistry registry, RoomPool pool, string? cacheFolder = null, string? stateFolder = null)
    {
        _registry = registry;
        _pool = pool;
        _cacheFolder = cacheFolder;

        string state = stateFolder ?? cacheFolder ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CvrModdingToolkit");

        _state = state;

        _workspace = new WorkspaceStore(System.IO.Path.Combine(state, "workspace.json"));
        _imports = new ImportCache(System.IO.Path.Combine(state, "imports"));

        Restore();
    }

    public string? GameFolder { get; private set; }

    public CachedIndex? Content { get; private set; }

    public string? LayoutName { get; private set; }

    public string? LayoutPath { get; private set; }

    /// <summary>The open layout as it stands now, edits included.</summary>
    public Project? Project => _history?.Current;

    /// <summary>True when the open layout differs from the file it came from.</summary>
    public bool Dirty => _history is not null && !ReferenceEquals(_history.Current, _baseline);

    /// <summary>Where the toolkit keeps the workspace file and the saved imports.</summary>
    public string? WorkspacePath => _workspace?.Path;

    /// <summary>The seed text of the open layout, when the project carries one.</summary>
    public string? Seed => Project?.Seed ?? _seed;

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
            _import = null;
            LayoutName = null;
            LayoutPath = null;
            _seed = null;
            _seedLayout = null;
            _art.Clear();
            PersistLocked();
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

    /// <summary>Open one layout. A saved import is used when it still matches the source.</summary>
    public object Open(string name) => Open(name, reimport: false);

    /// <summary>Read the open layout again and save a fresh import, on an explicit request.</summary>
    public object Reimport()
    {
        string name;

        lock (_gate)
        {
            name = LayoutName ?? throw new SessionException("no_layout", "open a layout first.");
        }

        return Open(name, reimport: true);
    }

    private object Open(string name, bool reimport)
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

        string folder = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        var watch = Stopwatch.StartNew();
        byte[] bytes = File.ReadAllBytes(path);
        string sha = ImportCache.Hash(bytes);
        string version = Toolkit.Version();
        CachedImport? cached = reimport ? null : _imports?.Read(folder, name);
        ImportState import;
        Project project;

        bool trusted = cached is not null
            && cached.Record.SourceSha256 == sha
            && cached.Record.SourceBytes == bytes.Length
            && cached.Record.ToolkitVersion == version;

        // Take the cheaper side, which the rule decides from the size and the times
        // measured at import.
        (bool useCopy, string why) = ImportChoice.Choose(bytes.Length, cached?.Record.ReadMilliseconds ?? 0, cached?.Record.CopyMilliseconds ?? 0);

        if (trusted && useCopy)
        {
            project = ImportCache.ReadProject(cached!, _registry);
            watch.Stop();

            import = new ImportState(true, false, null, cached!.Record, cached.Path, cached.Bytes, (int)watch.ElapsedMilliseconds, "copy", why);
        }
        else
        {
            string? stale = trusted || cached is null
                ? null
                : cached.Record.SourceSha256 != sha || cached.Record.SourceBytes != bytes.Length
                    ? "the source file changed since the import"
                    : $"the toolkit changed from {cached.Record.ToolkitVersion} to {version}";

            Layout layout = CvrLayoutReader.Read(path);
            ConversionReport conversion = ProjectConverter.FromLayout(layout, _registry, _pool);

            if (!conversion.CanWrite)
            {
                throw new SessionException("layout_unreadable", $"'{name}' has rooms this build cannot place.");
            }

            project = conversion.Project;
            watch.Stop();

            int readMs = (int)watch.ElapsedMilliseconds;
            string projectJson = ProjectJson.Write(project);
            string cachePath = _imports?.PathFor(folder, name) ?? string.Empty;
            long cacheBytes = 0;
            int copyMs = 0;

            try
            {
                if (_imports is not null)
                {
                    // Measure the copy once, so later opens can choose the cheaper side.
                    var copyWatch = Stopwatch.StartNew();
                    _ = ProjectJson.ReadText(projectJson, _registry, "probe");
                    copyWatch.Stop();
                    copyMs = (int)copyWatch.ElapsedMilliseconds;

                    var record = new ImportRecord(path, bytes.Length, sha, version, DateTimeOffset.UtcNow.ToString("o"), readMs, readMs, copyMs);

                    _imports.Write(folder, name, record, projectJson);
                    cacheBytes = File.Exists(cachePath) ? new FileInfo(cachePath).Length : 0;
                }
            }
            catch (IOException error)
            {
                _workspaceError = $"the import could not be saved: {error.Message}";
            }

            var stamp = new ImportRecord(path, bytes.Length, sha, version, DateTimeOffset.UtcNow.ToString("o"), readMs, readMs, copyMs);
            // Say why this open read the file, using the numbers the decision used.
            string reason = trusted
                ? $"the copy is slower here ({cached!.Record.CopyMilliseconds} ms against {cached.Record.ReadMilliseconds} ms), so the file was read"
                : copyMs > 0
                    ? $"first read of this layout took {readMs} ms; the saved copy takes {copyMs} ms"
                    : "there was no usable copy yet, so the file was read";

            import = new ImportState(false, stale is not null, stale, stamp, cachePath, cacheBytes, readMs, "file", reason);
        }

        lock (_gate)
        {
            string? seed = string.Equals(_seedLayout, name, StringComparison.OrdinalIgnoreCase) ? _seed : null;

            if (seed is not null && project.Seed is null)
            {
                project = WithSeed(project, seed);
            }

            LayoutName = name;
            LayoutPath = path;
            _history = new LayoutHistory(project);
            _baseline = _history.Current;
            _import = import;
            PersistLocked();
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

    public object Add(string area, int x, int z, int? width = null, int? height = null, string[]? doors = null) =>
        Edit($"added a {area} room at ({x}, {z})", project =>
        {
            RoomSpec? spec = Spec(width, height, doors);

            return spec is null
                ? LayoutEditor.Add(project, area, x, z, _registry, _pool)
                : NewMap.Add(project, area, x, z, spec, _registry, _pool);
        });

    /// <summary>
    /// A layout from nothing: no rooms, a file name, and the name rule that keeps a
    /// shipped layout safe.
    /// </summary>
    public object NewLayout(string? name)
    {
        lock (_gate)
        {
            string cleaned = NewMap.CheckFileName(name ?? string.Empty);

            if (GameFolder is not null)
            {
                NewMap.RefuseExisting(cleaned, MapsFolder());
            }

            Project project = NewMap.Create(cleaned);

            _history = new LayoutHistory(project);
            _baseline = null;
            _import = null;
            _seed = null;
            _seedLayout = null;
            LayoutName = cleaned;
            LayoutPath = null;

            PersistLocked();

            return State();
        }
    }

    /// <summary>Put a room beside another one and pair their doors in one step.</summary>
    public object Pair(string? room, string? side, string? area, int? width, int? height, string[]? doors) =>
        Edit($"paired a {area} room beside {room}", project =>
        {
            if (string.IsNullOrWhiteSpace(room)) throw new SessionException("bad_edit", "name the room to pair from.");
            if (string.IsNullOrWhiteSpace(area)) throw new SessionException("bad_edit", "name the area of the new room.");

            return NewMap.Pair(project, room, Side(side), area, Spec(width, height, doors), _registry, _pool);
        });

    /// <summary>The size and doors a request entered, or null when it entered none.</summary>
    private static RoomSpec? Spec(int? width, int? height, string[]? doors)
    {
        if (width is null && height is null && (doors is null || doors.Length == 0)) return null;

        var list = new List<Door>();

        foreach (string text in doors ?? Array.Empty<string>())
        {
            list.Add(Door(text));
        }

        return RoomSpec.With(width ?? 1, height ?? 1, list.ToArray());
    }

    private static Door Door(string text)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);

        if (colon <= 0)
        {
            throw new SessionException("bad_edit", $"'{text}' is not a door; write it as side:x,z, for example left:0,0.");
        }

        string[] cell = text[(colon + 1)..].Split(',');

        if (cell.Length != 2
            || !int.TryParse(cell[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(cell[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int z))
        {
            throw new SessionException("bad_edit", $"'{text}' is not a door; write it as side:x,z, for example left:0,0.");
        }

        return new Door(x, z, Side(text[..colon]));
    }

    private static Direction Side(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "left" => Direction.Left,
        "right" => Direction.Right,
        "up" => Direction.Up,
        "down" => Direction.Down,
        null or "" => Direction.Right,
        _ => throw new SessionException("bad_edit", $"'{text}' is not a side; write left, right, up or down."),
    };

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

            PersistLocked();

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

            PersistLocked();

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

                PersistLocked();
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

    /// <summary>
    /// Write the open layout and put it in the game's <c>Maps</c> folder under the
    /// name the page gives. A file that was there is kept as <c>.bak</c>, and the
    /// report lists every file the install added, replaced or kept.
    /// </summary>
    public async Task<object> InstallAsync(string? fileName, bool force)
    {
        string folder;
        string? layoutName;

        lock (_gate)
        {
            folder = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
            layoutName = LayoutName;
        }

        GameFolderCheck game = GameInstall.CheckGameFolder(folder);

        if (!game.IsGame)
        {
            throw new SessionException("not_a_game_folder", game.Why);
        }

        Project project;

        lock (_gate)
        {
            project = Project ?? throw new SessionException("no_layout", "open a layout first.");
        }

        string name;

        try
        {
            name = GameInstall.CheckName(string.IsNullOrWhiteSpace(fileName) ? layoutName ?? "MAP_000.cvr" : fileName);
        }
        catch (ArgumentException error)
        {
            throw new SessionException("bad_install_name", error.Message);
        }

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(project), _registry, _pool, Content?.Index);

        if (report.HasErrors && !force)
        {
            throw new SessionException("layout_has_errors", $"the layout has {report.ErrorCount} error(s); tick force to install it anyway.");
        }

        byte[] bytes = CvrLayoutWriter.Write(ProjectConverter.ToLayout(project));

        await _writeGate.WaitAsync();

        try
        {
            InstallReport install = GameInstall.Install(folder, bytes, name, project.RoomCount);

            return new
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
                changes = install.Changes.Select(change => new { path = change.Path, action = change.Action, bytes = change.Bytes, sha256 = change.Sha256 }),
                mapsFiles = install.Maps.Select(file => new { name = file.Name, bytes = file.Bytes, writtenAt = file.WrittenAt }),
            };
        }
        catch (IOException error)
        {
            throw new SessionException("install_failed", error.Message, 500);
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
                workspace = WorkspaceState(),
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

    /// <summary>The workspace file: where it is, how big, when it was written, and any problem.</summary>
    public object? WorkspaceState()
    {
        if (_workspace is null) return null;

        WorkspaceFile? file = _workspace.Load();

        return new WorkspaceInfo(
            _workspace.Path,
            _workspace.Bytes,
            file?.SavedAt,
            _workspaceError,
            _restored);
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

            PersistLocked();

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
            seed = Seed,
            import = Import(),
            rooms = project.RoomCount,
            saveRooms = project.SaveRoomCount,
            areas = project.Areas.Select(area => new { code = area.Area, rooms = area.Rooms, hex = _registry.Find(area.Area)?.Hex ?? "#7a7a8a" }).ToArray(),
            roomList = rooms,
            findings = findings.Select(Describe).ToArray(),
        };
    }

    /// <summary>The import stamp of the open layout, or null when there is none to show.</summary>
    private ImportState? Import()
    {
        if (_import is not null) return _import;
        if (_imports is null || GameFolder is null || LayoutName is null || LayoutPath is null) return null;

        CachedImport? cached = _imports.Read(GameFolder, LayoutName);

        if (cached is null) return null;

        string? stale = null;

        try
        {
            byte[] bytes = File.ReadAllBytes(LayoutPath);
            string sha = ImportCache.Hash(bytes);

            if (cached.Record.SourceSha256 != sha || cached.Record.SourceBytes != bytes.Length)
            {
                stale = "the source file changed since the import";
            }
            else if (cached.Record.ToolkitVersion != Toolkit.Version())
            {
                stale = $"the toolkit changed from {cached.Record.ToolkitVersion} to {Toolkit.Version()}";
            }
        }
        catch (IOException error)
        {
            stale = $"the source file cannot be read: {error.Message}";
        }

        return _import = new ImportState(false, stale is not null, stale, cached.Record, cached.Path, cached.Bytes, 0);
    }

    private static object Describe(Finding finding) => new
    {
        code = finding.Code,
        level = finding.LevelName,
        room = finding.RoomName,
        offset = finding.Offset,
        message = finding.Message,
    };

    /// <summary>
    /// The actors and art of the rooms the page draws. A room is read the first
    /// time it is asked for and kept, so panning costs one request, not one read
    /// per room per frame. A room without a package is reported, not thrown.
    /// </summary>
    public object RoomArt(string[]? rooms)
    {
        string folder = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");

        string[] names = (rooms ?? Array.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();

        if (names.Length == 0)
        {
            throw new SessionException("no_rooms", "name at least one room.");
        }

        var watch = Stopwatch.StartNew();
        var results = new List<object>();

        foreach (string name in names)
        {
            try
            {
                RoomArtEntry entry = _art.Get(name, folder);

                results.Add(new
                {
                    room = name,
                    path = entry.Report.Path,
                    milliseconds = entry.Report.Milliseconds,
                    cached = entry.Cached,
                    actors = entry.Report.Actors,
                    layers = entry.Report.Layers,
                    sprites = entry.Report.Sprites,
                    error = (string?)null,
                });
            }
            catch (FileNotFoundException error)
            {
                results.Add(new { room = name, path = error.FileName ?? string.Empty, milliseconds = 0, cached = false, actors = Array.Empty<RoomActor>(), layers = Array.Empty<RoomArtLayer>(), sprites = Array.Empty<ActorSprite>(), error = error.Message });
            }
            catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException)
            {
                results.Add(new { room = name, path = string.Empty, milliseconds = 0, cached = false, actors = Array.Empty<RoomActor>(), layers = Array.Empty<RoomArtLayer>(), sprites = Array.Empty<ActorSprite>(), error = error.Message });
            }
        }

        watch.Stop();

        return new { rooms = results, cache = _art.State(), milliseconds = (int)watch.ElapsedMilliseconds };
    }

    /// <summary>List every actor in one room map, with its class and place.</summary>
    public object RoomActors(string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        string path = RoomPackage.PathOf(GameFolder ?? throw new SessionException("no_game", "connect a game folder first."), room);

        try
        {
            RoomActorReport report = RoomPackage.Read(room, path);

            return new
            {
                room = report.Room,
                path = report.Path,
                bytes = report.Bytes,
                actors = report.Actors,
                kinds = report.Kinds.Select(kind => new { kind = kind.Kind, count = kind.Count }),
                milliseconds = report.Milliseconds,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (ArgumentException error)
        {
            throw new SessionException("bad_room_name", error.Message);
        }
    }

    /// <summary>
    /// Every property of one actor, with the name the game has for it and a plain
    /// label beside it. A value this build may write is marked editable.
    /// </summary>
    public object RoomProperties(string room, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        string path = RoomPackage.PathOf(GameFolder ?? throw new SessionException("no_game", "connect a game folder first."), room);

        try
        {
            return ActorProperties.Read(room, path, actor);
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (RoomEditException error)
        {
            throw new SessionException("bad_actor", error.Message);
        }
        catch (ArgumentException error)
        {
            throw new SessionException("bad_room_name", error.Message);
        }
    }

    /// <summary>
    /// Put a copy of an actor at a place: in its own room, or in another room that
    /// already holds one of the same class to copy.
    /// </summary>
    public object RoomPlace(string room, string actor, string? target, double x, double y, double z, double? pitch, double? yaw, double? roll, string? output)
    {
        string where = string.IsNullOrWhiteSpace(target) ? room : target!;
        var place = new ActorPlace(x, y, z, pitch ?? 0, yaw ?? 0, roll ?? 0);
        string template = actor;

        if (!string.Equals(where, room, StringComparison.OrdinalIgnoreCase))
        {
            // Another room can only copy a class it already holds, because a new
            // class import is not something this build writes.
            string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
            RoomActor source = RoomPackage.Read(room, RoomPackage.PathOf(game, room)).Actors
                .FirstOrDefault(item => item.Name == actor)
                ?? throw new SessionException("bad_actor", $"no actor named '{actor}' in {room}");

            RoomActor? match = RoomPackage.Read(where, RoomPackage.PathOf(game, where)).Actors
                .FirstOrDefault(item => string.Equals(item.Kind, source.Kind, StringComparison.Ordinal));

            if (match is null)
            {
                throw new SessionException("no_template", $"{where} holds no {source.Kind} to copy, and this build does not make a new class in a package. Place it in a room that already holds one.");
            }

            template = match.Name;
        }

        return RoomEdit(where, template, output, "place", (path, targetPath) => RoomEditor.Place(where, path, template, place, targetPath));
    }

    /// <summary>The game's drop tables, one report per table. A missing table is named, not thrown.</summary>
    public object Drops()
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        var watch = Stopwatch.StartNew();
        var tables = new List<object>();

        foreach ((string key, string _, string title) in DropTables.Known)
        {
            try
            {
                tables.Add(DropTables.Read(game, key));
            }
            catch (DropException error)
            {
                tables.Add(new { table = key, title, error = error.Message, rows = Array.Empty<object>() });
            }
        }

        watch.Stop();

        return new { game, tables, milliseconds = (int)watch.ElapsedMilliseconds };
    }

    /// <summary>Set one value of one drop row, in a copy of the table.</summary>
    public object DropSet(string table, string row, string field, string value, string? output, bool dryRun = false)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        string target = output ?? (dryRun
            ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cvr-drop-{Guid.NewGuid().ToString("n")[..8]}.uasset")
            : DropPath(table));

        try
        {
            return DropTables.Set(game, table, row, field, value, target, dryRun);
        }
        catch (DropException error)
        {
            throw new SessionException("bad_drop", error.Message);
        }
    }

    /// <summary>Where a drop table copy goes: beside the workspace, never in the game folder.</summary>
    private string DropPath(string table)
    {
        string? workspace = WorkspacePath;
        string folder = (workspace is null ? null : System.IO.Path.GetDirectoryName(workspace)) ?? System.IO.Path.GetTempPath();

        return System.IO.Path.Combine(folder, "drops", table + ".uasset");
    }

    /// <summary>Set one property of one actor in a copy of the room package.</summary>
    public object RoomProperty(string room, string actor, string owner, string name, string? part, string value, string? output) =>
        RoomEdit(room, actor, output, "set", (path, target) =>
            RoomEditor.SetProperty(room, path, actor, owner, name, part ?? string.Empty, value, target));

    /// <summary>
    /// Move one actor inside a copy of the room package, and turn it when a rotation
    /// is given. The game's own package is not touched.
    /// </summary>
    public object RoomMove(string room, string actor, double x, double y, double z, double? pitch, double? yaw, double? roll, string? output)
    {
        bool turn = pitch is not null || yaw is not null || roll is not null;
        var place = new ActorPlace(x, y, z, pitch ?? 0, yaw ?? 0, roll ?? 0);

        return RoomEdit(room, actor, output, "move", (path, target) => RoomEditor.Move(room, path, actor, place, target, turn));
    }

    /// <summary>Copy one actor and its parts, moved by an offset, into a copy of the room package.</summary>
    public object RoomDuplicate(string room, string actor, double dx, double dy, double dz, string? output) =>
        RoomEdit(room, actor, output, "duplicate", (path, target) => RoomEditor.Duplicate(room, path, actor, dx, dy, dz, target));

    /// <summary>Delete one actor from a copy of the room package.</summary>
    public object RoomDelete(string room, string actor, string? output) =>
        RoomEdit(room, actor, output, "delete", (path, target) => RoomEditor.Delete(room, path, actor, target));

    /// <summary>Put the edited copy of one room package in the game folder, keeping what was there as .bak.</summary>
    public object RoomInstall(string room, string? path)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        string file = path ?? EditPath(room);

        try
        {
            return RoomEditor.Install(room, game, file);
        }
        catch (RoomEditException error)
        {
            throw new SessionException("bad_room_edit", error.Message);
        }
    }

    private object RoomEdit(string room, string actor, string? output, string kind, Func<string, string, RoomEditResult> edit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        string path = RoomPackage.PathOf(game, room);
        string target = output ?? EditPath(room);

        try
        {
            RoomEditor.RefuseGameWrite(game, target);
            RoomEditResult result = edit(path, target);

            return new
            {
                kind,
                room = result.Room,
                actor = result.Actor,
                change = result.Summary,
                output = result.Output,
                backup = result.Backup,
                bytesBefore = result.BytesBefore,
                bytesAfter = result.BytesAfter,
                changedBytes = result.ChangedBytes,
                changes = result.Changes,
                sha256Before = result.Sha256Before,
                sha256After = result.Sha256After,
                actors = result.ActorsAfter,
                added = result.Added,
                removed = result.Removed,
                changed = result.Changed,
                checks = new { actorsMatch = result.ActorsMatch, othersUnchanged = result.OthersUnchanged, parses = result.Parses },
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (ArgumentException error)
        {
            throw new SessionException("bad_room_name", error.Message);
        }
        catch (RoomEditException error)
        {
            throw new SessionException("bad_room_edit", error.Message);
        }
    }

    /// <summary>Where an edit writes its copy: beside the workspace file, never in the game folder.</summary>
    private string EditPath(string room)
    {
        string? workspace = WorkspacePath;
        string folder = (workspace is null ? null : System.IO.Path.GetDirectoryName(workspace)) ?? System.IO.Path.GetTempPath();

        return System.IO.Path.Combine(folder, "edits", room + ".umap");
    }

    /// <summary>
    /// The layout a seed text picks from this game's Maps folder, the seed number
    /// and the pool, in the order the folder reader gave it.
    /// </summary>
    public object SeedFor(string text)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");

        return PickFor(text ?? string.Empty, game);
    }

    /// <summary>Compare what a save names with what the seed picks. No name means no answer, never a guess.</summary>
    public object SeedFromSave(string text, string? savePath)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");

        if (string.IsNullOrWhiteSpace(savePath))
        {
            throw new SessionException("no_save", "name the save file, for example Data0.sav.");
        }

        SeedPick pick = PickFor(text ?? string.Empty, game);

        try
        {
            SaveName found = SaveNames.Find(savePath, pick.Pool);

            return new
            {
                pick,
                save = found,
                matches = found.Name is null ? (bool?)null : found.Name == pick.File,
                answer = found.Name is null
                    ? "the save did not name a layout the toolkit can read, so nothing is compared"
                    : found.Name == pick.File
                        ? $"the seed picks the same file as the save ({found.Name})"
                        : $"the seed picks {pick.File}, but the save holds {found.Name}, so they differ",
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("no_save_file", error.Message, 404);
        }
    }

    /// <summary>Open the layout the seed picks, but only when it is in the pool.</summary>
    public object SeedOpen(string text)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        SeedPick pick = PickFor(text ?? string.Empty, game);

        if (!pick.Pool.Contains(pick.File, StringComparer.Ordinal))
        {
            throw new SessionException("not_in_pool", $"'{pick.File}' is not in the Maps folder any more, so there is nothing to open");
        }

        Open(pick.File);

        return new { pick, state = State() };
    }

    private static SeedPick PickFor(string text, string game)
    {
        try
        {
            return SeedPicks.Pick(text, System.IO.Path.Combine(game, "Maps"));
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidOperationException)
        {
            throw new SessionException("seed_unavailable", error.Message);
        }
    }

    /// <summary>Write one room map out again and say whether every byte survived.</summary>
    public object RoomCheck(string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        string path = RoomPackage.PathOf(GameFolder ?? throw new SessionException("no_game", "connect a game folder first."), room);
        string copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-room-check", room + ".umap");

        try
        {
            WriteCheck check = RoomPackage.Check(room, path, copy);

            return new
            {
                room,
                path = check.Path,
                copy = check.CopyPath,
                bytes = check.Bytes,
                sameBytes = check.SameBytes,
                sameActors = check.SameActors,
                actors = check.Actors,
                readMilliseconds = check.ReadMilliseconds,
                writeMilliseconds = check.WriteMilliseconds,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (ArgumentException error)
        {
            throw new SessionException("bad_room_name", error.Message);
        }
    }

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

    private static Project WithSeed(Project project, string seed) => new(project.Rooms, project.SourceLayout, seed);

    /// <summary>Write the session to the workspace file. Called with the gate held.</summary>
    private void PersistLocked()
    {
        if (_workspace is null || _restoring) return;

        Project? project = _history?.Current;

        try
        {
            _workspace.Save(new WorkspaceFile(
                WorkspaceStore.FormatVersion,
                GameFolder,
                LayoutName,
                Dirty,
                project?.Seed ?? _seed,
                project is null ? null : ProjectJson.Write(project),
                DateTimeOffset.UtcNow.ToString("o")));

            _workspaceError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _workspaceError = $"the workspace file could not be written: {error.Message}";
        }
    }

    /// <summary>Bring back the session the last run left behind, item by item.</summary>
    private void Restore()
    {
        WorkspaceFile? file = _workspace?.Load();

        if (file is null || string.IsNullOrWhiteSpace(file.GameFolder))
        {
            return;
        }

        _restoring = true;

        try
        {
            if (!Directory.Exists(file.GameFolder))
            {
                return;
            }

            Connect(file.GameFolder);

            if (string.IsNullOrWhiteSpace(file.LayoutName))
            {
                return;
            }

            _seed = file.Seed;
            _seedLayout = file.LayoutName;

            if (file.Dirty && !string.IsNullOrWhiteSpace(file.Project))
            {
                Project project = ProjectJson.ReadText(file.Project, _registry, file.LayoutName);

                if (_seed is not null && project.Seed is null)
                {
                    project = WithSeed(project, _seed);
                }

                lock (_gate)
                {
                    LayoutName = file.LayoutName;
                    LayoutPath = System.IO.Path.Combine(MapsFolder(), file.LayoutName);
                    _history = new LayoutHistory(project);
                    _baseline = null;
                }
            }
            else
            {
                Open(file.LayoutName);
            }

            _restored = true;
        }
        catch (Exception error) when (error is SessionException or IOException or ProjectFormatException or LayoutFormatException)
        {
            _workspaceError = $"the last session could not be restored: {error.Message}";
        }
        finally
        {
            _restoring = false;
        }
    }
}
