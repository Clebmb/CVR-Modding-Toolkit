using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Cvr.Core.Art;
using Cvr.Core.Authoring;
using Cvr.Core.Content;
using Cvr.Core.Drops;
using Deployment = Cvr.Core.Deploy;
using Cvr.Core.Locres;
using Cvr.Core.Editor;
using Cvr.Core.Seeding;
using Cvr.Core.Saves;
using Cvr.Core.Tables;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Hooks;
using Cvr.Core.Install;
using Cvr.Core.Library;
using Cvr.Core.Model;
using Cvr.Core.Mods;
using Cvr.Core.Rooms;
using Cvr.Core.Validation;
using Cvr.Server;
using Microsoft.Extensions.Hosting;
using PakFile = Cvr.Core.Deploy.PakFile;
using PakInstall = Cvr.Core.Deploy.PakInstall;
using PakInstallReport = Cvr.Core.Deploy.PakInstallReport;
using PakReport = Cvr.Core.Deploy.PakReport;
using PakSource = Cvr.Core.Deploy.PakSource;
using PakUndoReport = Cvr.Core.Deploy.PakUndoReport;

namespace Cvr.Cli;

internal static class Program
{
    private const string ToolName = "cvr";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static int Main(string[] args)
    {
        if (args.Length == 0) return Usage(2);

        return args[0] switch
        {
            "--version" or "-v" => Version(),
            "--help" or "-h" or "help" => Usage(0),
            "layout" => LayoutCommand(args[1..]),
            "areas" => AreasCommand(args[1..]),
            "index" => IndexCommand(args[1..]),
            "serve" => ServeCommand(args[1..]),
            "mcp" => McpCommand(args[1..]),
            "room" => RoomCommand(args[1..]),            "seed" => SeedCommand(args[1..]),
            "install" => InstallCommand(args[1..]),
            "mod" => ModCommand(args[1..]),
            "paks" => PaksCommand(args[1..]),
            "hook" => HookCommand(args[1..]),
            "content" => ContentCommand(args[1..]),
            "drop" => DropCommand(args[1..]),
            "table" => TableCommand(args[1..]),
            "art" => ArtCommand(args[1..]),
            "text" => TextCommand(args[1..]),
            "music" => MusicCommand(args[1..]),
            "stored" => StoredCommand(args[1..]),
            "mods" => ModsCommand(args[1..]),
            "exe" => ExeCommand(args[1..]),
            "iostore" => IoStoreCommand(args[1..]),
            "save" => SaveCommand(args[1..]),
            "gate" => GateCommand(args[1..]),
            "editor" => EditorCommand(args[1..]),
            _ => Unknown(args[0]),
        };
    }

    private static string DataDirectory => Path.Combine(AppContext.BaseDirectory, "data");

    /// <summary>
    /// The hook host at the command line: what a mod asks for, and what one event
    /// does after every hook has had its turn.
    /// </summary>
    private static int HookCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: hook needs an action: list, test or fire.");
            return Usage(2);
        }

        string action = args[0];
        string? folder = null;
        string? room = "DAC_000";
        string? subject = null;
        string? item = null;
        string? eventText = null;
        double amount = 0;
        bool json = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--subject":
                    if (!TryValue(args, ref index, "--subject", out subject)) return Usage(2);
                    break;
                case "--item":
                    if (!TryValue(args, ref index, "--item", out item)) return Usage(2);
                    break;
                case "--event":
                    if (!TryValue(args, ref index, "--event", out eventText)) return Usage(2);
                    break;
                case "--amount":
                    if (!TryValue(args, ref index, "--amount", out string? number)
                        || !double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out amount))
                    {
                        Console.Error.WriteLine($"{ToolName}: --amount needs a number, for example 10.");
                        return Usage(2);
                    }

                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (folder is null)
                    {
                        folder = args[index];
                        break;
                    }

                    Console.Error.WriteLine($"{ToolName}: unexpected hook argument '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (folder is null)
        {
            Console.Error.WriteLine($"{ToolName}: hook {action} needs a mod folder.");
            return Usage(2);
        }

        HookHost host;

        try
        {
            host = HookHost.Load(folder);
        }
        catch (HookException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        using (host)
        {
            return action switch
            {
                "list" => HookList(host, folder, json),
                "test" => HookTest(host, folder, json),
                "fire" => HookFire(host, eventText, room, subject, item, amount, json),
                _ => UnknownHookAction(action),
            };
        }
    }

    private static int UnknownHookAction(string action)
    {
        Console.Error.WriteLine($"{ToolName}: unknown hook action '{action}'. Use list, test or fire.");
        return 2;
    }

    private static int HookList(HookHost host, string folder, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { folder = Path.GetFullPath(folder), handlers = host.Handlers, mods = host.Mods }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"folder     : {Path.GetFullPath(folder)}");
        Console.WriteLine($"mods       : {host.Mods.Count}");
        Console.WriteLine($"handlers   : {host.Handlers}");

        foreach (LoadedHookMod mod in host.Mods)
        {
            Console.WriteLine($"  {mod.Name} {mod.Version} ({mod.File})");
            Console.WriteLine($"    events   : {string.Join(", ", mod.Events)}");
            Console.WriteLine($"    handlers : {mod.Handlers}");
        }

        return 0;
    }

    private static int HookTest(HookHost host, string folder, bool json)
    {
        IReadOnlyList<HookOutcome> outcomes = host.FireAll();
        int errors = outcomes.Sum(outcome => outcome.Errors.Count);

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { folder = Path.GetFullPath(folder), mods = host.Mods, events = outcomes }, JsonOptions));
            return errors == 0 ? 0 : 1;
        }

        Console.WriteLine($"folder     : {Path.GetFullPath(folder)}");
        Console.WriteLine($"mods       : {host.Mods.Count}, {host.Handlers} handler(s)");

        foreach (HookOutcome outcome in outcomes)
        {
            Console.WriteLine();
            Console.WriteLine($"event      : {GameEvents.Name(outcome.Event)}");
            Console.WriteLine($"call       : {outcome.Room} {outcome.Subject}{(string.IsNullOrEmpty(outcome.Item) ? string.Empty : " " + outcome.Item)}");
            Console.WriteLine($"result     : {(outcome.Allowed ? "allowed" : "stopped")}, {(outcome.Changed ? "changed" : "unchanged")}");

            foreach (string step in outcome.Steps)
            {
                Console.WriteLine($"  hook     : {step}");
            }

            foreach (string error in outcome.Errors)
            {
                Console.WriteLine($"  error    : {error}");
            }
        }

        int changed = outcomes.Count(outcome => outcome.Changed);

        Console.WriteLine();
        Console.WriteLine($"summary    : {outcomes.Count} event(s) fired, {changed} changed, {errors} error(s)");

        return errors == 0 ? 0 : 1;
    }

    private static int HookFire(HookHost host, string? eventText, string? room, string? subject, string? item, double amount, bool json)
    {
        if (!GameEvents.TryParse(eventText, out GameEvent kind))
        {
            Console.Error.WriteLine($"{ToolName}: fire needs --event with one of: {string.Join(", ", GameEvents.All.Select(GameEvents.Name))}.");
            return Usage(2);
        }

        HookOutcome outcome = host.Fire(new HookCall(kind, room ?? string.Empty, subject ?? string.Empty, item ?? string.Empty, amount));

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(outcome, JsonOptions));
            return 0;
        }

        Console.WriteLine($"event      : {GameEvents.Name(outcome.Event)}");
        Console.WriteLine($"room       : {outcome.Room}");
        Console.WriteLine($"subject    : {outcome.Subject}");
        Console.WriteLine($"item       : {(string.IsNullOrEmpty(outcome.Item) ? "none" : outcome.Item)}");
        Console.WriteLine($"amount     : in {amount:0.###} -> out {outcome.Amount:0.###}");
        Console.WriteLine($"allowed    : {(outcome.Allowed ? "yes" : "no")}");

        foreach (string step in outcome.Steps)
        {
            Console.WriteLine($"  hook     : {step}");
        }

        foreach (string error in outcome.Errors)
        {
            Console.WriteLine($"  error    : {error}");
        }

        return 0;
    }

    private static int Version()
    {
        var attribute = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string text = attribute?.InformationalVersion ?? "0.0.0";
        int build = text.IndexOf('+', StringComparison.Ordinal);
        Console.WriteLine($"{ToolName} {(build < 0 ? text : text[..build])}");
        return 0;
    }

    /// <summary>
    /// The MCP server. Without a flag it speaks JSON-RPC on standard input and
    /// output, which is how an agent starts it as a child process. With --http it
    /// listens on 127.0.0.1 at /mcp instead.
    /// </summary>
    private static int McpCommand(string[] args)
    {
        int port = 1748;
        bool http = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--stdio":
                    http = false;
                    break;
                case "--http":
                    http = true;
                    break;
                case "--port":
                    if (!TryValue(args, ref index, "--port", out string? number) || !int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out port))
                    {
                        Console.Error.WriteLine($"{ToolName}: --port needs a number, for example 1748.");
                        return Usage(2);
                    }

                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown mcp option '{args[index]}'.");
                    return Usage(2);
            }
        }

        return http
            ? Cvr.Mcp.McpHost.RunHttpAsync(port).GetAwaiter().GetResult()
            : Cvr.Mcp.McpHost.RunStdioAsync(args).GetAwaiter().GetResult();
    }

    /// <summary>
    /// What the game's randomizer would do with one seed text: the layout file it
    /// would pick from the Maps folder, and the index the one draw gives. With the
    /// <c>save</c> word, it also reads a save and compares the two answers.
    /// </summary>
    private static int SeedCommand(string[] args)
    {
        if (args.Length > 0 && args[0] == "save")
        {
            return SeedSaveCommand(args[1..]);
        }

        string? text = null;
        string? game = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                case "--text":
                    if (!TryValue(args, ref index, "--text", out text)) return Usage(2);
                    break;
                default:
                    if (text is null) text = args[index];
                    break;
            }
        }

        text ??= string.Empty;

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: seed needs --game <folder>, for example C:/Games/CVR/CVR.");
            return Usage(2);
        }

        try
        {
            SeedPick pick = SeedPicks.Pick(text, Path.Combine(Path.GetFullPath(game), "Maps"));

            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(pick, JsonOptions));
            }
            else
            {
                Console.Out.WriteLine($"seed text  : {(text.Length == 0 ? "(empty)" : text)}");
                Console.Out.WriteLine($"seed number: {pick.Seed}");
                Console.Out.WriteLine($"pool       : {pick.Pool.Count} file(s) in {pick.Folder}");

                for (int index = 0; index < pick.Pool.Count; index++)
                {
                    Console.Out.WriteLine($"  {(index == pick.Index ? ">" : " ")} {index}. {pick.Pool[index]}");
                }

                Console.Out.WriteLine($"draw       : index {pick.Index}, so the game would pick {pick.File}");
                Console.Out.WriteLine($"order      : {pick.Note}");
            }

            return 0;
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>Compare what a save says with what the seed would pick.</summary>
    private static int SeedSaveCommand(string[] args)
    {
        string? text = null;
        string? game = null;
        string? save = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--save":
                    if (!TryValue(args, ref index, "--save", out save)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (text is null) text = args[index];
                    break;
            }
        }

        text ??= string.Empty;

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(save))
        {
            Console.Error.WriteLine($"{ToolName}: seed save needs --game <folder> and --save <Data0.sav>.");
            return Usage(2);
        }

        try
        {
            SeedPick pick = SeedPicks.Pick(text, Path.Combine(Path.GetFullPath(game), "Maps"));
            SaveName found = SaveNames.Find(save, pick.Pool);
            string? answer = found.Name is null
                ? null
                : found.Name == pick.File
                    ? "same file"
                    : "a different file";

            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(new { pick, save = found, matches = found.Name is null ? (bool?)null : found.Name == pick.File, answer }, JsonOptions));
            }
            else
            {
                Console.Out.WriteLine($"save       : {found.Message}");
                Console.Out.WriteLine($"seed pick  : {pick.File} (index {pick.Index} of {pick.Pool.Count})");

                if (found.Name is null)
                {
                    Console.Out.WriteLine("compare    : nothing to compare; the save did not name a layout the toolkit can read");
                }
                else if (found.Name == pick.File)
                {
                    Console.Out.WriteLine($"compare    : the seed picks the same file as the save ({found.Name})");
                }
                else
                {
                    Console.Out.WriteLine($"compare    : the seed picks {pick.File}, but the save holds {found.Name}, so they differ");
                }

                Console.Out.WriteLine($"order      : {pick.Note}");
            }

            return 0;
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Room packages, without the editor: list the actors in one room, or write the
    /// package out again and say whether every byte survived. This is the phase 12
    /// bridge spike; it reads, and only ever writes a copy.
    /// </summary>
    private static int RoomCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: room needs a word: actors, check or art.");
            return Usage(2);
        }

        return args[0] switch
        {
            "actors" => RoomActorsCommand(args[1..]),
            "props" => RoomPropsCommand(args[1..]),
            "set" => RoomSetCommand(args[1..]),
            "check" => RoomCheckCommand(args[1..]),
            "art" => RoomArtCommand(args[1..]),
            "move" => RoomEditCommand(args[1..], "move"),
            "place" => RoomPlaceCommand(args[1..]),
            "duplicate" => RoomEditCommand(args[1..], "duplicate"),
            "delete" => RoomEditCommand(args[1..], "delete"),
            "install" => RoomInstallCommand(args[1..]),
            "tiles" => RoomTilesCommand(args[1..]),
            "tile" => RoomTileCommand(args[1..]),
            _ => Unknown($"room {args[0]}"),
        };
    }

    /// <summary>Three numbers, as a place or a turn: <c>512,0,256</c>.</summary>
    private static bool TryPlace(string text, out double x, out double y, out double z)
    {
        x = 0;
        y = 0;
        z = 0;

        string[] parts = text.Replace(" ", string.Empty, StringComparison.Ordinal).Split(',', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 3
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z);
    }

    /// <summary>
    /// Put a copy of one actor at a place, so a person can click where a thing goes.
    /// The copy is written to the path named and read back.
    /// </summary>
    private static int RoomPlaceCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? actorName = null;
        string? at = null;
        string? rotation = null;
        string? output = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--actor":
                    if (!TryValue(args, ref index, "--actor", out actorName)) return Usage(2);
                    break;
                case "--at":
                    if (!TryValue(args, ref index, "--at", out at)) return Usage(2);
                    break;
                case "--rotate":
                    if (!TryValue(args, ref index, "--rotate", out rotation)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room place option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actorName)
            || string.IsNullOrWhiteSpace(at) || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine($"{ToolName}: room place needs --game, --room, --actor, --at <x>,<y>,<z> and --out <file.umap>.");
            return Usage(2);
        }

        if (!TryPlace(at!, out double x, out double y, out double z))
        {
            Console.Error.WriteLine($"{ToolName}: --at needs three numbers, for example 512,0,256.");
            return Usage(2);
        }

        double pitch = 0, yaw = 0, roll = 0;

        if (!string.IsNullOrWhiteSpace(rotation) && !TryPlace(rotation!, out pitch, out yaw, out roll))
        {
            Console.Error.WriteLine($"{ToolName}: --rotate needs three numbers, for example 0,180,0.");
            return Usage(2);
        }

        try
        {
            RoomEditResult result = RoomEditor.Place(room!, RoomPackage.PathOf(game!, room!), actorName!, new ActorPlace(x, y, z, pitch, yaw, roll), output!);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                return 0;
            }

            Console.WriteLine($"room       : {result.Room}");
            Console.WriteLine($"change     : {result.Summary}");
            Console.WriteLine($"actors     : {result.ActorsBefore.Count} -> {result.ActorsAfter.Count}");
            Console.WriteLine($"output     : {result.Output}");
            Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
            Console.WriteLine($"checks     : actors match {result.ActorsMatch}, others unchanged {result.OthersUnchanged}, parses {result.Parses}");

            return 0;
        }
        catch (Exception error) when (error is RoomEditException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// One music track, measured: the WAV header inside the package, the bytes it
    /// declares, the bytes it stores, and why this build cannot replace it.
    /// </summary>
    private static int MusicCommand(string[] args)
    {
        if (args.Length == 0 || args[0] != "check")
        {
            Console.Error.WriteLine($"{ToolName}: music needs a word: check.");
            return Usage(2);
        }

        string? game = null;
        string? track = null;
        bool json = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--track":
                    if (!TryValue(args, ref index, "--track", out track)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown music check option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(track))
        {
            Console.Error.WriteLine($"{ToolName}: music check needs --game <folder> and --track <name>.");
            return Usage(2);
        }

        try
        {
            Cvr.Core.Audio.MusicTrack measured = Cvr.Core.Audio.MusicTracks.Read(game!, track!);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(measured, JsonOptions));
                return 1;
            }

            Console.WriteLine($"track      : {measured.Name}");
            Console.WriteLine($"file       : {Path.GetFullPath(measured.Path)}");
            Console.WriteLine($"bytes      : {measured.Bytes}");
            Console.WriteLine($"wav header : at offset {measured.RiffOffset}, {measured.Channels} channel(s), {measured.Bits} bits, {measured.SampleRate} Hz");
            Console.WriteLine($"declares   : {measured.DeclaredPcmBytes} bytes of PCM");
            Console.WriteLine($"stores     : {measured.StoredBytes} bytes at {measured.Entropy:0.00} bits per byte, {measured.ZeroShare:0.00}% zeros");
            Console.WriteLine($"ogg stream : {measured.HasOgg}");
            Console.WriteLine();
            Console.WriteLine($"replace    : {(measured.CanReplace ? "possible" : "refused")}");
            Console.WriteLine(measured.Why);

            return measured.CanReplace ? 0 : 1;
        }
        catch (Cvr.Core.Audio.MusicTrackException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The tile grid of one room layer: its size, and how many cells hold a tile.
    /// Every cell of a room's floor, walls and ledges is one of these.
    /// </summary>
    private static int RoomTilesCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? layer = "FG";
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--layer":
                    if (!TryValue(args, ref index, "--layer", out layer)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room tiles option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room))
        {
            Console.Error.WriteLine($"{ToolName}: room tiles needs --game <folder> and --room <name>.");
            return Usage(2);
        }

        try
        {
            string path = RoomTiles.LayerPath(game!, room!, layer!.ToUpperInvariant());
            RoomTileReport report = RoomTiles.Read(room!, path);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    report.Room,
                    layer,
                    report.Path,
                    report.Bytes,
                    report.Layers,
                    cells = RoomTiles.Cells(room!, path, 0),
                    report.Milliseconds,
                }, JsonOptions));

                return 0;
            }

            Console.WriteLine($"room       : {report.Room}");
            Console.WriteLine($"layer      : {layer!.ToUpperInvariant()}");
            Console.WriteLine($"file       : {Path.GetFullPath(report.Path)}");
            Console.WriteLine($"bytes      : {report.Bytes}");

            foreach (RoomTileGrid grid in report.Layers)
            {
                Console.WriteLine($"grid {grid.Layer}     : {grid.WidthTiles} x {grid.HeightTiles}, {grid.Cells} cells, {grid.Used} with a tile");
                Console.WriteLine($"name       : {grid.Name}");
            }

            Console.WriteLine($"tile set   : {report.Layers.FirstOrDefault()?.TileSet ?? "none named"}");
            Console.WriteLine();
            Console.WriteLine("A cell holds a tile number into that sheet. Paint one with `room tile --tile <n>`, or take one away with `--erase`.");
            Console.WriteLine("The game loads a cooked package, so a copy here is for the editor: cook the project, then pack the result.");

            return 0;
        }
        catch (Exception error) when (error is RoomTileException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Paint one cell of a room layer with one tile, or erase one, in a copy of the
    /// layer package. The copy is read back before it is kept.
    /// </summary>
    private static int RoomTileCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? layer = "FG";
        string? output = null;
        int? x = null;
        int? y = null;
        int? tile = null;
        int flip = 0;
        bool erase = false;
        bool dryRun = false;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--layer":
                    if (!TryValue(args, ref index, "--layer", out layer)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--x":
                    if (!TryValue(args, ref index, "--x", out string? across) || !int.TryParse(across, NumberStyles.Integer, CultureInfo.InvariantCulture, out int column))
                    {
                        Console.Error.WriteLine($"{ToolName}: --x needs a whole number, from 0.");
                        return Usage(2);
                    }

                    x = column;
                    break;
                case "--y":
                    if (!TryValue(args, ref index, "--y", out string? down) || !int.TryParse(down, NumberStyles.Integer, CultureInfo.InvariantCulture, out int row))
                    {
                        Console.Error.WriteLine($"{ToolName}: --y needs a whole number, from 0.");
                        return Usage(2);
                    }

                    y = row;
                    break;
                case "--tile":
                    if (!TryValue(args, ref index, "--tile", out string? number) || !int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tileNumber))
                    {
                        Console.Error.WriteLine($"{ToolName}: --tile needs a whole number, from 0.");
                        return Usage(2);
                    }

                    tile = tileNumber;
                    break;
                case "--flip":
                    if (!TryValue(args, ref index, "--flip", out string? turn) || !int.TryParse(turn, NumberStyles.Integer, CultureInfo.InvariantCulture, out flip))
                    {
                        Console.Error.WriteLine($"{ToolName}: --flip needs 0, 1, 2 or 3.");
                        return Usage(2);
                    }

                    break;
                case "--erase":
                    erase = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room tile option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || x is null || y is null || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine($"{ToolName}: room tile needs --game, --room, --x, --y, --out and either --tile or --erase.");
            return Usage(2);
        }

        if (!erase && tile is null)
        {
            Console.Error.WriteLine($"{ToolName}: room tile needs --tile <n>, or --erase to take the tile away.");
            return Usage(2);
        }

        try
        {
            string path = RoomTiles.LayerPath(game!, room!, layer!.ToUpperInvariant());

            RoomTileWriteResult result = erase
                ? RoomTiles.Erase(room!, path, 0, x.Value, y.Value, output!, dryRun, game)
                : RoomTiles.Paint(room!, path, 0, x.Value, y.Value, tile!.Value, flip, output!, dryRun, game);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                return 0;
            }

            Console.WriteLine($"room       : {result.Room}");
            Console.WriteLine($"layer      : {layer!.ToUpperInvariant()}");
            Console.WriteLine($"change     : {result.Summary}");
            Console.WriteLine($"cell       : ({result.X}, {result.Y}) {RoomTiles.TileOf(result.Before)} -> {RoomTiles.TileOf(result.After)}");
            Console.WriteLine($"output     : {result.Output}");
            Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
            Console.WriteLine($"checks     : proved {result.Proved}, {result.CellsChanged} cell changed of {result.CellsAfter}");

            return 0;
        }
        catch (Exception error) when (error is RoomTileException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// A save file, read without Unreal: its header, its properties, and whether
    /// reading then writing gives the file's own bytes. Nothing is written.
    /// </summary>
    private static int SaveCommand(string[] args)
    {
        if (args.Length == 0 || args[0] != "info")
        {
            Console.Error.WriteLine($"{ToolName}: save needs a word: info.");
            return Usage(2);
        }

        string? file = null;
        bool json = false;
        bool trace = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--file":
                    if (!TryValue(args, ref index, "--file", out file)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                case "--trace":
                    trace = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown save info option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            Console.Error.WriteLine($"{ToolName}: save info needs --file <Data0.sav>.");
            return Usage(2);
        }

        try
        {
            SaveFile save = Gvas.Read(file!, trace ? message => Console.Error.WriteLine(message) : null);
            byte[] again = Gvas.Write(save);
            bool same = again.AsSpan().SequenceEqual(File.ReadAllBytes(file!));

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    save.Path,
                    save.Bytes,
                    Header = new
                    {
                        save.Header.SaveVersion,
                        save.Header.PackageUe4,
                        save.Header.PackageUe5,
                        save.Header.Engine,
                        save.Header.EngineBuild,
                        save.Header.Branch,
                        save.Header.CustomVersionFormat,
                        CustomVersions = save.Header.CustomVersions.Count,
                        save.Header.ClassName,
                    },
                    save.Terminator,
                    Properties = save.Properties.Select(property => new
                    {
                        property.Name,
                        property.Type,
                        property.Size,
                        property.Detail,
                        property.Value,
                        property.Understood,
                        property.Entries,
                        property.Offset,
                    }),
                    NotRead = save.NotRead.Select(property => new { property.Name, property.Type, property.Size }).ToArray(),
                    RoundTrips = same,
                }, JsonOptions));

                return 0;
            }

            Console.WriteLine($"file       : {Path.GetFullPath(save.Path)}");
            Console.WriteLine($"bytes      : {save.Bytes}");
            Console.WriteLine($"save class : {save.Header.ClassName}");
            Console.WriteLine($"engine     : {save.Header.Engine} ({save.Header.Branch})");
            Console.WriteLine($"versions   : save {save.Header.SaveVersion}, packages {save.Header.PackageUe4}/{save.Header.PackageUe5}, custom format {save.Header.CustomVersionFormat}, {save.Header.CustomVersions.Count} custom version(s)");
            Console.WriteLine($"properties : {save.Properties.Count}, {save.NotRead.Count} not read");
            Console.WriteLine();

            foreach (SaveProperty property in save.Properties)
            {
                string mark = property.Understood ? "     " : "skip ";
                Console.WriteLine($"{mark}{property.Name,-24} {property.Type,-20} {property.Size,8}  {property.Value}");
            }

            Console.WriteLine();
            Console.WriteLine($"round trip : reading then writing gives the file's own bytes: {same}");
            return 0;
        }
        catch (SaveFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The install gate: every rule across the game's tables, the save and PNG art,
    /// then a dry run of any pending layout write. Nothing is installed, and an
    /// error stops an install.
    /// </summary>
    private static int GateCommand(string[] args)
    {
        string? game = null;
        string? layout = null;
        string? save = null;
        string? textures = null;
        string? project = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--layout":
                    if (!TryValue(args, ref index, "--layout", out layout)) return Usage(2);
                    break;
                case "--project":
                    if (!TryValue(args, ref index, "--project", out project)) return Usage(2);
                    break;
                case "--save":
                    if (!TryValue(args, ref index, "--save", out save)) return Usage(2);
                    break;
                case "--textures":
                    if (!TryValue(args, ref index, "--textures", out textures)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown gate option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: gate needs --game <folder>.");
            return Usage(2);
        }

        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        try
        {
            Project? edited = null;
            string? layoutPath = null;
            IReadOnlyList<RoomSize> rooms = Array.Empty<RoomSize>();

            if (!string.IsNullOrWhiteSpace(layout))
            {
                layoutPath = ResolveLayoutPath(layout!, game!);
                edited = ReadGateProject(layoutPath, registry!, pool!);
                rooms = edited.Rooms.Select(room => new RoomSize(room.Name.Text, room.Details?.Width ?? 1, room.Details?.Height ?? 1)).ToArray();
            }

            if (!string.IsNullOrWhiteSpace(project))
            {
                edited = ProjectJson.Read(project!, registry!);
                rooms = edited.Rooms.Select(room => new RoomSize(room.Name.Text, room.Details?.Width ?? 1, room.Details?.Height ?? 1)).ToArray();
            }

            string? saveFile = save;

            if (saveFile is null && Directory.Exists(Path.Combine(game!, "Saved", "SaveGames")))
            {
                string data0 = Path.Combine(game!, "Saved", "SaveGames", "Data0.sav");
                if (File.Exists(data0)) saveFile = data0;
            }

            GameFacts facts = GameFactsLoader.Load(game!, rooms, saveFile, textures);
            GateReport report = InstallGate.Check(game!, layoutPath, edited, facts, registry!, pool!);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                return report.CanInstall ? 0 : 1;
            }

            Console.WriteLine($"game       : {Path.GetFullPath(report.Game)}");
            Console.WriteLine($"layout     : {(report.Layout is null ? "none named" : Path.GetFullPath(report.Layout))}");
            Console.WriteLine($"rules      : {report.Findings.Count} finding(s): {report.ErrorCount} error(s), {report.UnprovenCount} unproven, {report.WarningCount} warning(s)");

            foreach (Finding finding in report.Findings)
            {
                string where = string.Join(" ", new[] { finding.File, finding.Row, finding.Field }.Where(part => part.Length > 0));

                Console.WriteLine();
                Console.WriteLine($"{finding.LevelName,-8} {finding.Code,-22} {where}");
                Console.WriteLine($"         {finding.Message}");
            }

            if (report.Writes.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine("pending writes");

                foreach (GateWrite write in report.Writes)
                {
                    Console.WriteLine($"  {(write.Proven ? "proven  " : "unproven")} {write.Kind} {write.Target}: {write.What}");
                    Console.WriteLine($"           {write.Note}");
                }
            }

            Console.WriteLine();
            Console.WriteLine($"unproven   : {report.Unproven.Count}");

            foreach (string sentence in report.Unproven)
            {
                Console.WriteLine($"  {sentence}");
            }

            Console.WriteLine();
            Console.WriteLine($"verdict    : {report.Summary}");
            Console.WriteLine($"install    : {(report.CanInstall ? "allowed by the gate, nothing was installed" : "blocked")}");

            return report.CanInstall ? 0 : 1;
        }
        catch (Exception error) when (error is TableException or DropException or SaveFormatException or LayoutFormatException or ProjectFormatException or FileNotFoundException or DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>The layout path from a name in Maps or a path on disk.</summary>
    private static string ResolveLayoutPath(string layout, string game)
    {
        if (File.Exists(layout)) return Path.GetFullPath(layout);

        string inMaps = Path.Combine(Path.GetFullPath(game), "Maps", layout);

        if (File.Exists(inMaps)) return inMaps;

        throw new FileNotFoundException($"no layout at '{layout}' or '{inMaps}'");
    }

    private static Project ReadGateProject(string path, AreaRegistry registry, RoomPool pool) =>
        string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
            ? ProjectJson.Read(path, registry)
            : ProjectConverter.FromLayout(CvrLayoutReader.Read(path), registry, pool).Project;

    /// <summary>
    /// The game's tables: every DataTable, the room sheet and the enemy sheet, and
    /// one value written to a copy. The same engine the page calls.
    /// </summary>
    private static int TableCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: table needs a word: list, show, set or add.");
            return Usage(2);
        }

        string action = args[0];
        string? game = null;
        string? key = null;
        string? row = null;
        string? field = null;
        string? value = null;
        string? output = null;
        string? from = null;
        var sets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool json = false;
        bool dryRun = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--table":
                    if (!TryValue(args, ref index, "--table", out key)) return Usage(2);
                    break;
                case "--row":
                    if (!TryValue(args, ref index, "--row", out row)) return Usage(2);
                    break;
                case "--from":
                    if (!TryValue(args, ref index, "--from", out from)) return Usage(2);
                    break;
                case "--set":
                    if (!TryValue(args, ref index, "--set", out string? pair)) return Usage(2);

                    int equals = pair!.IndexOf('=', StringComparison.Ordinal);

                    if (equals <= 0)
                    {
                        Console.Error.WriteLine($"{ToolName}: --set needs a value as Field=Value, for example Health=40.");
                        return Usage(2);
                    }

                    sets[pair[..equals]] = pair[(equals + 1)..];
                    break;
                case "--field":
                    if (!TryValue(args, ref index, "--field", out field)) return Usage(2);
                    break;
                case "--value":
                    if (!TryValue(args, ref index, "--value", out value)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown table {action} option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: table {action} needs --game <folder>.");
            return Usage(2);
        }

        try
        {
            if (action == "list")
            {
                IReadOnlyList<TableCatalogEntry> catalog = GameTables.Catalog(game!);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(catalog, JsonOptions));
                    return 0;
                }

                foreach (TableCatalogEntry entry in catalog)
                {
                    Console.WriteLine($"{entry.Key,-32} {(entry.IsSheet ? "sheet" : "     ")} {entry.Bytes,10} bytes  {entry.Title}");
                }

                Console.WriteLine();
                Console.WriteLine($"tables     : {catalog.Count}");
                Console.WriteLine($"sheets     : {catalog.Count(entry => entry.IsSheet)}");

                return 0;
            }

            if (action == "show")
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    Console.Error.WriteLine($"{ToolName}: table show needs --table <key>, such as DT_RoomParameter.");
                    return Usage(2);
                }

                GameTableReport report = GameTables.Read(game!, key!);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"table      : {report.Title} ({report.Key})");
                Console.WriteLine($"file       : {report.Path}");
                Console.WriteLine($"row struct : {report.RowStruct}");
                Console.WriteLine($"rows       : {report.Rows.Count}");
                Console.WriteLine($"writable   : {report.Editable} value(s)");

                if (report.Sheet is not null)
                {
                    Console.WriteLine($"sheet      : {report.Sheet.Title} - {report.Sheet.Blurb}");
                }

                IEnumerable<GameTableRow> shown = string.IsNullOrWhiteSpace(row)
                    ? report.Rows
                    : report.Rows.Where(item => string.Equals(item.Name, row, StringComparison.OrdinalIgnoreCase));

                foreach (GameTableRow item in shown)
                {
                    Console.WriteLine();
                    Console.WriteLine(item.Name);

                    if (string.IsNullOrWhiteSpace(row))
                    {
                        Console.WriteLine("  " + string.Join(" · ", item.Fields.Select(fieldValue => $"{fieldValue.Name} {fieldValue.Value}")));
                        continue;
                    }

                    foreach (GameTableField fieldValue in item.Fields)
                    {
                        Console.WriteLine($"  {fieldValue.Name,-22} {fieldValue.Value,-28} {(fieldValue.Editable ? string.Empty : "(read only)")}");
                    }
                }

                return 0;
            }

            if (action == "set")
            {
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(row)
                    || string.IsNullOrWhiteSpace(field) || value is null || string.IsNullOrWhiteSpace(output))
                {
                    Console.Error.WriteLine($"{ToolName}: table set needs --table, --row, --field, --value and --out.");
                    return Usage(2);
                }

                TableWriteResult result = GameTables.Set(game!, key!, row!, field!, value, output!, dryRun);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"table      : {result.Table}");
                Console.WriteLine($"change     : {result.Summary}");
                Console.WriteLine($"rows       : {result.RowsBefore} -> {result.RowsAfter}");
                Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
                Console.WriteLine($"output     : {result.Output}");
                Console.WriteLine($"checks     : other values unchanged {result.OtherValuesUnchanged}{(result.DryRun ? ", dry run" : string.Empty)}");

                return 0;
            }

            if (action == "add")
            {
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(from)
                    || string.IsNullOrWhiteSpace(row) || string.IsNullOrWhiteSpace(output))
                {
                    Console.Error.WriteLine($"{ToolName}: table add needs --table, --from <a row that is there>, --row <the new name> and --out.");
                    return Usage(2);
                }

                TableAddResult result = GameTables.AddRow(game!, key!, from!, row!, sets, output!, dryRun);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"table      : {result.Table}");
                Console.WriteLine($"change     : {result.Summary}");
                Console.WriteLine($"rows       : {result.RowsBefore} -> {result.RowsAfter}");
                Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
                Console.WriteLine($"output     : {result.Output}");

                foreach (TableRowValue changed in result.Changed)
                {
                    Console.WriteLine($"  {changed.Field,-20} {changed.Before} -> {changed.After}");
                }

                Console.WriteLine($"checks     : other rows unchanged {result.OtherRowsUnchanged}{(result.DryRun ? ", dry run" : string.Empty)}");
                Console.WriteLine("note       : the row is a copy of one that is there, so it names the same class; the game needs a cook to load it.");

                return 0;
            }

            Console.Error.WriteLine($"{ToolName}: unknown table action '{action}'. Use list, show, set or add.");
            return 2;
        }
        catch (TableException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The game's drop tables: what each row is, and the one value per row this
    /// build may write. The tables are packages under <c>Content/DataTable</c>.
    /// </summary>
    private static int DropCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: drop needs a word: list or set.");
            return Usage(2);
        }

        string action = args[0];
        string? game = null;
        string? table = null;
        string? row = null;
        string? field = null;
        string? value = null;
        string? output = null;
        bool json = false;
        bool dryRun = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--table":
                    if (!TryValue(args, ref index, "--table", out table)) return Usage(2);
                    break;
                case "--row":
                    if (!TryValue(args, ref index, "--row", out row)) return Usage(2);
                    break;
                case "--field":
                    if (!TryValue(args, ref index, "--field", out field)) return Usage(2);
                    break;
                case "--value":
                    if (!TryValue(args, ref index, "--value", out value)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown drop {action} option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: drop {action} needs --game <folder>.");
            return Usage(2);
        }

        try
        {
            if (action == "list")
            {
                string[] wanted = string.IsNullOrWhiteSpace(table)
                    ? DropTables.Known.Select(known => known.Key).ToArray()
                    : new[] { table! };

                var reports = wanted.Select(key => DropTables.Read(game!, key)).ToArray();

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(reports, JsonOptions));
                    return 0;
                }

                foreach (DropTableReport report in reports)
                {
                    Console.WriteLine();
                    Console.WriteLine($"table      : {report.Title} ({report.Table})");
                    Console.WriteLine($"file       : {report.Path}");
                    Console.WriteLine($"row struct : {report.RowStruct}");
                    Console.WriteLine($"rows       : {report.Rows.Count}");
                    Console.WriteLine($"writable   : {report.Editable} value(s)");

                    foreach (DropRow item in report.Rows)
                    {
                        string fields = string.Join(" · ", item.Fields.Select(fieldValue => $"{fieldValue.Name} {fieldValue.Value}{(fieldValue.Editable ? string.Empty : " (read only)")}"));
                        Console.WriteLine($"  {item.Name,-14} {fields}");
                    }
                }

                return 0;
            }

            if (action == "set")
            {
                if (string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(row) || string.IsNullOrWhiteSpace(field) || value is null
                    || (!dryRun && string.IsNullOrWhiteSpace(output)))
                {
                    Console.Error.WriteLine($"{ToolName}: drop set needs --table, --row, --field, --value and --out, or --dry-run.");
                    return Usage(2);
                }

                string dropTarget = output ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cvr-drop-{Guid.NewGuid().ToString("n")[..8]}.uasset");
                DropWriteResult result = DropTables.Set(game!, table!, row!, field!, value, dropTarget, dryRun);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"table      : {result.Table}");
                Console.WriteLine($"change     : {result.Summary}");
                Console.WriteLine($"rows       : {result.RowsBefore} -> {result.RowsAfter}");
                Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
                Console.WriteLine($"output     : {result.Output}");
                Console.WriteLine($"checks     : other rows unchanged {result.SameRows}");

                if (result.DryRun) Console.WriteLine("nothing was written; the copy was deleted");

                return 0;
            }

            Console.Error.WriteLine($"{ToolName}: unknown drop action '{action}'. Use list or set.");
            return 2;
        }
        catch (DropException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// List every property of one actor with the game's name and a plain label, so a
    /// person can see what the package really holds before a value is changed.
    /// </summary>
    private static int RoomPropsCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? actorName = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--actor":
                    if (!TryValue(args, ref index, "--actor", out actorName)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room props option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actorName))
        {
            Console.Error.WriteLine($"{ToolName}: room props needs --game <folder>, --room <name> and --actor <name>.");
            return Usage(2);
        }

        try
        {
            ActorPropertyReport report = ActorProperties.Read(room!, RoomPackage.PathOf(game!, room!), actorName!);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                return 0;
            }

            Console.WriteLine($"room       : {report.Room}");
            Console.WriteLine($"actor      : {report.Actor} ({report.Class})");
            Console.WriteLine($"properties : {report.Rows.Count} ({report.Editable} editable, {report.ReadOnly} read only)");
            Console.WriteLine($"time       : {report.Milliseconds} ms");

            string owner = string.Empty;

            foreach (ActorPropertyRow row in report.Rows)
            {
                if (row.Owner != owner)
                {
                    owner = row.Owner;
                    Console.WriteLine();
                    Console.WriteLine(owner == "actor" ? "the actor" : "its root part");
                }

                Console.WriteLine($"  {row.Path,-42} {row.Label,-22} {row.Kind,-7} {row.Value}{(row.Editable ? string.Empty : "  (read only)")}");
            }

            return 0;
        }
        catch (Exception error) when (error is RoomEditException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>Set one property of one actor in a copy of the room package.</summary>
    private static int RoomSetCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? actorName = null;
        string? owner = null;
        string? name = null;
        string? part = null;
        string? value = null;
        string? output = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--actor":
                    if (!TryValue(args, ref index, "--actor", out actorName)) return Usage(2);
                    break;
                case "--owner":
                    if (!TryValue(args, ref index, "--owner", out owner)) return Usage(2);
                    break;
                case "--name":
                    if (!TryValue(args, ref index, "--name", out name)) return Usage(2);
                    break;
                case "--part":
                    if (!TryValue(args, ref index, "--part", out part)) return Usage(2);
                    break;
                case "--value":
                    if (!TryValue(args, ref index, "--value", out value)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room set option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actorName)
            || string.IsNullOrWhiteSpace(name) || value is null)
        {
            Console.Error.WriteLine($"{ToolName}: room set needs --game, --room, --actor, --name and --value.");
            return Usage(2);
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine($"{ToolName}: room set needs --out <file.umap>. Nothing is written without --out.");
            return Usage(2);
        }

        try
        {
            RoomEditResult result = RoomEditor.SetProperty(
                room!,
                RoomPackage.PathOf(game!, room!),
                actorName!,
                string.IsNullOrWhiteSpace(owner) ? "actor" : owner!,
                name!,
                part ?? string.Empty,
                value,
                output!);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                return 0;
            }

            Console.WriteLine($"room       : {result.Room}");
            Console.WriteLine($"change     : {result.Summary}");
            Console.WriteLine($"output     : {result.Output}");
            Console.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter}");
            Console.WriteLine($"checks     : actors match {result.ActorsMatch}, others unchanged {result.OthersUnchanged}, parses {result.Parses}");

            return 0;
        }
        catch (Exception error) when (error is RoomEditException or FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Edit one actor in a room package: move it and turn it, copy it, or delete it.
    /// The edit is made on a copy; the game's own package is only touched by the
    /// install step.
    /// </summary>
    private static int RoomEditCommand(string[] args, string kind)
    {
        string? game = null;
        string? room = null;
        string? actorName = null;
        string? output = null;
        string? point = null;
        string? rotation = null;
        string? by = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--actor":
                    if (!TryValue(args, ref index, "--actor", out actorName)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--to":
                    if (!TryValue(args, ref index, "--to", out point)) return Usage(2);
                    break;
                case "--rotate":
                    if (!TryValue(args, ref index, "--rotate", out rotation)) return Usage(2);
                    break;
                case "--by":
                    if (!TryValue(args, ref index, "--by", out by)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room {kind} option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actorName))
        {
            Console.Error.WriteLine($"{ToolName}: room {kind} needs --game <folder>, --room <name> and --actor <name>.");
            return Usage(2);
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine($"{ToolName}: room {kind} needs --out <file.umap>. Nothing is written without --out.");
            return Usage(2);
        }

        if (!Directory.Exists(game))
        {
            Console.Error.WriteLine($"{ToolName}: no game folder at {game}");
            return 1;
        }

        string path = RoomPackage.PathOf(game, room!);

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"{ToolName}: the game folder has no package for {room}: {path}");
            return 1;
        }

        try
        {
            RoomEditor.RefuseGameWrite(game!, output!);

            if (kind == "move" && !TryTriple(point, out double x, out double y, out double z))
            {
                Console.Error.WriteLine($"{ToolName}: room move needs --to <x>,<y>,<z>, for example 682,0.0075,128.");
                return Usage(2);
            }

            if (kind == "duplicate" && !TryTriple(by, out _, out _, out _))
            {
                Console.Error.WriteLine($"{ToolName}: room duplicate needs --by <dx>,<dy>,<dz>, for example 0,0,200.");
                return Usage(2);
            }

            RoomEditResult result;

            if (kind == "move")
            {
                TryTriple(point, out double px, out double py, out double pz);
                bool turn = !string.IsNullOrWhiteSpace(rotation);
                double pitch = 0;
                double yaw = 0;
                double roll = 0;

                if (turn && !TryTriple(rotation, out pitch, out yaw, out roll))
                {
                    Console.Error.WriteLine($"{ToolName}: --rotate takes <pitch>,<yaw>,<roll>, for example 0,90,0.");
                    return Usage(2);
                }

                result = RoomEditor.Move(room!, path, actorName!, new ActorPlace(px, py, pz, pitch, yaw, roll), output!, turn);
            }
            else if (kind == "duplicate")
            {
                TryTriple(by, out double dx, out double dy, out double dz);
                result = RoomEditor.Duplicate(room!, path, actorName!, dx, dy, dz, output!);
            }
            else
            {
                result = RoomEditor.Delete(room!, path, actorName!, output!);
            }

            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            }
            else
            {
                Console.Out.WriteLine($"room       : {result.Room}");
                Console.Out.WriteLine($"actor      : {result.Actor}");
                Console.Out.WriteLine($"change     : {result.Summary}");
                Console.Out.WriteLine($"copy       : {result.Output}" + (result.Backup is null ? string.Empty : $" (the file there is kept as {Path.GetFileName(result.Backup)})"));
                Console.Out.WriteLine($"bytes      : {result.BytesBefore} -> {result.BytesAfter} ({result.ChangedBytes} byte(s) changed in {result.Changes.Count} run(s))");
                Console.Out.WriteLine($"sha256     : {result.Sha256Before} -> {result.Sha256After}");
                Console.Out.WriteLine($"actors     : {result.ActorsBefore.Count} -> {result.ActorsAfter.Count}, {result.Changed} changed, {result.Added} added, {result.Removed} removed");
                Console.Out.WriteLine($"checks     : the actor list is as asked, every other actor is unchanged, the package reads back");
            }

            return 0;
        }
        catch (RoomEditException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>Put an edited package into the game folder, keeping what was there as .bak.</summary>
    private static int RoomInstallCommand(string[] args)
    {
        string? game = null;
        string? room = null;
        string? file = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--file":
                    if (!TryValue(args, ref index, "--file", out file)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room install option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(file))
        {
            Console.Error.WriteLine($"{ToolName}: room install needs --game <folder>, --room <name> and --file <file.umap>.");
            return Usage(2);
        }

        try
        {
            RoomInstallResult result = RoomEditor.Install(room!, game!, file!);

            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            }
            else
            {
                Console.Out.WriteLine($"room       : {result.Room}");
                Console.Out.WriteLine($"installed  : {result.Target} ({result.Bytes} bytes, sha256 {result.Sha256[..16]}…)");
                Console.Out.WriteLine($"backup     : {result.Backup ?? "none, there was no package to keep"}");
            }

            return 0;
        }
        catch (RoomEditException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>Three numbers written as <c>a,b,c</c>.</summary>
    private static bool TryTriple(string? text, out double a, out double b, out double c)
    {
        a = 0;
        b = 0;
        c = 0;

        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] parts = text.Split(',');

        return parts.Length == 3
            && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a)
            && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out b)
            && double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out c);
    }

    private static bool TryRoomOptions(string[] args, out string? game, out string? room, out string? output, out bool json)
    {
        game = null;
        room = null;
        output = null;
        json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return false;
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return false;
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return false;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown room option '{args[index]}'.");
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(game) || string.IsNullOrWhiteSpace(room))
        {
            Console.Error.WriteLine($"{ToolName}: room needs --game <folder> and --room <name>, for example DAC_000.");
            return false;
        }

        return true;
    }

    private static int RoomActorsCommand(string[] args)
    {
        if (!TryRoomOptions(args, out string? game, out string? room, out _, out bool json)) return Usage(2);

        if (!Directory.Exists(game))
        {
            Console.Error.WriteLine($"{ToolName}: no game folder at {game}");
            return 1;
        }

        RoomActorReport report;

        try
        {
            report = RoomPackage.Read(room!, RoomPackage.PathOf(game!, room!));
        }
        catch (Exception error) when (error is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        if (json)
        {
            var payload = new
            {
                room = report.Room,
                path = report.Path,
                bytes = report.Bytes,
                actors = report.Actors,
                kinds = report.Kinds.Select(kind => new { kind = kind.Kind, count = kind.Count }),
                milliseconds = report.Milliseconds,
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"room       : {report.Room}");
        Console.WriteLine($"file       : {report.Path}");
        Console.WriteLine($"bytes      : {report.Bytes}");
        Console.WriteLine($"actors     : {report.Actors.Count}");
        Console.WriteLine($"read       : {report.Milliseconds} ms");

        foreach (RoomActor actor in report.Actors)
        {
            Console.WriteLine($"  {actor.Describe()}");
        }

        Console.WriteLine($"kinds      : {string.Join(", ", report.Kinds.Select(kind => $"{kind.Kind} {kind.Count}"))}");
        return 0;
    }

    private static int RoomArtCommand(string[] args)
    {
        if (!TryRoomOptions(args, out string? game, out string? room, out string? output, out bool json)) return Usage(2);

        if (!Directory.Exists(game))
        {
            Console.Error.WriteLine($"{ToolName}: no game folder at {game}");
            return 1;
        }

        RoomArtReport report;

        try
        {
            report = RoomArt.Read(room!, game!);
        }
        catch (Exception error) when (error is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        if (output is not null && Directory.Exists(output))
        {
            foreach (RoomArtLayer layer in report.Layers.Where(layer => layer.Ready))
            {
                string file = Path.Combine(output, $"{room}_{layer.Name}.png");
                File.WriteAllBytes(file, Convert.FromBase64String(layer.Image!));
            }
        }

        if (json)
        {
            var payload = new
            {
                room = report.Room,
                path = report.Path,
                milliseconds = report.Milliseconds,
                layers = report.Layers.Select(layer => new
                {
                    name = layer.Name,
                    source = layer.Source,
                    status = layer.Status,
                    reason = layer.Reason,
                    width = layer.Width,
                    height = layer.Height,
                    bytes = layer.Bytes,
                }),
                actors = report.Actors,
                sprites = report.Sprites,
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"room       : {report.Room}");
        Console.WriteLine($"file       : {report.Path}");
        Console.WriteLine($"time       : {report.Milliseconds} ms");
        Console.WriteLine($"layers     : {report.Layers.Count}");

        foreach (RoomArtLayer layer in report.Layers)
        {
            Console.WriteLine($"  {layer.Describe()}");

            if (!layer.Ready)
            {
                Console.WriteLine($"             {layer.Source}");
            }
        }

        Console.WriteLine($"actors     : {report.Actors.Count}");

        int withArt = report.Sprites.Count(sprite => sprite.Ready);
        Console.WriteLine($"sprites    : {withArt} of {report.Sprites.Count} classes have an image");

        foreach (ActorSprite sprite in report.Sprites)
        {
            Console.WriteLine(sprite.Ready
                ? $"  {sprite.Class}: {sprite.Width} × {sprite.Height} from {sprite.Texture}"
                : $"  {sprite.Class}: cannot show — {sprite.Reason}");
        }

        return 0;
    }

    private static int RoomCheckCommand(string[] args)
    {
        if (!TryRoomOptions(args, out string? game, out string? room, out string? output, out bool json)) return Usage(2);

        if (!Directory.Exists(game))
        {
            Console.Error.WriteLine($"{ToolName}: no game folder at {game}");
            return 1;
        }

        string copy = output ?? Path.Combine(Path.GetTempPath(), "cvr-room-check", room + ".umap");
        WriteCheck check;

        try
        {
            check = RoomPackage.Check(room!, RoomPackage.PathOf(game!, room!), copy);
        }
        catch (Exception error) when (error is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        if (json)
        {
            var payload = new
            {
                path = check.Path,
                copy = check.CopyPath,
                bytes = check.Bytes,
                sameBytes = check.SameBytes,
                sameActors = check.SameActors,
                actors = check.Actors,
                readMilliseconds = check.ReadMilliseconds,
                writeMilliseconds = check.WriteMilliseconds,
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"room       : {room}");
        Console.WriteLine($"file       : {check.Path}");
        Console.WriteLine($"bytes      : {check.Bytes}");
        Console.WriteLine($"copy       : {check.CopyPath}");
        Console.WriteLine($"same bytes : {(check.SameBytes ? "yes" : "no")}");
        Console.WriteLine($"same actors: {(check.SameActors ? "yes" : "no")} ({check.Actors})");
        Console.WriteLine($"time       : read {check.ReadMilliseconds} ms, write {check.WriteMilliseconds} ms");
        return 0;
    }

    private static int InstallCommand(string[] args)
    {
        string? game = null;
        string? name = null;
        string? maps = null;
        bool json = false;
        bool dryRun = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--as":
                    if (!TryValue(args, ref index, "--as", out name)) return Usage(2);
                    break;
                case "--maps":
                    if (!TryValue(args, ref index, "--maps", out maps)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                default:
                    if (args[index].StartsWith('-'))
                    {
                        Console.Error.WriteLine($"{ToolName}: unknown install option '{args[index]}'.");
                        return Usage(2);
                    }

                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: install takes one layout file, for example MAP_000.cvr.");
            return Usage(2);
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: install needs --game <folder>: the game folder to put the layout in.");
            return Usage(2);
        }

        string source = operands[0];

        if (!File.Exists(source))
        {
            Console.Error.WriteLine($"{ToolName}: no layout file at {source}");
            return 1;
        }

        GameFolderCheck check = GameInstall.CheckGameFolder(game);

        if (!check.IsGame)
        {
            Console.Error.WriteLine($"{ToolName}: {check.Why}");
            return 1;
        }

        string fileName;
        Layout layout;

        try
        {
            fileName = GameInstall.CheckName(name ?? Path.GetFileName(source));
            layout = CvrLayoutReader.Read(source);
        }
        catch (Exception error) when (error is ArgumentException or LayoutFormatException or IOException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        if (dryRun)
        {
            string target = Path.Combine(maps ?? check.MapsFolder, fileName);
            bool exists = File.Exists(target);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { game, maps = check.MapsFolder, fileName, path = target, exists, rooms = layout.RoomCount, dryRun = true }, JsonOptions));
                return 0;
            }

            Console.WriteLine($"game       : {Path.GetFullPath(game)}");
            Console.WriteLine($"maps       : {check.MapsFolder}");
            Console.WriteLine($"file       : {fileName}");
            Console.WriteLine($"target     : {target}");
            Console.WriteLine($"there now  : {(exists ? "yes, it would be kept as .bak" : "no, it would be added")}");
            Console.WriteLine($"rooms      : {layout.RoomCount}");
            Console.WriteLine("dry run    : nothing was written");
            return 0;
        }

        InstallReport report;

        try
        {
            byte[] bytes = File.ReadAllBytes(source);
            report = GameInstall.Install(game, bytes, fileName, layout.RoomCount, maps);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
            return 0;
        }

        Console.WriteLine($"game       : {report.GameFolder}");
        Console.WriteLine($"maps       : {report.MapsFolder}");
        Console.WriteLine($"file       : {report.FileName}");
        Console.WriteLine($"bytes      : {report.Bytes}");
        Console.WriteLine($"sha256     : {report.Sha256}");
        Console.WriteLine($"rooms      : {report.Rooms}");
        Console.WriteLine($"result     : {report.Summary()}");

        foreach (InstallChange change in report.Changes)
        {
            Console.WriteLine($"{change.Action,-10} : {change.Path} ({change.Bytes} bytes, sha256 {change.Sha256[..12]}…)");
        }

        Console.WriteLine();
        Console.WriteLine("the Maps folder now:");

        foreach (MapsFile file in report.Maps)
        {
            Console.WriteLine($"  {file.Name,-20} {file.Bytes,8} bytes");
        }

        return 0;
    }

    /// <summary>
    /// Mods: pack a folder with a mod.json, check an archive, install it into a game
    /// folder, list what is there, and take one out again. This build packs and
    /// installs layouts only, because the game reads a Maps/*.cvr with no change.
    /// </summary>
    private static int ModCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: mod needs a word: pack, verify, install, undo, list or uninstall.");
            return Usage(2);
        }

        return args[0] switch
        {
            "pack" => ModPackCommand(args[1..]),
            "verify" => ModVerifyCommand(args[1..]),
            "install" => ModInstallCommand(args[1..]),
            "undo" => ModUndoCommand(args[1..]),
            "list" => ModListCommand(args[1..]),
            "uninstall" => ModUninstallCommand(args[1..]),
            _ => Unknown($"mod {args[0]}"),
        };
    }

    private static int ModPackCommand(string[] args)
    {
        string? output = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return ModOption("pack", args[index]);
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: mod pack takes one folder, the one with the mod.json.");
            return Usage(2);
        }

        string folder = operands[0];
        string target = output ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder))!, new DirectoryInfo(Path.GetFullPath(folder)).Name + ModPack.Extension);

        try
        {
            ModPackResult packed = ModPack.Pack(folder, target);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = packed.Path,
                    bytes = packed.Bytes,
                    sha256 = packed.Sha256,
                    name = packed.Manifest.Name,
                    version = packed.Manifest.Version,
                    loadOrder = packed.Manifest.LoadOrder,
                    files = packed.Manifest.Files,
                    milliseconds = packed.Milliseconds,
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine($"mod        : {packed.Manifest.Name} {packed.Manifest.Version}");
            Console.WriteLine($"archive    : {packed.Path}");
            Console.WriteLine($"bytes      : {packed.Bytes}");
            Console.WriteLine($"sha256     : {packed.Sha256}");
            Console.WriteLine($"files      : {packed.Manifest.Files.Count}");

            foreach (ModFile file in packed.Manifest.Files)
            {
                Console.WriteLine($"  {file.Path} {file.Bytes} bytes {file.Sha256}");
            }

            Console.WriteLine($"time       : {packed.Milliseconds} ms");
            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ModVerifyCommand(string[] args)
    {
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return ModOption("verify", args[index]);
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: mod verify takes one archive.");
            return Usage(2);
        }

        try
        {
            ModCheckResult check = ModPack.Check(operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = check.Path,
                    name = check.Manifest.Name,
                    version = check.Manifest.Version,
                    ok = check.Ok,
                    bad = check.Bad,
                    files = check.Entries,
                    milliseconds = check.Milliseconds,
                }, JsonOptions));
                return check.Ok ? 0 : 1;
            }

            Console.WriteLine($"archive    : {check.Path}");
            Console.WriteLine($"mod        : {check.Manifest.Name} {check.Manifest.Version}");
            Console.WriteLine($"files      : {check.Entries.Count}");

            foreach (ModCheckEntry entry in check.Entries)
            {
                Console.WriteLine($"  {entry.Status,-8} {entry.Path} {entry.Bytes} bytes");
            }

            Console.WriteLine($"time       : {check.Milliseconds} ms");
            return check.Ok ? 0 : 1;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ModInstallCommand(string[] args)
    {
        string? game = null;
        bool force = false;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--force":
                    force = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return ModOption("install", args[index]);
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1 || string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: mod install takes one archive and --game <folder>.");
            return Usage(2);
        }

        try
        {
            bool fromFolder = Directory.Exists(operands[0]);
            ModInstallReport report = ModInstall.InstallPath(operands[0], game, force);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    game = report.GameFolder,
                    folder = report.ModFolder,
                    name = report.Manifest.Name,
                    version = report.Manifest.Version,
                    unchanged = report.Unchanged,
                    packedFromFolder = fromFolder,
                    filesWritten = report.FilesWritten,
                    bytesBefore = report.BytesBefore,
                    bytesAfter = report.BytesAfter,
                    changes = report.Changes,
                }, JsonOptions));
                return 0;
            }

            if (fromFolder) Console.WriteLine($"packed {operands[0]} into an archive first, then checked it.");

            Console.WriteLine(report.Summary());

            foreach (ModChange change in report.Changes)
            {
                Console.WriteLine($"  {change.Action,-9} {change.Path} {change.Bytes} bytes");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ModListCommand(string[] args)
    {
        string? game = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    return ModOption("list", args[index]);
            }
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: mod list needs --game <folder>.");
            return Usage(2);
        }

        IReadOnlyList<InstalledMod> mods = ModInstall.List(game);

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { game = Path.GetFullPath(game), count = mods.Count, mods }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"game       : {Path.GetFullPath(game)}");
        Console.WriteLine($"mods       : {mods.Count}");

        foreach (InstalledMod mod in mods)
        {
            Console.WriteLine($"  {mod.Describe()}");
        }

        return 0;
    }

    private static int ModUndoCommand(string[] args)
    {
        string? game = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return ModOption("undo", args[index]);
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1 || string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: mod undo takes one mod name and --game <folder>.");
            return Usage(2);
        }

        try
        {
            ModUndoReport report = ModInstall.Undo(game, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());

            foreach (ModChange change in report.Changes)
            {
                Console.WriteLine($"  {change.Action,-9} {change.Path} {change.Bytes} bytes (was {change.Was})");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ContentCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: content needs a word: list, add, inspect or remove.");
            return Usage(2);
        }

        return args[0] switch
        {
            "list" => ContentListCommand(args[1..]),
            "add" => ContentAddCommand(args[1..]),
            "inspect" => ContentInspectCommand(args[1..]),
            "remove" => ContentRemoveCommand(args[1..]),
            _ => Unknown($"content {args[0]}"),
        };
    }

    private static int ContentListCommand(string[] args)
    {
        if (!ParseContent(args, "list", 0, out LibraryKind kind, out string root, out bool json, out var operands)) return Usage(2);

        try
        {
            LibraryList list = ContentLibrary.List(root, kind);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(list, JsonOptions));
                return 0;
            }

            Console.WriteLine($"shelf      : {ContentLibrary.Word(kind)}");
            Console.WriteLine($"folder     : {list.Root}");
            Console.WriteLine($"items      : {list.Items.Count} ({list.Files} file(s), {list.Bytes} bytes)");

            foreach (LibraryItem item in list.Items)
            {
                Console.WriteLine($"  {item.Describe()}");
            }

            return 0;
        }
        catch (LibraryException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ContentAddCommand(string[] args)
    {
        if (!ParseContent(args, "add", 1, out LibraryKind kind, out string root, out bool json, out var operands)) return Usage(2);

        try
        {
            LibraryAddResult result = ContentLibrary.Add(root, kind, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                return 0;
            }

            Console.WriteLine(result.Summary);
            return 0;
        }
        catch (LibraryException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ContentInspectCommand(string[] args)
    {
        if (!ParseContent(args, "inspect", 1, out LibraryKind kind, out string root, out bool json, out var operands)) return Usage(2);

        try
        {
            LibraryItemReport report = ContentLibrary.Inspect(root, kind, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                return 0;
            }

            Console.WriteLine($"name       : {report.Item.Name}");
            Console.WriteLine($"folder     : {report.Item.Path}");
            Console.WriteLine($"note       : {report.Item.Note}");
            Console.WriteLine($"files      : {report.Files.Count} ({report.Item.Bytes} bytes)");

            foreach (LibraryFile file in report.Files)
            {
                Console.WriteLine($"  {file.Name,-36} {file.Bytes} bytes");
            }

            if (report.Text is not null)
            {
                Console.WriteLine($"--- {report.TextName} ---");
                Console.WriteLine(report.Text);
            }

            return 0;
        }
        catch (LibraryException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ContentRemoveCommand(string[] args)
    {
        if (!ParseContent(args, "remove", 1, out LibraryKind kind, out string root, out bool json, out var operands)) return Usage(2);

        try
        {
            LibraryRemoveResult result = ContentLibrary.Remove(root, kind, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                return 0;
            }

            Console.WriteLine(result.Summary);
            return 0;
        }
        catch (LibraryException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>Read the words the content commands share: a shelf, a folder and json.</summary>
    private static bool ParseContent(string[] args, string verb, int needed, out LibraryKind kind, out string root, out bool json, out List<string> operands)
    {
        string? word = null;
        string? folder = null;
        json = false;
        operands = [];
        kind = LibraryKind.Packs;
        root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CvrModdingToolkit",
            "content");

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--kind":
                    if (!TryValue(args, ref index, "--kind", out word)) return false;
                    break;
                case "--root":
                    if (!TryValue(args, ref index, "--root", out folder)) return false;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-'))
                    {
                        Unknown($"content {verb} {args[index]}");
                        return false;
                    }

                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != needed)
        {
            Console.Error.WriteLine(needed == 0
                ? $"{ToolName}: content {verb} takes --kind packs|textures|scripts."
                : $"{ToolName}: content {verb} takes one name and --kind packs|textures|scripts.");
            return false;
        }

        if (!string.IsNullOrWhiteSpace(folder)) root = Path.GetFullPath(folder);

        try
        {
            kind = ContentLibrary.Parse(word);
        }
        catch (LibraryException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return false;
        }

        return true;
    }

    private static int ModUninstallCommand(string[] args)
    {
        string? game = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return ModOption("uninstall", args[index]);
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1 || string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: mod uninstall takes one mod name and --game <folder>.");
            return Usage(2);
        }

        try
        {
            IReadOnlyList<ModChange> changes = ModInstall.Remove(game, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { game = Path.GetFullPath(game), name = operands[0], changes }, JsonOptions));
                return 0;
            }

            Console.WriteLine($"removed {operands[0]} from {Path.GetFullPath(game)}");

            foreach (ModChange change in changes)
            {
                Console.WriteLine($"  {change.Action,-9} {change.Path} {change.Bytes} bytes");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static bool IsModError(Exception error) => error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or InvalidOperationException or DirectoryNotFoundException;

    /// <summary>
    /// The packs this build put in the game's packed file folder: one list of them, and one
    /// remove that takes away that one file and says what puts it back.
    /// </summary>
    private static int ModsCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: mods needs a word: list or remove.");
            return Usage(2);
        }

        string action = args[0];
        string? game = null;
        string? name = null;
        bool confirm = false;
        bool json = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--confirm":
                    confirm = true;
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (action == "remove" && name is null)
                    {
                        name = args[index];
                        break;
                    }

                    return Unknown($"mods {action} {args[index]}");
            }
        }

        if (action is not ("list" or "remove"))
        {
            return Unknown($"mods {action}");
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: mods {action} needs --game <folder>, the folder that holds Content/Paks.");
            return Usage(2);
        }

        try
        {
            if (action == "list")
            {
                Deployment.InstalledPaksReport report = Deployment.InstalledPaks.List(game);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        game = report.GameFolder,
                        paks = report.PaksFolder,
                        files = report.Files,
                        count = report.Packs.Count,
                        bytes = report.Bytes,
                        summary = report.Summary(),
                        packs = report.Packs,
                    }, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"game       : {report.GameFolder}");
                Console.WriteLine($"paks       : {report.PaksFolder}");
                Console.WriteLine($"files      : {report.Files} ({report.Packs.Count} from this toolkit)");
                Console.WriteLine($"bytes      : {report.Bytes}");
                Console.WriteLine();

                foreach (Deployment.InstalledPak pack in report.Packs)
                {
                    Console.WriteLine($"  {pack.Name}");
                    Console.WriteLine($"    {pack.Summary()}");
                    Console.WriteLine($"    sha256 {pack.Sha256}");
                }

                Console.WriteLine();
                Console.WriteLine(report.Summary());
                Console.WriteLine(Deployment.InstalledPaks.Undo(report.GameFolder));
                return 0;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                Console.Error.WriteLine($"{ToolName}: mods remove needs the pack's file name, for example ZZZ_toolkit_cvr_text_P.pak.");
                return Usage(2);
            }

            if (!confirm)
            {
                Console.Error.WriteLine(
                    $"{ToolName}: mods remove would remove '{Deployment.PakInstall.CheckName(name)}' from {Deployment.PakInstall.PaksFolder(game)}, " +
                    "and nothing was removed. Add --confirm when it should go.");
                return 2;
            }

            Deployment.PakUndoReport undo = Deployment.InstalledPaks.Remove(game, name);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    game = undo.GameFolder,
                    paks = undo.PaksFolder,
                    file = undo.Name,
                    path = undo.Path,
                    bytes = undo.Bytes,
                    filesBefore = undo.FilesBefore,
                    filesAfter = undo.FilesAfter,
                    summary = undo.Summary(),
                    undo = Deployment.InstalledPaks.Undo(game),
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(undo.Summary());
            Console.WriteLine(Deployment.InstalledPaks.Undo(game));
            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The shipped build's own file list, split into cooked packages and stored files: the
    /// stored ones are the only files a pak can replace.
    /// </summary>
    private static int StoredCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: stored needs a word: list.");
            return Usage(2);
        }

        string? install = null;
        bool json = false;
        var rest = new List<string>();

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--install":
                    if (!TryValue(args, ref index, "--install", out install)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    return Unknown($"stored {args[0]} {args[index]}");
            }
        }

        if (args[0] != "list" || string.IsNullOrWhiteSpace(install))
        {
            Console.Error.WriteLine($"{ToolName}: stored list needs --install <folder>, the folder that holds the game's own folder.");
            return Usage(2);
        }

        try
        {
            Deployment.ShippedInventory inventory = Deployment.ShippedFiles.Scan(install);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    install = inventory.InstallFolder,
                    files = inventory.Files.Count,
                    stored = inventory.Stored.Count,
                    cooked = inventory.Cooked.Count,
                    kinds = inventory.ByKind,
                    png = inventory.StoredWith("png"),
                    svg = inventory.StoredWith("svg"),
                    font = inventory.StoredWith("ttf") + inventory.StoredWith("ufont"),
                    locres = inventory.StoredWith("locres"),
                    items = inventory.Stored,
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine($"install    : {inventory.InstallFolder}");
            Console.WriteLine($"files      : {inventory.Files.Count}");
            Console.WriteLine($"cooked     : {inventory.Cooked.Count} packages");
            Console.WriteLine($"stored     : {inventory.Stored.Count} files");
            Console.WriteLine($"png/svg    : {inventory.StoredWith("png")}/{inventory.StoredWith("svg")}");
            Console.WriteLine($"fonts      : {inventory.StoredWith("ttf") + inventory.StoredWith("ufont")}");
            Console.WriteLine($"locres     : {inventory.StoredWith("locres")}");
            Console.WriteLine();

            foreach (Deployment.ShippedFile file in inventory.Stored)
            {
                Console.WriteLine($"  {file.Path}");
            }

            Console.WriteLine();
            Console.WriteLine(inventory.Summary());
            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The game's text: what the locres holds, and one string changed into a pak that
    /// mounts after the game's own, read back and compared byte for byte.
    /// </summary>
    private static int TextCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: text needs a word: list or pak.");
            return Usage(2);
        }

        string word = args[0];
        string? project = null;
        string? like = null;
        string? key = null;
        string? value = null;
        string? pak = null;
        bool json = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--project":
                    if (!TryValue(args, ref index, "--project", out project)) return Usage(2);
                    break;
                case "--like":
                    if (!TryValue(args, ref index, "--like", out like)) return Usage(2);
                    break;
                case "--key":
                    if (!TryValue(args, ref index, "--key", out key)) return Usage(2);
                    break;
                case "--value":
                    if (!TryValue(args, ref index, "--value", out value)) return Usage(2);
                    break;
                case "--pak":
                    if (!TryValue(args, ref index, "--pak", out pak)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    return Unknown($"text {word} {args[index]}");
            }
        }

        if (string.IsNullOrWhiteSpace(project))
        {
            Console.Error.WriteLine($"{ToolName}: text {word} needs --project <folder>, the folder that holds Content/Localization.");
            return Usage(2);
        }

        try
        {
            if (word == "list")
            {
                IReadOnlyList<LocresEntry> entries = Deployment.TextPak.Find(project, like);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(entries, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"texts      : {entries.Count}");

                foreach (LocresEntry entry in entries.Take(40))
                {
                    Console.WriteLine($"  {entry.Namespace}.{entry.Key}: {entry.Value.Replace('\n', ' ')}");
                }

                return 0;
            }

            if (word == "pak")
            {
                if (string.IsNullOrWhiteSpace(key) || value is null || string.IsNullOrWhiteSpace(pak))
                {
                    Console.Error.WriteLine($"{ToolName}: text pak needs --key, --value and --pak.");
                    return Usage(2);
                }

                Deployment.TextPakReport report = Deployment.TextPak.Override(project, key, value, pak);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
                    return report.Proven ? 0 : 1;
                }

                Console.WriteLine($"key        : {report.Namespace}.{report.Key}");
                Console.WriteLine($"old        : {report.OldValue}");
                Console.WriteLine($"new        : {report.NewValue}");
                Console.WriteLine($"locres     : {report.LocresBytesBefore} -> {report.LocresBytesAfter} bytes, {report.LocresOut}");
                Console.WriteLine($"pak        : {report.PakPath}, {report.PakBytes} bytes, sha256 {report.PakSha256}");
                Console.WriteLine($"mount      : {report.MountPoint}, {report.PakEntries} entry");
                Console.WriteLine($"entry      : {report.EntryPath}, {report.EntryBytes} bytes, sha256 {report.EntrySha256}");
                Console.WriteLine($"entry same : {report.EntryMatches}");
                Console.WriteLine($"reads back : {report.KeyReadsBack}");
                Console.WriteLine($"summary    : {report.Summary}");

                return report.Proven ? 0 : 1;
            }

            return Unknown($"text {word}");
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// The art of a source project: every texture with whether it keeps a PNG, one PNG cut
    /// out of its package, and a same-size replacement written to a copy.
    /// </summary>
    private static int ArtCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: art needs a word: list, show or replace.");
            return Usage(2);
        }

        string word = args[0];
        string? game = null;
        string? file = null;
        string? folder = null;
        string? png = null;
        string? output = null;
        bool json = false;

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--file":
                    if (!TryValue(args, ref index, "--file", out file)) return Usage(2);
                    break;
                case "--folder":
                    if (!TryValue(args, ref index, "--folder", out folder)) return Usage(2);
                    break;
                case "--png":
                    if (!TryValue(args, ref index, "--png", out png)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    return Unknown($"art {word} {args[index]}");
            }
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: art {word} needs --game <folder>.");
            return Usage(2);
        }

        try
        {
            switch (word)
            {
                case "list":
                {
                    IReadOnlyList<SourceTexture> textures = TextureArt.Scan(game, folder);
                    int withPng = textures.Count(texture => texture.HasPng);

                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            game = System.IO.Path.GetFullPath(game),
                            count = textures.Count,
                            withPng,
                            withoutPng = textures.Count - withPng,
                            textures,
                        }, JsonOptions));
                        return 0;
                    }

                    Console.WriteLine($"textures   : {textures.Count}");
                    Console.WriteLine($"with a PNG : {withPng}");
                    Console.WriteLine($"no PNG     : {textures.Count - withPng}");

                    foreach (SourceTexture texture in textures.Take(20))
                    {
                        Console.WriteLine($"  {texture.Describe()}");
                    }

                    return 0;
                }

                case "show":
                {
                    if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(output))
                    {
                        Console.Error.WriteLine($"{ToolName}: art show needs --file and --out.");
                        return Usage(2);
                    }

                    PngImage image = TextureArt.Read(game, file);
                    File.WriteAllBytes(output, image.Bytes);

                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            game = System.IO.Path.GetFullPath(game),
                            file,
                            width = image.Width,
                            height = image.Height,
                            bytes = image.Bytes.Length,
                            sha256 = Convert.ToHexString(SHA256.HashData(image.Bytes)).ToLowerInvariant(),
                            out_ = System.IO.Path.GetFullPath(output),
                        }, JsonOptions));
                        return 0;
                    }

                    Console.WriteLine($"file       : {file}");
                    Console.WriteLine($"size       : {image.Width} × {image.Height}");
                    Console.WriteLine($"bytes      : {image.Bytes.Length}");
                    Console.WriteLine($"sha256     : {Convert.ToHexString(SHA256.HashData(image.Bytes)).ToLowerInvariant()}");
                    Console.WriteLine($"out        : {System.IO.Path.GetFullPath(output)}");

                    return 0;
                }

                case "replace":
                {
                    if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(png) || string.IsNullOrWhiteSpace(output))
                    {
                        Console.Error.WriteLine($"{ToolName}: art replace needs --file, --png and --out.");
                        return Usage(2);
                    }

                    TextureReplaceResult result = TextureArt.Replace(game, file, File.ReadAllBytes(png), output);

                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
                        return result.Proven ? 0 : 1;
                    }

                    Console.WriteLine(result.Summary());
                    Console.WriteLine($"bytes      : {result.BytesBefore} → {result.BytesAfter}");
                    Console.WriteLine($"same size  : {result.SameSize}");
                    Console.WriteLine($"rest same  : {result.RestUnchanged}");
                    Console.WriteLine($"read back  : {result.ReadsBack}");
                    Console.WriteLine($"out        : {result.Output}");
                    Console.WriteLine($"sha256     : {result.Sha256}");

                    return result.Proven ? 0 : 1;
                }

                default:
                    return Unknown($"art {word}");
            }
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// What one executable asks a DLL for, and which DLLs it names. A library linked into
    /// the file shows no library, which is how linked-in Oodle is told from a shipped DLL.
    /// </summary>
    private static int ExeCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: exe needs a word: imports.");
            return Usage(2);
        }

        if (args[0] != "imports")
        {
            return Unknown($"exe {args[0]}");
        }

        bool json = false;
        var operands = new List<string>();

        for (int index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"exe imports {args[index]}");
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: exe imports takes one file.");
            return Usage(2);
        }

        try
        {
            PeImportReport report = PeImports.Read(operands[0]);
            string[] oodle = report.Imports
                .Where(item => item.Name.Contains("oodle", StringComparison.OrdinalIgnoreCase) || item.Library.Contains("oo2core", StringComparison.OrdinalIgnoreCase))
                .Select(item => $"{item.Library}!{item.Name}")
                .ToArray();

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = report.Path,
                    is64Bit = report.Is64Bit,
                    libraries = report.Libraries,
                    imports = report.Imports,
                    oodle,
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"file       : {report.Path}");
            Console.WriteLine($"64 bit     : {report.Is64Bit}");

            foreach (string library in report.Libraries)
            {
                Console.WriteLine($"  {library}: {report.Imports.Count(item => item.Library.Equals(library, StringComparison.OrdinalIgnoreCase))} name(s)");
            }

            Console.WriteLine(oodle.Length == 0
                ? "Oodle      : no import from an Oodle library, and no library whose name holds oo2core"
                : $"Oodle      : {oodle.Length} import(s): {string.Join(", ", oodle.Take(10))}");

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// What the game's own container holds: every file with its offset, its compressed and
    /// uncompressed size and its codec, read from the table and no block decoded.
    /// </summary>
    private static int IoStoreCommand(string[] args)
    {
        string? find = null;
        string? output = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--find":
                    if (!TryValue(args, ref index, "--find", out find)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"iostore {args[index]}");
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: iostore takes one .utoc file.");
            return Usage(2);
        }

        try
        {
            IoStoreReport report = IoStore.Read(operands[0]);

            if (!string.IsNullOrWhiteSpace(find) && !string.IsNullOrWhiteSpace(output))
            {
                byte[] bytes = IoStore.ReadFile(report, find);
                File.WriteAllBytes(output, bytes);

                Console.WriteLine($"pak        : {report.Path}");
                Console.WriteLine($"entry      : {find}");
                Console.WriteLine($"bytes      : {bytes.Length}");
                Console.WriteLine($"sha256     : {Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()}");
                Console.WriteLine($"first 32   : {Convert.ToHexString(bytes.AsSpan(0, Math.Min(32, bytes.Length))).ToLowerInvariant()}");
                Console.WriteLine($"out        : {System.IO.Path.GetFullPath(output)}");
                return 0;
            }

            IoStoreEntry[] found = string.IsNullOrWhiteSpace(find)
                ? report.Entries.ToArray()
                : report.Entries.Where(item => item.Path.Contains(find, StringComparison.OrdinalIgnoreCase)).ToArray();

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = report.Path,
                    container = report.ContainerPath,
                    containerBytes = report.ContainerBytes,
                    version = report.Version,
                    mountPoint = report.MountPoint,
                    chunks = report.Chunks,
                    blocks = report.Blocks,
                    methods = report.MethodNames,
                    entries = found,
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"file       : {report.Path}");
            Console.WriteLine($"container  : {report.ContainerPath} ({report.ContainerBytes} bytes)");
            Console.WriteLine($"mount      : {report.MountPoint}");
            Console.WriteLine($"files      : {report.Entries.Count}");
            Console.WriteLine($"found      : {found.Length}");

            foreach (IoStoreEntry entry in found.Take(20))
            {
                Console.WriteLine($"  {entry.Path} chunk {entry.Chunk}, {entry.Length} bytes, place {entry.Offset} (not a .ucas position)");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Choice B of the install: the pack a mod ships goes into the game's Content/Paks as
    /// one new file, and comes out again the same way. Nothing of the game's own is
    /// written or removed, and CVR-Windows.pak is never rebuilt.
    /// </summary>
    private static int PaksCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: paks needs a word: install or undo.");
            return Usage(2);
        }

        return args[0] switch
        {
            "build" => PaksBuildCommand(args[1..]),
            "show" => PaksShowCommand(args[1..]),
            "install" => PaksInstallCommand(args[1..]),
            "undo" => PaksUndoCommand(args[1..]),
            _ => Unknown($"paks {args[0]}"),
        };
    }

    /// <summary>
    /// Read any pak this build can read, list what it holds, and take one file out of it
    /// when it is stored or compressed with a codec this build holds. A file the game
    /// compressed with Oodle is refused with the codec's name.
    /// </summary>
    private static int PaksShowCommand(string[] args)
    {
        string? entry = null;
        string? output = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--entry":
                    if (!TryValue(args, ref index, "--entry", out entry)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"paks show {args[index]}");
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: paks show takes one pak.");
            return Usage(2);
        }

        try
        {
            PakReport report = PakFile.Read(operands[0]);

            if (!string.IsNullOrWhiteSpace(entry) && !string.IsNullOrWhiteSpace(output))
            {
                string wanted = PakFile.CheckPath(entry);
                Cvr.Core.Deploy.PakEntry found = report.Entries.FirstOrDefault(item => item.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException($"{System.IO.Path.GetFileName(report.Path)} holds no '{wanted}'.");
                byte[] bytes = PakFile.ReadEntry(report.Path, found.Path, report);
                File.WriteAllBytes(output, bytes);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        pak = report.Path,
                        entry = found.Path,
                        codec = found.Codec.Length == 0 ? "stored" : found.Codec,
                        storedBytes = found.Bytes,
                        bytes = bytes.Length,
                        sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                        outPath = System.IO.Path.GetFullPath(output),
                    }, JsonOptions));
                    return 0;
                }

                Console.WriteLine($"pak        : {report.Path}");
                Console.WriteLine($"entry      : {found.Path}");
                Console.WriteLine($"codec      : {(found.Codec.Length == 0 ? "stored" : found.Codec)}");
                Console.WriteLine($"stored     : {found.Bytes} bytes at {found.Offset}");
                Console.WriteLine($"bytes      : {bytes.Length}");
                Console.WriteLine($"sha256     : {Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()}");
                Console.WriteLine($"out        : {System.IO.Path.GetFullPath(output)}");
                return 0;
            }

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = report.Path,
                    version = report.Version,
                    mountPoint = report.MountPoint,
                    bytes = report.Bytes,
                    sha256 = report.Sha256,
                    entries = report.Entries,
                    summary = report.Summary(),
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"version    : {report.Version}");
            Console.WriteLine($"mount      : {report.MountPoint}");

            foreach (Cvr.Core.Deploy.PakEntry item in report.Entries)
            {
                Console.WriteLine($"  {item.Path} at {item.Offset}, {item.Bytes} bytes, {(item.Codec.Length == 0 ? "stored" : item.Codec)}");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Build a real engine pak, version 11, with the mount point the game uses and every
    /// file stored. The engine mounts it from Content/Paks when it is installed there.
    /// </summary>
    private static int PaksBuildCommand(string[] args)
    {
        string? output = null;
        bool json = false;
        var files = new List<string>();
        var names = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--file":
                    if (!TryValue(args, ref index, "--file", out string? file)) return Usage(2);
                    files.Add(file!);
                    break;
                case "--as":
                    if (!TryValue(args, ref index, "--as", out string? name)) return Usage(2);
                    names.Add(name!);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"paks build {args[index]}");
                    Console.Error.WriteLine($"{ToolName}: paks build takes --file, --as and --out, and no bare word '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (string.IsNullOrWhiteSpace(output) || files.Count == 0 || files.Count != names.Count)
        {
            Console.Error.WriteLine($"{ToolName}: paks build needs --out, and one --file with one --as for each file.");
            return Usage(2);
        }

        try
        {
            var sources = new List<PakSource>();

            for (int index = 0; index < files.Count; index++)
            {
                if (!File.Exists(files[index]))
                {
                    Console.Error.WriteLine($"{ToolName}: there is no file at '{files[index]}', so nothing was packed.");
                    return 1;
                }

                sources.Add(new PakSource(names[index], File.ReadAllBytes(files[index])));
            }

            PakReport report = PakFile.Build(output, sources);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = report.Path,
                    version = report.Version,
                    mountPoint = report.MountPoint,
                    bytes = report.Bytes,
                    sha256 = report.Sha256,
                    entries = report.Entries,
                    summary = report.Summary(),
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"file       : {report.Path}");
            Console.WriteLine($"version    : {report.Version}");
            Console.WriteLine($"mount      : {report.MountPoint}");

            foreach (Cvr.Core.Deploy.PakEntry entry in report.Entries)
            {
                Console.WriteLine($"  {entry.Path} at {entry.Offset}, {entry.Bytes} bytes, sha256 {entry.Sha256}");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int PaksInstallCommand(string[] args)
    {
        string? game = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"paks install {args[index]}");
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1 || string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: paks install takes one pack and --game <folder>.");
            return Usage(2);
        }

        try
        {
            PakInstallReport report = PakInstall.Install(operands[0], game);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    game = report.GameFolder,
                    paks = report.PaksFolder,
                    name = report.Name,
                    path = report.Path,
                    source = report.Source,
                    version = report.Version,
                    mountPoint = report.MountPoint,
                    bytes = report.Bytes,
                    sha256 = report.Sha256,
                    unchanged = report.Unchanged,
                    entries = report.Entries,
                    summary = report.Summary(),
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"game       : {report.GameFolder}");
            Console.WriteLine($"paks       : {report.PaksFolder}");
            Console.WriteLine($"file       : {report.Path}");
            Console.WriteLine($"version    : {report.Version}");
            Console.WriteLine($"mount      : {report.MountPoint}");
            Console.WriteLine($"bytes      : {report.Bytes}");
            Console.WriteLine($"sha256     : {report.Sha256}");

            foreach (Cvr.Core.Deploy.PakEntry entry in report.Entries)
            {
                Console.WriteLine($"  {entry.Path} at {entry.Offset}, {entry.Bytes} bytes");
            }

            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int PaksUndoCommand(string[] args)
    {
        string? game = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (args[index].StartsWith('-')) return Unknown($"paks undo {args[index]}");
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1 || string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: paks undo takes one file name and --game <folder>.");
            return Usage(2);
        }

        try
        {
            PakUndoReport report = PakInstall.Undo(game, operands[0]);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    game = report.GameFolder,
                    paks = report.PaksFolder,
                    name = report.Name,
                    path = report.Path,
                    bytes = report.Bytes,
                    filesBefore = report.FilesBefore,
                    filesAfter = report.FilesAfter,
                    summary = report.Summary(),
                }, JsonOptions));
                return 0;
            }

            Console.WriteLine(report.Summary());
            Console.WriteLine($"removed    : {report.Path}");
            return 0;
        }
        catch (Exception error) when (IsModError(error))
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
    }

    private static int ModOption(string command, string option)
    {
        Console.Error.WriteLine($"{ToolName}: unknown mod {command} option '{option}'.");
        return Usage(2);
    }

    private static int ServeCommand(string[] args)
    {
        string? game = null;
        string? ui = null;
        int port = 1747;
        bool open = true;
        string? state = null;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--ui":
                    if (!TryValue(args, ref index, "--ui", out ui)) return Usage(2);
                    break;
                case "--port":
                    if (!TryValue(args, ref index, "--port", out string? number) || !int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out port))
                    {
                        Console.Error.WriteLine($"{ToolName}: --port needs a number, for example 1747.");
                        return Usage(2);
                    }

                    break;
                case "--state":
                    if (!TryValue(args, ref index, "--state", out state)) return Usage(2);
                    break;
                case "--no-open":
                    open = false;
                    break;
                default:
                    Console.Error.WriteLine($"{ToolName}: unknown serve option '{args[index]}'.");
                    return Usage(2);
            }
        }

        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        string uiFolder = ui ?? Path.Combine(AppContext.BaseDirectory, "ui");

        if (!File.Exists(Path.Combine(uiFolder, "index.html")))
        {
            Console.Error.WriteLine($"{ToolName}: no page at {uiFolder}.");
            Console.Error.WriteLine($"{ToolName}: build the UI with: cd ui && npm install && npm run build");
            return 1;
        }

        string url = $"http://127.0.0.1:{port}";

        try
        {
            var app = CvrServer.Create(new ServerOptions(registry!, pool!, game, uiFolder, port, state));
            app.Start();

            Console.WriteLine($"{ToolName} {VersionText()} - local server");
            Console.WriteLine($"page       : {url}");
            Console.WriteLine($"api        : {url}/api/health");

            if (game is not null)
            {
                Console.WriteLine($"game       : {Path.GetFullPath(game)}");
            }

            Console.WriteLine("stop       : Ctrl+C");

            if (open) TryOpenBrowser(url);

            app.WaitForShutdown();
            return 0;
        }
        catch (SessionException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot start the server on {url}: {error.Message}");
            return 1;
        }
        catch (InvalidOperationException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot start the server on {url}: {error.Message}");
            return 1;
        }
    }

    private static void TryOpenBrowser(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"{ToolName}: could not open a browser: {error.Message}");
        }
    }

    private static string VersionText()
    {
        var attribute = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string text = attribute?.InformationalVersion ?? "0.0.0";
        int build = text.IndexOf('+', StringComparison.Ordinal);
        return build < 0 ? text : text[..build];
    }

    private static int LayoutCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: layout needs a subcommand: info, write, export, import, validate, diff, move, duplicate, add, remove or save");
            return Usage(2);
        }

        return args[0] switch
        {
            "info" => InfoCommand(args[1..]),
            "write" => WriteCommand(args[1..]),
            "export" => ExportCommand(args[1..]),
            "import" => ImportCommand(args[1..]),
            "validate" => ValidateCommand(args[1..]),
            "diff" => DiffCommand(args[1..]),
            "move" => EditCommand(args[1..], "move"),
            "duplicate" => EditCommand(args[1..], "duplicate"),
            "add" => EditCommand(args[1..], "add"),
            "remove" => EditCommand(args[1..], "remove"),
            "save" => EditCommand(args[1..], "save"),
            "pair" => EditCommand(args[1..], "pair"),
            "set" => SetCommand(args[1..]),
            "install" => InstallMapCommand(args[1..]),
            "new" => NewCommand(args[1..]),
            _ => UnknownLayout(args[0]),
        };
    }

    private static int InfoCommand(string[] args)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        string[] operands = args.Where(argument => !string.Equals(argument, "--json", StringComparison.Ordinal)).ToArray();

        if (operands.Length != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout info takes exactly one file.");
            return Usage(2);
        }

        string path = operands[0];

        try
        {
            Layout layout = CvrLayoutReader.Read(path);
            if (json) PrintJson(layout);
            else PrintText(layout);
            return 0;
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {path}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {path}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {path}: access denied");
            return 1;
        }
    }

    private static int WriteCommand(string[] args)
    {
        if (!TryReadInputAndOut(args, "layout write", out string? input, out string? output, out bool json, out _)) return 2;

        byte[] source;
        Layout layout;

        try
        {
            source = File.ReadAllBytes(input!);
            layout = CvrLayoutReader.Read(source, input!);
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {input}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {input}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {input}: access denied");
            return 1;
        }

        if (!TryBackup(output!, out BackupRecord? backup)) return 1;
        if (!TryWrite(layout, output!)) return 1;

        byte[] written = File.ReadAllBytes(output!);
        string sourceHash = Hash(source);
        string writtenHash = Hash(written);
        bool identical = source.AsSpan().SequenceEqual(written);

        if (json)
        {
            var payload = new
            {
                input = Path.GetFullPath(input!),
                output = Path.GetFullPath(output!),
                rooms = layout.RoomCount,
                bytes = written.Length,
                backup = backup is null ? (object?)null : new { path = backup.Path, sha256 = backup.Sha256 },
                sha256Input = sourceHash,
                sha256Output = writtenHash,
                identical,
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"input      : {Path.GetFullPath(input!)}");
        Console.WriteLine($"output     : {Path.GetFullPath(output!)}");

        if (backup is not null)
        {
            Console.WriteLine($"backup     : {backup.Path} sha256 {backup.Sha256}");
        }

        Console.WriteLine($"rooms      : {layout.RoomCount}");
        Console.WriteLine($"bytes      : {written.Length}");
        Console.WriteLine($"sha256 in  : {sourceHash}");
        Console.WriteLine($"sha256 out : {writtenHash}");
        Console.WriteLine($"identical  : {(identical ? "yes" : "no")}");
        return 0;
    }

    private static int ExportCommand(string[] args)
    {
        if (!TryReadInputAndOut(args, "layout export", out string? input, out string? output, out bool json, out _)) return 2;
        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        Layout layout;

        try
        {
            layout = CvrLayoutReader.Read(input!);
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {input}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {input}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {input}: access denied");
            return 1;
        }

        ConversionReport report = ProjectConverter.FromLayout(layout, registry!, pool);

        if (!report.CanWrite)
        {
            Console.Error.WriteLine($"{ToolName}: {report.Problems.Count} room(s) in {Path.GetFileName(input!)} could not be placed, so nothing was written.");
            foreach (ProjectProblem problem in report.Problems)
            {
                Console.Error.WriteLine($"{ToolName}:   {problem.RoomName} at ({problem.X}, {problem.Z}): {problem.Reason}");
            }

            return 1;
        }

        try
        {
            ProjectJson.Write(report.Project, output!);
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {output}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: access denied");
            return 1;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: {error.Message}");
            return 1;
        }

        Dictionary<string, int> reserved = ReservedAreas(report.Project, registry!);

        if (json)
        {
            var payload = new
            {
                input = Path.GetFullPath(input!),
                output = Path.GetFullPath(output!),
                rooms = report.Project.RoomCount,
                saveRooms = report.Project.SaveRoomCount,
                areas = report.Project.Areas.ToDictionary(area => area.Area, area => area.Rooms),
                roomsWithDetails = report.RoomsWithDetails,
                roomsWithoutDetails = report.RoomsWithoutDetails,
                reservedAreas = reserved,
                problems = Array.Empty<string>(),
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"input      : {Path.GetFullPath(input!)}");
        Console.WriteLine($"output     : {Path.GetFullPath(output!)}");
        Console.WriteLine($"rooms      : {report.Project.RoomCount}");
        Console.WriteLine($"save rooms : {report.Project.SaveRoomCount}");
        Console.WriteLine($"areas      : {JoinAreas(report.Project)}");
        Console.WriteLine($"details    : {report.RoomsWithDetails} of {report.Project.RoomCount} rooms have base map data");

        if (report.RoomsWithoutDetails.Count > 0)
        {
            Console.WriteLine($"without    : {JoinCap(report.RoomsWithoutDetails)} (not in the base map)");
        }

        if (reserved.Count > 0)
        {
            Console.WriteLine($"reserved   : {string.Join(", ", reserved.Select(pair => $"{pair.Key} {pair.Value}"))} (codes the game does not use yet)");
        }

        Console.WriteLine("problems   : none");
        return 0;
    }

    private static int ImportCommand(string[] args)
    {
        if (!TryReadInputAndOut(args, "layout import", out string? input, out string? output, out bool json, out bool force)) return 2;
        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        Project project;

        try
        {
            project = ProjectJson.Read(input!, registry!);
        }
        catch (ProjectFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {input}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {input}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {input}: access denied");
            return 1;
        }

        Layout layout = ProjectConverter.ToLayout(project);
        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(project), registry!, pool);

        if (report.HasErrors && !force)
        {
            Console.Error.WriteLine($"{ToolName}: {Path.GetFileName(input!)} has {report.ErrorCount} error(s), so nothing was written. Use --force to write it anyway.");
            PrintFindings(report, Console.Error);
            return 1;
        }

        if (!TryBackup(output!, out BackupRecord? backup)) return 1;
        if (!TryWrite(layout, output!)) return 1;

        byte[] written = File.ReadAllBytes(output!);

        if (json)
        {
            var payload = new
            {
                input = Path.GetFullPath(input!),
                output = Path.GetFullPath(output!),
                rooms = layout.RoomCount,
                saveRooms = layout.SaveRoomCount,
                bytes = written.Length,
                backup = backup is null ? (object?)null : new { path = backup.Path, sha256 = backup.Sha256 },
                errors = report.ErrorCount,
                warnings = report.WarningCount,
                sha256 = Hash(written),
                areas = layout.Areas.ToDictionary(area => area.Area, area => area.Rooms),
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"input      : {Path.GetFullPath(input!)}");
        Console.WriteLine($"output     : {Path.GetFullPath(output!)}");

        if (backup is not null)
        {
            Console.WriteLine($"backup     : {backup.Path} sha256 {backup.Sha256}");
        }

        Console.WriteLine($"rooms      : {layout.RoomCount}");
        Console.WriteLine($"save rooms : {layout.SaveRoomCount}");
        Console.WriteLine($"validation : {DescribeResult(report)}");
        Console.WriteLine($"areas      : {JoinAreas(layout)}");
        Console.WriteLine($"bytes      : {written.Length}");
        Console.WriteLine($"sha256     : {Hash(written)}");
        PrintFindings(report, Console.Out);
        return 0;
    }

    private static int IndexCommand(string[] args)
    {
        if (args.Length == 0 || !string.Equals(args[0], "build", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"{ToolName}: index needs a subcommand: build <game-folder>");
            return Usage(2);
        }

        bool json = args.Contains("--json", StringComparer.Ordinal);
        bool refresh = args.Contains("--refresh", StringComparer.Ordinal);
        string[] operands = args[1..]
            .Where(argument => !string.Equals(argument, "--json", StringComparison.Ordinal)
                && !string.Equals(argument, "--refresh", StringComparison.Ordinal))
            .ToArray();

        if (operands.Length != 1)
        {
            Console.Error.WriteLine($"{ToolName}: index build takes one game folder.");
            return Usage(2);
        }

        if (!TryLoadData(out _, out RoomPool? pool)) return 1;

        CachedIndex result;

        try
        {
            result = ContentIndexCache.LoadOrBuild(operands[0], refresh);
        }
        catch (DirectoryNotFoundException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read the game folder {operands[0]}: access denied");
            return 1;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read the game folder {operands[0]}: {error.Message}");
            return 1;
        }

        ContentIndex index = result.Index;
        List<string> withoutPackage = pool!.Rooms
            .Where(room => !index.HasPackageFor(room.Name))
            .Select(room => room.Name.Text)
            .ToList();
        long cacheBytes = ContentIndexCache.SizeOf(result.CachePath);

        if (json)
        {
            var payload = new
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
                roomsWithoutPackage = withoutPackage,
                unusedPackages = index.UnusedPackages,
                cached = result.FromCache,
                milliseconds = (long)result.Elapsed.TotalMilliseconds,
                cache = result.CachePath,
                cacheBytes,
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine($"game        : {index.GameFolder}");
        Console.WriteLine($"build stamp : {index.Stamp}");
        Console.WriteLine($"packages    : {index.PackageCount}");
        Console.WriteLine($"rooms       : {index.Rooms.Count}");
        Console.WriteLine($"areas       : {string.Join(", ", index.Areas.Select(area => $"{area.Code} {area.Rooms}"))}");
        Console.WriteLine($"data tables : {index.DataTables.Count}");
        Console.WriteLine($"structs     : {index.Structs.Count}");
        Console.WriteLine($"music       : {index.Music.Count}");
        Console.WriteLine($"rooms with no package : {(withoutPackage.Count == 0 ? "none" : JoinCap(withoutPackage))}");
        Console.WriteLine($"packages no room uses : {(index.UnusedPackages.Count == 0 ? "none" : string.Join(", ", index.UnusedPackages))}");
        Console.WriteLine($"time        : {result.Elapsed.TotalMilliseconds:F0} ms ({(result.FromCache ? "cache" : "built")})");
        Console.WriteLine($"cache       : {result.CachePath} ({cacheBytes / 1024.0:F1} KB)");
        return 0;
    }

    private static int AreasCommand(string[] args)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);

        if (args.Any(argument => !string.Equals(argument, "--json", StringComparison.Ordinal)))
        {
            Console.Error.WriteLine($"{ToolName}: areas takes no arguments except --json.");
            return Usage(2);
        }

        if (!TryLoadData(out AreaRegistry? registry, out _)) return 1;

        int shipped = registry!.Shipped.Count();
        int reserved = registry.Reserved.Count();

        if (json)
        {
            var payload = new
            {
                shipped,
                reserved,
                areas = registry.Areas.Select(area => new
                {
                    code = area.Code,
                    hex = area.Hex,
                    shipped = area.InShippedGame,
                    rooms = area.ShippedRooms,
                }),
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        Console.WriteLine("area  colour   shipped  rooms in the game");
        foreach (AreaDefinition area in registry.Areas)
        {
            Console.WriteLine($"{area.Code}   {area.Hex}  {(area.InShippedGame ? "yes    " : "no     ")}  {area.ShippedRooms}");
        }

        Console.WriteLine();
        Console.WriteLine($"{shipped} of {registry.Areas.Count} area codes are in the shipped game; {reserved} are reserved for areas it does not have yet.");
        return 0;
    }

    /// <summary>
    /// Installs a layout file into a game folder's Maps folder, the place the game reads
    /// when it runs. The file it replaces is kept as a backup, and the read-back is shown.
    /// </summary>
    private static int InstallMapCommand(string[] args)
    {
        string? game = null;
        string? name = null;
        bool force = false;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--name":
                    if (!TryValue(args, ref index, "--name", out name)) return Usage(2);
                    break;
                case "--force":
                    force = true;
                    break;
                default:
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout install takes one layout file, for example MAP_000.cvr.");
            return Usage(2);
        }

        if (string.IsNullOrWhiteSpace(game))
        {
            Console.Error.WriteLine($"{ToolName}: layout install needs --game <folder>, the folder that holds Maps.");
            return Usage(2);
        }

        string input = operands[0];

        try
        {
            byte[] bytes = File.ReadAllBytes(input);
            Layout layout = CvrLayoutReader.Read(bytes, input);
            string fileName = string.IsNullOrWhiteSpace(name) ? System.IO.Path.GetFileName(input) : name;
            InstallReport install = GameInstall.Install(game, bytes, fileName, layout.RoomCount);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(install, JsonOptions));
                return 0;
            }

            Console.WriteLine($"game       : {install.GameFolder}");
            Console.WriteLine($"file       : {install.FileName}");
            Console.WriteLine($"bytes      : {install.Bytes}");
            Console.WriteLine($"rooms      : {install.Rooms}");
            Console.WriteLine($"sha256     : {install.Sha256}");
            Console.WriteLine($"unchanged  : {install.Unchanged}");
            Console.WriteLine($"backup     : {(install.Backup is null ? "none, the file was not there" : $"{install.Backup.Path} ({install.Backup.Bytes} bytes, sha256 {install.Backup.Sha256})")}");
            Console.WriteLine($"summary    : {install.Summary()}");

            _ = force;
            return 0;
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {input}");
            return 1;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: the install did not complete: {error.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Moves one room in a run layout file and writes a copy: the file the game reads,
    /// edited in place, with every other byte proved equal and the copy read back.
    /// </summary>
    private static int SetCommand(string[] args)
    {
        string? room = null;
        string? output = null;
        int? x = null;
        int? z = null;
        bool json = false;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--x":
                    if (!TryValue(args, ref index, "--x", out string? xText)
                        || !int.TryParse(xText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int xValue)) return Usage(2);
                    x = xValue;
                    break;
                case "--z":
                    if (!TryValue(args, ref index, "--z", out string? zText)
                        || !int.TryParse(zText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int zValue)) return Usage(2);
                    z = zValue;
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                default:
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout set takes one layout file, for example MAP_000.cvr.");
            return Usage(2);
        }

        if (string.IsNullOrWhiteSpace(room) || x is null || z is null || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine($"{ToolName}: layout set needs --room, --x, --z and --out.");
            return Usage(2);
        }

        string input = operands[0];

        if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"{ToolName}: layout set writes a copy, so --out must be another path than {input}.");
            return 1;
        }

        try
        {
            byte[] before = File.ReadAllBytes(input);
            Layout layout = CvrLayoutReader.Read(before, input);
            Room? original = layout.Rooms.FirstOrDefault(candidate => string.Equals(candidate.Name, room, StringComparison.Ordinal));
            Layout moved = CvrLayoutWriter.Move(layout, room, x.Value, z.Value);
            byte[] after = CvrLayoutWriter.Write(moved);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllBytes(output, after);

            Layout back = CvrLayoutReader.Read(File.ReadAllBytes(output), output);
            Room? placed = back.Rooms.FirstOrDefault(candidate => string.Equals(candidate.Name, room, StringComparison.Ordinal));

            bool sameLength = before.Length == after.Length;
            int changed = 0;
            int firstChanged = -1;

            for (int index = 0; index < Math.Min(before.Length, after.Length); index++)
            {
                if (before[index] != after[index])
                {
                    changed++;
                    if (firstChanged < 0) firstChanged = index;
                }
            }

            bool othersSame = back.RoomCount == layout.RoomCount && back.Rooms
                .Where(candidate => !string.Equals(candidate.Name, room, StringComparison.Ordinal))
                .Select(candidate => (candidate.Name, candidate.X, candidate.Z, candidate.SaveRoom))
                .SequenceEqual(layout.Rooms
                    .Where(candidate => !string.Equals(candidate.Name, room, StringComparison.Ordinal))
                    .Select(candidate => (candidate.Name, candidate.X, candidate.Z, candidate.SaveRoom)));

            bool readsBack = placed is not null && placed.X == x.Value && placed.Z == z.Value;

            string hashIn = Convert.ToHexString(SHA256.HashData(before)).ToLowerInvariant();
            string hashOut = Convert.ToHexString(SHA256.HashData(after)).ToLowerInvariant();

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    file = Path.GetFullPath(input),
                    out_ = Path.GetFullPath(output),
                    room,
                    from = original is null ? null : new { x = original.X, z = original.Z },
                    to = new { x = x.Value, z = z.Value },
                    rooms = back.RoomCount,
                    bytesBefore = before.Length,
                    bytesAfter = after.Length,
                    sameLength,
                    changed,
                    firstChanged,
                    othersSame,
                    readsBack,
                    sha256In = hashIn,
                    sha256Out = hashOut,
                }, JsonOptions));

                return sameLength && othersSame && readsBack ? 0 : 1;
            }

            Console.WriteLine($"file       : {Path.GetFullPath(input)}");
            Console.WriteLine($"room       : {room} ({original?.X}, {original?.Z}) -> ({x}, {z})");
            Console.WriteLine($"rooms      : {back.RoomCount}");
            Console.WriteLine($"bytes      : {before.Length} -> {after.Length}{(sameLength ? " (same length)" : string.Empty)}");
            Console.WriteLine($"changed    : {changed} bytes, first at {firstChanged}");
            Console.WriteLine($"others same: {othersSame}");
            Console.WriteLine($"reads back : {(readsBack ? $"{room} at ({placed!.X}, {placed.Z})" : "no")}");
            Console.WriteLine($"out        : {Path.GetFullPath(output)}");
            Console.WriteLine($"sha256 in  : {hashIn}");
            Console.WriteLine($"sha256 out : {hashOut}");

            return sameLength && othersSame && readsBack ? 0 : 1;
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (LayoutWriteException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {input}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {input}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {input}: access denied");
            return 1;
        }
    }

    private static int EditCommand(string[] args, string edit)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        var operands = new List<string>();
        string? room = null;
        string? area = null;
        string? point = null;
        string? output = null;
        bool? save = null;
        string? side = null;
        int? width = null;
        int? height = null;
        var doors = new List<Door>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--area":
                    if (!TryValue(args, ref index, "--area", out area)) return Usage(2);
                    break;
                case "--to":
                case "--at":
                    if (!TryValue(args, ref index, args[index], out point)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--side":
                    if (!TryValue(args, ref index, "--side", out side)) return Usage(2);
                    break;
                case "--width":
                    if (!TryValue(args, ref index, "--width", out string? widthText) || !int.TryParse(widthText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int widthValue)) return Usage(2);
                    width = widthValue;
                    break;
                case "--height":
                    if (!TryValue(args, ref index, "--height", out string? heightText) || !int.TryParse(heightText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int heightValue)) return Usage(2);
                    height = heightValue;
                    break;
                case "--door":
                    if (!TryValue(args, ref index, "--door", out string? doorText)) return Usage(2);

                    if (!TryDoor(doorText!, out Door door))
                    {
                        Console.Error.WriteLine($"{ToolName}: '{doorText}' is not a door; write it as side:x,z, for example left:0,0.");
                        return Usage(2);
                    }

                    doors.Add(door);
                    break;
                case "--on":
                    save = true;
                    break;
                case "--off":
                    save = false;
                    break;
                default:
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout {edit} takes one project file, for example MAP_000.json.");
            return Usage(2);
        }

        if (output is null)
        {
            Console.Error.WriteLine($"{ToolName}: layout {edit} needs --out <project.json>. Nothing is written without --out.");
            return Usage(2);
        }

        if (edit is "move" && (room is null || point is null))
        {
            Console.Error.WriteLine($"{ToolName}: layout move needs --room <name> and --to <x>,<z>.");
            return Usage(2);
        }

        if (edit is "add" && (area is null || point is null))
        {
            Console.Error.WriteLine($"{ToolName}: layout add needs --area <code> and --at <x>,<z>.");
            return Usage(2);
        }

        if (edit is "pair" && (room is null || side is null || area is null))
        {
            Console.Error.WriteLine($"{ToolName}: layout pair needs --room <name>, --side left|right|up|down and --area <code>.");
            return Usage(2);
        }

        if (edit is "pair" && !TrySide(side!, out _))
        {
            Console.Error.WriteLine($"{ToolName}: '{side}' is not a side; write left, right, up or down.");
            return Usage(2);
        }

        if (edit is "duplicate" && room is null)
        {
            Console.Error.WriteLine($"{ToolName}: layout duplicate needs --room <name>.");
            return Usage(2);
        }

        if (edit is "remove" && room is null)
        {
            Console.Error.WriteLine($"{ToolName}: layout remove needs --room <name>.");
            return Usage(2);
        }

        if (edit is "save" && (room is null || save is null))
        {
            Console.Error.WriteLine($"{ToolName}: layout save needs --room <name> and --on or --off.");
            return Usage(2);
        }

        int x = 0;
        int z = 0;

        if (point is not null && !TryPoint(point, out x, out z))
        {
            Console.Error.WriteLine($"{ToolName}: '{point}' is not a cell; write it as x,z, for example 4,0.");
            return Usage(2);
        }

        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        Project project;

        try
        {
            project = ProjectJson.Read(operands[0], registry!);
        }
        catch (ProjectFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {operands[0]}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {operands[0]}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {operands[0]}: access denied");
            return 1;
        }

        RoomSpec? spec = doors.Count > 0 || width is not null || height is not null
            ? RoomSpec.With(width ?? 1, height ?? 1, doors.ToArray())
            : null;

        Project edited;

        try
        {
            edited = edit switch
            {
                "move" => LayoutEditor.Move(project, room!, x, z),
                "duplicate" => LayoutEditor.Duplicate(project, room!, registry!, pool!),
                "add" => spec is null ? LayoutEditor.Add(project, area!, x, z, registry!, pool!) : NewMap.Add(project, area!, x, z, spec, registry!, pool!),
                "remove" => LayoutEditor.Remove(project, room!),
                "pair" => NewMap.Pair(project, room!, SideOf(side!), area!, spec, registry!, pool!),
                _ => LayoutEditor.SetSave(project, room!, save!.Value),
            };
        }
        catch (LayoutEditException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }

        string change = DescribeEdit(edit, project, edited, room, area, x, z, save);

        try
        {
            ProjectJson.Write(edited, output);
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {output}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: access denied");
            return 1;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: {error.Message}");
            return 1;
        }

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(edited), registry!, pool);

        if (json)
        {
            var payload = new
            {
                input = Path.GetFullPath(operands[0]),
                output = Path.GetFullPath(output),
                edit,
                change,
                rooms = edited.RoomCount,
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
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return report.HasErrors ? 1 : 0;
        }

        Console.WriteLine($"input      : {Path.GetFullPath(operands[0])}");
        Console.WriteLine($"output     : {Path.GetFullPath(output)}");
        Console.WriteLine($"change     : {change}");
        Console.WriteLine($"rooms      : {edited.RoomCount}");
        Console.WriteLine($"result     : {DescribeResult(report)}");

        if (report.HasErrors)
        {
            Console.WriteLine("note       : the project was written; layout import will refuse it until the errors are fixed, or with --force.");
        }

        PrintFindings(report, Console.Out);
        return report.HasErrors ? 1 : 0;
    }

    private static string DescribeEdit(string edit, Project before, Project after, string? room, string? area, int x, int z, bool? save)
    {
        switch (edit)
        {
            case "move":
                ProjectRoom moved = LayoutEditor.Find(before, room!);
                return $"{moved.Name.Text} moved from ({moved.X}, {moved.Z}) to ({x}, {z})";
            case "add":
                return $"{after.Rooms[^1].Name.Text} added to {area} at ({x}, {z})";
            case "duplicate":
                ProjectRoom copy = after.Rooms[^1];
                return $"{copy.Name.Text} copied from {room} at ({copy.X}, {copy.Z})";
            case "remove":
                ProjectRoom gone = LayoutEditor.Find(before, room!);
                return $"{gone.Name.Text} removed from ({gone.X}, {gone.Z})";
            default:
                return $"{room} save flag {(save == true ? "set" : "cleared")}";
        }
    }

    private static bool TryValue(string[] args, ref int index, string flag, out string? value)
    {
        value = null;

        if (index + 1 >= args.Length)
        {
            Console.Error.WriteLine($"{ToolName}: {flag} needs a value.");
            return false;
        }

        value = args[++index];
        return true;
    }

    private static bool TryPoint(string text, out int x, out int z)
    {
        x = 0;
        z = 0;

        string[] parts = text.Replace(" ", string.Empty, StringComparison.Ordinal).Split(',', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out z);
    }

    private static int DiffCommand(string[] args)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        string[] operands = args.Where(argument => !string.Equals(argument, "--json", StringComparison.Ordinal)).ToArray();

        if (operands.Length != 2)
        {
            Console.Error.WriteLine($"{ToolName}: layout diff takes two files, a .cvr layout or a .json project, before then after.");
            return Usage(2);
        }

        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        Project before;
        Project after;

        try
        {
            before = ReadProject(operands[0], registry!, pool!);
            after = ReadProject(operands[1], registry!, pool!);
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (ProjectFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file.");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read a file: access denied");
            return 1;
        }

        LayoutDiffResult diff = LayoutDiff.Compare(before, after);

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                before = Path.GetFullPath(operands[0]),
                after = Path.GetFullPath(operands[1]),
                beforeRooms = before.RoomCount,
                afterRooms = after.RoomCount,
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
            }, JsonOptions));

            return 0;
        }

        Console.WriteLine($"before     : {Path.GetFullPath(operands[0])}");
        Console.WriteLine($"after      : {Path.GetFullPath(operands[1])}");
        Console.WriteLine($"rooms      : {before.RoomCount} -> {after.RoomCount}");
        Console.WriteLine($"result     : {DescribeDiff(diff)}");

        foreach (RoomChange change in diff.Changes)
        {
            Console.WriteLine();
            Console.WriteLine($"{change.Kind.ToString().ToLowerInvariant(),-9} {change.Describe()}");
        }

        return 0;
    }

    private static Project ReadProject(string path, AreaRegistry registry, RoomPool pool)
    {
        if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            return ProjectJson.Read(path, registry);
        }

        return ProjectConverter.FromLayout(CvrLayoutReader.Read(path), registry, pool).Project;
    }

    private static string DescribeDiff(LayoutDiffResult diff)
    {
        if (diff.IsEmpty) return "the two layouts have the same rooms";

        var parts = new List<string>();

        if (diff.Moved > 0) parts.Add($"{diff.Moved} moved");
        if (diff.Added > 0) parts.Add($"{diff.Added} added");
        if (diff.Removed > 0) parts.Add($"{diff.Removed} removed");
        if (diff.Changed > 0) parts.Add($"{diff.Changed} changed");

        return string.Join(", ", parts);
    }

    private static int ValidateCommand(string[] args)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        string? game = null;
        var operands = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    break;
                case "--game":
                    if (index + 1 >= args.Length)
                    {
                        Console.Error.WriteLine($"{ToolName}: --game needs a game folder.");
                        return Usage(2);
                    }

                    game = args[++index];
                    break;
                default:
                    operands.Add(args[index]);
                    break;
            }
        }

        if (operands.Count != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout validate takes one file, a .cvr layout or a .json project.");
            return Usage(2);
        }

        string path = operands[0];

        if (!TryLoadData(out AreaRegistry? registry, out RoomPool? pool)) return 1;

        CachedIndex? content = null;

        if (game is not null)
        {
            try
            {
                content = ContentIndexCache.LoadOrBuild(game);
            }
            catch (DirectoryNotFoundException error)
            {
                Console.Error.WriteLine($"{ToolName}: {error.Message}");
                return 1;
            }
            catch (UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"{ToolName}: cannot read the game folder {game}: access denied");
                return 1;
            }
            catch (IOException error)
            {
                Console.Error.WriteLine($"{ToolName}: cannot read the game folder {game}: {error.Message}");
                return 1;
            }
        }

        ValidationInput input;
        string kind;

        try
        {
            if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            {
                input = ValidationInput.FromProject(ProjectJson.Read(path, registry!));
                kind = "project";
            }
            else
            {
                input = ValidationInput.FromLayout(CvrLayoutReader.Read(path), pool);
                kind = "layout";
            }
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (ProjectFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {path}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {path}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {path}: access denied");
            return 1;
        }

        ValidationReport report = LayoutValidator.Validate(input, registry!, pool, content?.Index);

        if (json)
        {
            var payload = new
            {
                file = Path.GetFullPath(path),
                kind,
                rooms = input.Rooms.Count,
                content = content is null
                    ? (object?)null
                    : new
                    {
                        game = content.Index.GameFolder,
                        packages = content.Index.PackageCount,
                        buildStamp = content.Index.BuildStamp,
                        engine = content.Index.EngineVersion,
                        cached = content.FromCache,
                    },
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
            };

            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return report.HasErrors ? 1 : 0;
        }

        Console.WriteLine($"file        : {Path.GetFullPath(path)}");
        Console.WriteLine($"kind        : {kind}");

        if (content is not null)
        {
            Console.WriteLine($"content     : {content.Index.GameFolder} ({content.Index.PackageCount} packages, build {content.Index.Stamp}{(content.FromCache ? ", cached" : string.Empty)})");
        }

        Console.WriteLine($"rooms       : {input.Rooms.Count}");
        Console.WriteLine($"errors      : {report.ErrorCount}");
        Console.WriteLine($"warnings    : {report.WarningCount}");
        Console.WriteLine($"result      : {DescribeResult(report)}");

        PrintFindings(report, Console.Out);
        return report.HasErrors ? 1 : 0;
    }

    private static void PrintFindings(ValidationReport report, TextWriter writer)
    {
        foreach (Finding finding in report.Findings)
        {
            string level = finding.LevelName.PadRight(7);
            string room = finding.RoomName.Length > 0 ? finding.RoomName : "(no room)";
            string where = finding.Location.Length > 0 ? " " + finding.Location : string.Empty;

            writer.WriteLine();
            writer.WriteLine($"{level} {finding.Code,-22} {room}{where}");
            writer.WriteLine($"        {finding.Message}");
        }
    }

    private static bool TryBackup(string path, out BackupRecord? backup)
    {
        backup = null;

        try
        {
            backup = FileBackup.Create(path);
            return true;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot keep a backup of {path}: {error.Message}");
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot keep a backup of {path}: access denied");
            return false;
        }
    }

    private static string DescribeResult(ValidationReport report) => report switch
    {
        { IsClean: true } => "clean, nothing to report",
        { HasErrors: true } => $"{report.ErrorCount} error(s), {report.WarningCount} warning(s)",
        _ => $"{report.WarningCount} warning(s), no errors",
    };

    private static bool TryWrite(Layout layout, string output)
    {
        try
        {
            CvrLayoutWriter.Write(layout, output);
            return true;
        }
        catch (LayoutWriteException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {output}");
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: access denied");
            return false;
        }
        catch (IOException error)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: {error.Message}");
            return false;
        }
    }

    private static bool TryLoadData(out AreaRegistry? registry, out RoomPool? pool)
    {
        registry = null;
        pool = null;

        string areaColor = Path.Combine(DataDirectory, "area_color.json");
        string shipped = Path.Combine(DataDirectory, "shipped-areas.json");
        string baseMap = Path.Combine(DataDirectory, "base_map.json");

        if (!File.Exists(areaColor) || !File.Exists(shipped) || !File.Exists(baseMap))
        {
            Console.Error.WriteLine($"{ToolName}: the data files are missing from {DataDirectory}.");
            Console.Error.WriteLine($"{ToolName}: build tools/Cvr.Cli and run the built cvr.exe, or copy tools/data next to it.");
            return false;
        }

        try
        {
            registry = AreaRegistry.Load(areaColor, shipped);
            pool = RoomPool.Load(baseMap, registry);
            return true;
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: the data files cannot be read: {error.Message}");
            return false;
        }
        catch (JsonException error)
        {
            Console.Error.WriteLine($"{ToolName}: the data files are not valid JSON: {error.Message}");
            return false;
        }
    }

    private static bool TryReadInputAndOut(string[] args, string command, out string? input, out string? output, out bool json, out bool force)
    {
        input = null;
        output = null;
        json = false;
        force = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                case "--force":
                    force = true;
                    break;
                case "--out":
                    if (index + 1 >= args.Length)
                    {
                        Console.Error.WriteLine($"{ToolName}: --out needs a path.");
                        return false;
                    }

                    output = args[++index];
                    break;
                default:
                    if (input is not null)
                    {
                        Console.Error.WriteLine($"{ToolName}: {command} takes one input file.");
                        return false;
                    }

                    input = args[index];
                    break;
            }
        }

        if (input is null || output is null)
        {
            Console.Error.WriteLine($"{ToolName}: {command} needs an input file and --out <path>. Nothing is written without --out.");
            return false;
        }

        return true;
    }

    private static Dictionary<string, int> ReservedAreas(Project project, AreaRegistry registry)
    {
        var reserved = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (IGrouping<string, ProjectRoom> group in project.Rooms.GroupBy(room => room.Name.Area))
        {
            AreaDefinition? area = registry.Find(group.Key);

            if (area is not null && !area.InShippedGame)
            {
                reserved[group.Key] = group.Count();
            }
        }

        return reserved;
    }

    private static string JoinAreas(Layout layout) =>
        string.Join(", ", layout.Areas.Select(area => $"{area.Area} {area.Rooms}"));

    private static string JoinAreas(Project project) =>
        string.Join(", ", project.Areas.Select(area => $"{area.Area} {area.Rooms}"));

    private static string JoinCap(IReadOnlyList<string> names, int cap = 8) =>
        names.Count <= cap ? string.Join(", ", names) : $"{string.Join(", ", names.Take(cap))} and {names.Count - cap} more";

    private static void PrintText(Layout layout)
    {
        Console.WriteLine($"file       : {Path.GetFullPath(layout.SourcePath)}");
        Console.WriteLine($"bytes      : {layout.ByteLength}");
        Console.WriteLine($"rooms      : {layout.RoomCount}");
        Console.WriteLine($"save rooms : {layout.SaveRoomCount}");
        Console.WriteLine($"areas      : {JoinAreas(layout)}");
        Console.WriteLine($"first room : {Place(layout.FirstRoom)}");
        Console.WriteLine($"last room  : {Place(layout.LastRoom)}");
        Console.WriteLine();
        Console.WriteLine("  offset  name                 x    z  save");
        foreach (Room room in layout.Rooms)
        {
            Console.WriteLine($"  {room.OffsetInFile,6}  {room.Name,-18} {room.X,4} {room.Z,4}  {(room.SaveRoom ? "save" : "-")}");
        }
    }

    /// <summary>
    /// The answers the Unreal editor plugin asks for. The plugin runs one of these
    /// and reads the JSON from <c>--out</c>, so no rule lives in C++ twice.
    /// </summary>
    private static int EditorCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: editor needs a word: layouts, rooms or room-path.");
            return Usage(2);
        }

        string? game = null;
        string? room = null;
        string? output = null;
        string? input = null;
        bool json = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--room":
                    if (!TryValue(args, ref index, "--room", out room)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    input = args[index];
                    break;
            }
        }

        object payload;

        try
        {
            switch (args[0])
            {
                case "layouts":
                    if (game is null) return Missing("--game");
                    payload = new
                    {
                        ok = true,
                        game = Path.GetFullPath(game),
                        layouts = EditorBridge.Layouts(game),
                    };
                    break;

                case "rooms":
                    if (input is null) return Missing("a layout file");
                    payload = new { ok = true, layout = EditorBridge.Rooms(input) };
                    break;

                case "room-path":
                    if (game is null) return Missing("--game");
                    if (room is null) return Missing("--room");
                    payload = new { ok = true, room, package = EditorBridge.PackagePath(game, room) };
                    break;

                default:
                    return Unknown($"editor {args[0]}");
            }
        }
        catch (ArgumentException error)
        {
            payload = new { ok = false, error = new { code = "bad_request", message = error.Message } };
        }
        catch (FileNotFoundException error)
        {
            payload = new { ok = false, error = new { code = "not_found", message = error.Message } };
        }
        catch (LayoutFormatException error)
        {
            payload = new { ok = false, error = new { code = "layout_unreadable", message = error.Message } };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            payload = new { ok = false, error = new { code = "io", message = error.Message } };
        }

        string text = JsonSerializer.Serialize(payload, JsonOptions);
        bool ok = payload.GetType().GetProperty("ok")?.GetValue(payload) is true;

        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Out.WriteLine(text);
        }
        else
        {
            string path = Path.GetFullPath(output);
            string? folder = Path.GetDirectoryName(path);

            if (folder is not null)
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, text);

            if (json) Console.Out.WriteLine(path);
        }

        return ok ? 0 : 1;
    }

    private static void PrintJson(Layout layout)
    {
        var payload = new
        {
            file = Path.GetFullPath(layout.SourcePath),
            bytes = layout.ByteLength,
            rooms = layout.RoomCount,
            saveRooms = layout.SaveRoomCount,
            areas = layout.Areas.ToDictionary(area => area.Area, area => area.Rooms),
            firstRoom = Describe(layout.FirstRoom),
            lastRoom = Describe(layout.LastRoom),
            roomList = layout.Rooms.Select(room => new
            {
                name = room.Name,
                area = room.Area,
                x = room.X,
                z = room.Z,
                save = room.SaveRoom,
                offset = room.OffsetInFile,
            }),
        };

        Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string Place(Room? room) => room is null ? "none" : $"{room.Name} at ({room.X}, {room.Z}){(room.SaveRoom ? ", save room" : string.Empty)}";

    private static object? Describe(Room? room) => room is null
        ? null
        : new { name = room.Name, x = room.X, z = room.Z, save = room.SaveRoom, offset = room.OffsetInFile };

    /// <summary>
    /// Make an empty layout file. It writes a project document with no rooms, ready
    /// for `layout add` and `layout pair`. With --game it refuses a name that is
    /// already in that game's Maps folder, so a shipped layout is never replaced.
    /// </summary>
    private static int NewCommand(string[] args)
    {
        bool json = false;
        string? name = null;
        string? output = null;
        string? game = null;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--name":
                    if (!TryValue(args, ref index, "--name", out name)) return Usage(2);
                    break;
                case "--out":
                    if (!TryValue(args, ref index, "--out", out output)) return Usage(2);
                    break;
                case "--game":
                    if (!TryValue(args, ref index, "--game", out game)) return Usage(2);
                    break;
                case "--json":
                    json = true;
                    break;
                default:
                    if (name is null) name = args[index];
                    break;
            }
        }

        if (name is null)
        {
            Console.Error.WriteLine($"{ToolName}: layout new needs --name <file.cvr>.");
            return Usage(2);
        }

        if (output is null)
        {
            Console.Error.WriteLine($"{ToolName}: layout new needs --out <project.json>. Nothing is written without --out.");
            return Usage(2);
        }

        try
        {
            if (game is not null)
            {
                NewMap.RefuseExisting(name, Path.Combine(Path.GetFullPath(game), "Maps"));
            }

            Project project = NewMap.Create(name);
            string target = Path.GetFullPath(output);
            string? folder = Path.GetDirectoryName(target);

            if (folder is not null) Directory.CreateDirectory(folder);

            ProjectJson.Write(project, target);

            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(new
                {
                    name = project.SourceLayout,
                    project = target,
                    rooms = project.RoomCount,
                }, JsonOptions));
            }
            else
            {
                Console.Out.WriteLine($"new        : {project.SourceLayout}");
                Console.Out.WriteLine($"project    : {target}");
                Console.Out.WriteLine("rooms      : 0");
                Console.Out.WriteLine($"next       : {ToolName} layout add \"{target}\" --area STR --at 0,0 --width 1 --height 1 --door right:0,0 --out \"{target}\"");
            }

            return 0;
        }
        catch (LayoutEditException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot write {output}: {error.Message}");
            return 1;
        }
    }

    private static bool TrySide(string text, out Direction side)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "left":
                side = Direction.Left;
                return true;
            case "right":
                side = Direction.Right;
                return true;
            case "up":
                side = Direction.Up;
                return true;
            case "down":
                side = Direction.Down;
                return true;
            default:
                side = Direction.Left;
                return false;
        }
    }

    private static Direction SideOf(string text) =>
        TrySide(text, out Direction side)
            ? side
            : throw new ArgumentException($"'{text}' is not a side; write left, right, up or down.");

    /// <summary>One door as <c>side:x,z</c>, for example <c>right:0,0</c>.</summary>
    private static bool TryDoor(string text, out Door door)
    {
        door = null!;

        int colon = text.IndexOf(':', StringComparison.Ordinal);

        if (colon <= 0) return false;
        if (!TrySide(text[..colon], out Direction side)) return false;
        if (!TryPoint(text[(colon + 1)..], out int x, out int z)) return false;

        door = new Door(x, z, side);
        return true;
    }

    private static int Missing(string what)
    {
        Console.Error.WriteLine($"{ToolName}: editor needs {what}.");
        return Usage(2);
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"{ToolName}: unknown command '{command}'.");
        return Usage(2);
    }

    private static int UnknownLayout(string subcommand)
    {
        Console.Error.WriteLine($"{ToolName}: unknown layout subcommand '{subcommand}'. Use: layout info, write, export, import, validate, move, add, remove or save");
        return Usage(2);
    }

    private static int Usage(int exitCode)
    {
        TextWriter writer = exitCode == 0 ? Console.Out : Console.Error;
        writer.WriteLine($$"""
            {{ToolName}} - CVR Modding Toolkit

            Usage:
              {{ToolName}} --version
              {{ToolName}} areas [--json]
              {{ToolName}} layout info <file.cvr> [--json]
              {{ToolName}} layout write <file.cvr> --out <file.cvr> [--json]
              {{ToolName}} layout set <file.cvr> --room <name> --x <n> --z <n> --out <file.cvr> [--json]
              {{ToolName}} layout install <file.cvr> --game <folder> [--name <file.cvr>] [--json]
              {{ToolName}} layout export <file.cvr> --out <project.json> [--json]
              {{ToolName}} layout import <project.json> --out <file.cvr> [--json] [--force]
              {{ToolName}} layout move <project.json> --room <name> --to <x>,<z> --out <project.json>
              {{ToolName}} layout add <project.json> --area <code> --at <x>,<z> --out <project.json>
              {{ToolName}} layout remove <project.json> --room <name> --out <project.json>
              {{ToolName}} layout save <project.json> --room <name> --on|--off --out <project.json>
              {{ToolName}} layout new --name <file.cvr> --out <project.json> [--game <folder>]
              {{ToolName}} layout add <project.json> --area <code> --at <x>,<z> [--width W] [--height H] [--door side:x,z] --out <project.json>
              {{ToolName}} layout pair <project.json> --room <name> --side left|right|up|down --area <code> [--width W] [--height H] [--door side:x,z] --out <project.json>
              {{ToolName}} layout validate <file.cvr|project.json> [--game <folder>] [--json]
              {{ToolName}} index build <game-folder> [--json] [--refresh]
              {{ToolName}} room actors --game <folder> --room <name> [--json]
              {{ToolName}} room props --game <folder> --room <name> --actor <name> [--json]
              {{ToolName}} room set --game <folder> --room <name> --actor <name> --name <property> [--owner actor|root] [--part X] --value <v> --out <file.umap>
              {{ToolName}} room check --game <folder> --room <name> [--out <file>] [--json]
              {{ToolName}} room art --game <folder> --room <name> [--out <folder>] [--json]
              {{ToolName}} room move --game <folder> --room <name> --actor <name> --to <x>,<y>,<z> [--rotate <pitch>,<yaw>,<roll>] --out <file.umap>
              {{ToolName}} room duplicate --game <folder> --room <name> --actor <name> --by <dx>,<dy>,<dz> --out <file.umap>
              {{ToolName}} room delete --game <folder> --room <name> --actor <name> --out <file.umap>
              {{ToolName}} room install --game <folder> --room <name> --file <file.umap>
              {{ToolName}} room place --game <folder> --room <name> --actor <name> --at <x>,<y>,<z> [--rotate p,y,r] --out <file.umap>
              {{ToolName}} room tiles --game <folder> --room <name> [--layer FG|BG1|BG2] [--json]
              {{ToolName}} room tile --game <folder> --room <name> --layer FG|BG1|BG2 --x <n> --y <n> (--tile <n> [--flip 0..3] | --erase) --out <file.uasset> [--dry-run] [--json]
              {{ToolName}} drop list --game <folder> [--table enemy|candle|candle-group] [--json]
              {{ToolName}} drop set --game <folder> --table <key> --row <name> --field <name> --value <v> --out <file.uasset>
              {{ToolName}} table list --game <folder> [--json]
              {{ToolName}} table show --game <folder> --table <key> [--row <name>] [--json]
              {{ToolName}} table set --game <folder> --table <key> --row <name> --field <name> --value <v> --out <file.uasset> [--dry-run]
              {{ToolName}} table add --game <folder> --table <key> --from <row that is there> --row <new name> [--set Field=Value ...] --out <file.uasset> [--dry-run]
              {{ToolName}} mods list --game <folder> [--json]
              {{ToolName}} mods remove <pack name> --game <folder> --confirm
              {{ToolName}} stored list --install <folder> [--json]
              {{ToolName}} text list --project <folder> [--like <word>] [--json]
              {{ToolName}} text pak --project <folder> --key <ns.key> --value <text> --pak <file.pak> [--json]
              {{ToolName}} art list --game <folder> [--folder <path>] [--json]
              {{ToolName}} art show --game <folder> --file <path/in/Content> --out <file.png> [--json]
              {{ToolName}} art replace --game <folder> --file <path/in/Content> --png <file.png> --out <file.uasset> [--json]
              {{ToolName}} music check --game <folder> --track <name> [--json]
              {{ToolName}} exe imports <file.exe> [--json]
              {{ToolName}} iostore <file.utoc> [--find <text>] [--out <file>] [--json]
              {{ToolName}} save info --file <Data0.sav> [--json]
              {{ToolName}} seed <text> --game <folder> [--json]
              {{ToolName}} seed save <text> --game <folder> --save <Data0.sav> [--json]
              {{ToolName}} install <file.cvr> --game <folder> [--as <name>] [--maps <folder>] [--dry-run] [--json]
              {{ToolName}} mod pack <folder> [--out <file.cvrmod>] [--json]
              {{ToolName}} mod verify <file.cvrmod> [--json]
              {{ToolName}} mod install <file.cvrmod> --game <folder> [--force] [--json]
              {{ToolName}} mod list --game <folder> [--json]
              {{ToolName}} mod uninstall <name> --game <folder> [--json]
              {{ToolName}} paks build --file <local> --as <path/in/pak> [--file ... --as ...] --out <file.pak> [--json]
              {{ToolName}} paks show <file.pak> [--entry <path/in/pak> --out <file>] [--json]
              {{ToolName}} paks install <file.pak> --game <folder> [--json]
              {{ToolName}} paks undo <file name> --game <folder> [--json]
              {{ToolName}} hook list|test <mod-folder> [--json]
              {{ToolName}} hook fire <mod-folder> --event <name> [--room R] [--subject S] [--item I] [--amount N] [--json]
              {{ToolName}} editor layouts --game <folder> [--out <file.json>] [--json]
              {{ToolName}} editor rooms <file.cvr> [--out <file.json>] [--json]
              {{ToolName}} editor room-path --game <folder> --room <name> [--out <file.json>] [--json]
              {{ToolName}} serve [--game <folder>] [--port 1747] [--ui <folder>] [--state <folder>] [--no-open]

            Commands:
              areas          list the area codes, and say which the game ships
              layout info    read a run layout file and print its rooms
              layout write   read a run layout file and write it to the path you name
              layout export  turn a run layout file into a project document
              layout import  turn a project document into a run layout file
              layout move    put a room on a new cell in the project document
              layout add     add a room to an area, named with the next free index
              layout remove  drop a room
              layout save    set or clear the save room flag
              layout new     make an empty layout file, ready for the first room
              layout pair    put a room beside another and pair their doors in one step
              layout validate  report what is wrong with a layout, without changing it
              index build    read the game folder and list its room packages, from the cache when it still matches
              room actors    list every actor in one room map, with its class and place
              room props     list every property of one actor, with the game's name and a plain label
              room set       set one property of one actor, in a copy of the package
              room check     write a room map out again and say whether every byte survived
              room art       list the art layers of a room, and write their images out
              room move      move an actor to a place, and turn it, into a copy of the package
              room duplicate copy an actor beside itself into a copy of the package
              room delete    delete an actor from a copy of the package
              room install   put an edited package in the game folder, keeping what was there
              room place     put a copy of an actor at a place, for placing by a click
              room tiles     the tile grid of one room layer: its size and how many cells hold a tile
              room tile      paint one cell with one tile, or take the tile away, in a copy of the layer
              music check    measure one music track and say why its audio cannot be replaced here
              drop list      read the drop tables: one row per item, with its values
              drop set       set one value of one drop row, in a copy of the table
              table list     every DataTable in the game folder, and which have a sheet
              table show     one table, or one row of it, with plain names and the sheet groups
              table add      add a row to a table as a copy of one that is there, with values you give
              table set      set one value of one table row, read it back, and compare every other value
              save info      read a save file: header, properties, and a byte round trip
              seed           the layout a seed picks from Maps, and the index of the one draw
              seed save      compare what a save names with what the seed picks
              install        put a layout in the game's Maps folder, keeping what was there
              hook list      what a C# mod asks for, without running the game
              hook test      fire one event of each kind through the mod and show each outcome
              hook fire      fire one named event and show what the mods did with it
              editor         the answers the Unreal editor plugin asks for, as JSON
              serve          start the local page and API on 127.0.0.1, and open it

            Options:
              --json         print the result as JSON
              --out <path>   where to write; nothing is written without it
              --game <folder>  a game folder, so validation can use the real packages
              --refresh      build the index again even when the cache still matches
              --room <name>  the room an edit works on
              --area <code>  the area a new room goes in
              --to <x>,<z>   the cell a room moves to
              --at <x>,<z>   the cell a new room starts on
              --on, --off    set or clear the save room flag
              --force        write a layout that has errors
              --port <n>     the port serve listens on, 1747 by default
              --ui <folder>  the page folder serve reads, ui next to the exe by default
              --state <folder>  where the workspace file and the saved imports go
              --no-open      do not open a browser
              --as <name>    the file name an install uses in Maps
              --maps <folder>  install into this folder instead of the game's Maps
              --dry-run      say what an install would change, and change nothing
            """);
        return exitCode;
    }
}
