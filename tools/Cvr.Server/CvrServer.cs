using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Mods;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Cvr.Server;

/// <summary>
/// The local API. It binds to 127.0.0.1 only and calls the same core the command
/// line calls, so there is one implementation of every rule.
/// </summary>
public static class CvrServer
{
    private const string RequestIdKey = "requestId";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static WebApplication Create(ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls($"http://127.0.0.1:{options.Port}");
        builder.Logging.ClearProviders();

        var session = new ServerSession(options.Registry, options.Pool, options.CacheFolder);
        var hub = new EventHub();

        // The workspace file may have restored a session already. A game folder on
        // the command line wins only when it is a different folder.
        if (!string.IsNullOrWhiteSpace(options.GameFolder)
            && !string.Equals(session.GameFolder, System.IO.Path.GetFullPath(options.GameFolder), StringComparison.OrdinalIgnoreCase))
        {
            session.Connect(options.GameFolder);
        }

        if (session.GameFolder is not null && session.LayoutName is null)
        {
            // Open the first shipped layout, so the page has something to draw at once.
            try
            {
                session.Open("MAP_000.cvr");
            }
            catch (SessionException)
            {
                // No MAP_000.cvr in this folder is not an error.
            }
        }

        builder.Services.AddSingleton(session);
        builder.Services.AddSingleton(hub);
        builder.Services.AddSingleton(options);

        WebApplication app = builder.Build();

        app.Use(async (context, next) =>
        {
            string id = context.Request.Headers["X-Request-Id"].FirstOrDefault() ?? Guid.NewGuid().ToString("n")[..12];
            context.Items[RequestIdKey] = id;
            context.Response.Headers["X-Request-Id"] = id;

            try
            {
                await next();
            }
            catch (BadHttpRequestException error) when (!context.Response.HasStarted)
            {
                await Results.Json(new { error = new { code = "bad_request", message = error.Message, requestId = id } }, Json, statusCode: 400).ExecuteAsync(context);
            }
        });

        var files = new PhysicalFileProvider(options.UiFolder);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });

        app.MapGet("/api/health", () => Ok(new { ok = true, name = "cvr", version = Version(), port = options.Port }));

        app.MapGet("/api/state", (HttpContext context, ServerSession s) => Handle(context, () => s.State()));
        app.MapGet("/api/areas", (HttpContext context, ServerSession s) => Handle(context, () => s.AreasState()));
        app.MapGet("/api/index", (HttpContext context, ServerSession s) => Handle(context, () => s.Index()));
        app.MapGet("/api/maps", (HttpContext context, ServerSession s) => Handle(context, () => s.Maps()));

        app.MapPost("/api/game", (HttpContext context, ConnectRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Connect(body.Folder ?? string.Empty); h.Publish("game-connected"); return state; }));

        app.MapPost("/api/open", (HttpContext context, OpenRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Open(body.Name ?? string.Empty); h.Publish("layout-opened"); return state; }));

        app.MapPost("/api/move", (HttpContext context, MoveRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Move(body.Room ?? string.Empty, body.X, body.Z); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/add", (HttpContext context, AddRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Add(body.Area ?? string.Empty, body.X, body.Z, body.Width, body.Height, body.Doors); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/new", (HttpContext context, NewRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.NewLayout(body.Name); h.Publish("layout-opened"); return state; }));

        app.MapPost("/api/pair", (HttpContext context, PairRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Pair(body.Room, body.Side, body.Area, body.Width, body.Height, body.Doors); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/remove", (HttpContext context, RoomRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Remove(body.Room ?? string.Empty); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/save", (HttpContext context, SaveRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.SetSave(body.Room ?? string.Empty, body.Save); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/duplicate", (HttpContext context, RoomRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Duplicate(body.Room ?? string.Empty); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/undo", (HttpContext context, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Undo(); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/redo", (HttpContext context, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Redo(); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/diff", (HttpContext context, DiffRequest body, ServerSession s) =>
            Handle(context, () => s.Diff(body.Path)));

        app.MapPost("/api/revert", (HttpContext context, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Revert(); h.Publish("layout-changed"); return state; }));

        app.MapPost("/api/reimport", (HttpContext context, ServerSession s, EventHub h) =>
            Handle(context, () => { object state = s.Reimport(); h.Publish("layout-opened"); return state; }));

        app.MapPost("/api/room/art", (HttpContext context, RoomsRequest body, ServerSession s) =>
            Handle(context, () => s.RoomArt(body.Rooms)));

        app.MapPost("/api/room/actors", (HttpContext context, RoomRequest body, ServerSession s) =>
            Handle(context, () => s.RoomActors(body.Room ?? string.Empty)));

        app.MapPost("/api/room/check", (HttpContext context, RoomRequest body, ServerSession s) =>
            Handle(context, () => s.RoomCheck(body.Room ?? string.Empty)));

        app.MapPost("/api/room/properties", (HttpContext context, RoomActorRequest body, ServerSession s) =>
            Handle(context, () => s.RoomProperties(body.Room ?? string.Empty, body.Actor ?? string.Empty)));

        app.MapPost("/api/room/property", (HttpContext context, RoomPropertyRequest body, ServerSession s) =>
            Handle(context, () => s.RoomProperty(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Owner ?? "actor", body.Name ?? string.Empty, body.Part, body.Value ?? string.Empty, body.Output)));

        app.MapPost("/api/room/place", (HttpContext context, RoomPlaceRequest body, ServerSession s) =>
            Handle(context, () => s.RoomPlace(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Target, body.X, body.Y, body.Z, body.Pitch, body.Yaw, body.Roll, body.Output)));

        app.MapGet("/api/drops", (HttpContext context, ServerSession s) => Handle(context, () => s.Drops()));

        app.MapGet("/api/tables", (HttpContext context, ServerSession s) => Handle(context, () => s.Tables()));

        app.MapGet("/api/table", (HttpContext context, ServerSession s) =>
            Handle(context, () => s.Table(context.Request.Query["key"])));

        app.MapPost("/api/table/set", (HttpContext context, TableSetRequest body, ServerSession s) =>
            Handle(context, () => s.TableSet(body.Key, body.Row, body.Field, body.Value, body.DryRun, body.Output)));

        app.MapPost("/api/table/add", (HttpContext context, TableAddRequest body, ServerSession s) =>
            Handle(context, () => s.TableAdd(body.Key, body.Template, body.Row, body.Values, body.DryRun, body.Output)));

        app.MapGet("/api/gate", (HttpContext context, ServerSession s) => Handle(context, () => s.Gate()));

        app.MapGet("/api/layers", (HttpContext context, string? room, ServerSession s) => Handle(context, () => s.Layers(room)));

        app.MapGet("/api/room/tiles", (HttpContext context, string? room, string? layer, ServerSession s) =>
            Handle(context, () => s.Tiles(room, layer)));

        app.MapPost("/api/room/tile", (HttpContext context, RoomTileRequest body, ServerSession s) =>
            Handle(context, () => s.TileWrite(body.Room ?? string.Empty, body.Layer, body.X, body.Y, body.Tile, body.Flip, body.Erase, body.DryRun, body.Output)));

        app.MapPost("/api/layer/move", (HttpContext context, LayerMoveRequest body, ServerSession s) =>
            Handle(context, () => s.LayerMove(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.X, body.Y, body.Z, body.DryRun, body.Output)));

        app.MapGet("/api/sound", (HttpContext context, ServerSession s) => Handle(context, () => s.Sound()));

        app.MapPost("/api/sound/set", (HttpContext context, SoundSetRequest body, ServerSession s) =>
            Handle(context, () => s.SoundSet(body.Room ?? string.Empty, body.Track ?? string.Empty, body.DryRun, body.Output)));

        app.MapGet("/api/collision", (HttpContext context, string? room, ServerSession s) => Handle(context, () => s.Collision(room)));

        app.MapPost("/api/collision/set", (HttpContext context, CollisionSetRequest body, ServerSession s) =>
            Handle(context, () => s.CollisionSet(body.Room ?? string.Empty, body.Thickness, body.DryRun, body.Output)));

        app.MapGet("/api/save-edit", (HttpContext context, ServerSession s) => Handle(context, () => SaveEditorApi.State(s.GameFolder, null)));

        app.MapGet("/api/seed-runs", (HttpContext context, ServerSession s) => Handle(context, () => SeedRunApi.State(s.GameFolder)));

        app.MapPost("/api/seed-runs", (HttpContext context, SeedRunRequest body, ServerSession s) => Handle(context, () => SeedRunApi.Prepare(s.GameFolder, body)));

        app.MapPost("/api/save-edit", (HttpContext context, SaveEditRequest body, ServerSession s) => Handle(context, () => SaveEditorApi.Apply(s.GameFolder, body)));

        app.MapGet("/api/flags", (HttpContext context, string? save, ServerSession s) => Handle(context, () => s.Flags(save)));

        app.MapGet("/api/item", (HttpContext context, string? name, string? save, ServerSession s) => Handle(context, () => s.ItemGraph(name, save)));

        app.MapGet("/api/progression", (HttpContext context, string? save, ServerSession s) => Handle(context, () => s.Progression(save)));

        app.MapGet("/api/text-shows", (HttpContext context, string? key, ServerSession s) => Handle(context, () => s.WhereTextShows(key)));

        app.MapGet("/api/flipbooks", (HttpContext context, string? name, ServerSession s) => Handle(context, () => s.FlipbookList(name)));

        app.MapGet("/api/drop-pool", (HttpContext context, ServerSession s) => Handle(context, () => s.DropPool()));

        app.MapGet("/api/patrol", (HttpContext context, ServerSession s) => Handle(context, () => s.Patrol()));

        app.MapGet("/api/strings", (HttpContext context, string? table, ServerSession s) => Handle(context, () => s.Strings(table)));

        app.MapPost("/api/strings/set", (HttpContext context, StringSetRequest body, ServerSession s) =>
            Handle(context, () => s.StringsSet(body.Table, body.Key ?? string.Empty, body.Value ?? string.Empty, body.DryRun, body.Output)));

        app.MapGet("/api/placements", (HttpContext context, string? room, ServerSession s) => Handle(context, () => s.Placements(room)));

        app.MapPost("/api/placement/add", (HttpContext context, PlacementAddRequest body, ServerSession s) =>
            Handle(context, () => s.PlacementAdd(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Spawn ?? string.Empty, body.Weight, body.X, body.Y, body.Z, body.DryRun, body.Output)));

        app.MapGet("/api/starts", (HttpContext context, string? room, ServerSession s) => Handle(context, () => s.Starts(room)));

        app.MapPost("/api/start/add", (HttpContext context, StartAddRequest body, ServerSession s) =>
            Handle(context, () => s.StartAdd(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.X, body.Y, body.Z, body.DryRun, body.Output)));

        app.MapGet("/api/chests", (HttpContext context, string? room, ServerSession s) => Handle(context, () => s.Chests(room)));

        app.MapPost("/api/chest/set", (HttpContext context, ChestSetRequest body, ServerSession s) =>
            Handle(context, () => s.ChestSet(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Field ?? string.Empty, body.Value ?? string.Empty, body.DryRun, body.Output)));

        app.MapGet("/api/saves", (HttpContext context, ServerSession s) => Handle(context, () => s.Saves()));

        app.MapGet("/api/save-file", (HttpContext context, ServerSession s) =>
            Handle(context, () => s.SaveFileReport(context.Request.Query["name"])));

        app.MapPost("/api/drop", (HttpContext context, DropRequest body, ServerSession s) =>
            Handle(context, () => s.DropSet(body.Table ?? string.Empty, body.Row ?? string.Empty, body.Field ?? string.Empty, body.Value ?? string.Empty, body.Output, body.DryRun)));

        app.MapPost("/api/room/move", (HttpContext context, RoomMoveRequest body, ServerSession s) =>
            Handle(context, () => s.RoomMove(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.X, body.Y, body.Z, body.Pitch, body.Yaw, body.Roll, body.Output)));

        app.MapPost("/api/room/duplicate", (HttpContext context, RoomDuplicateRequest body, ServerSession s) =>
            Handle(context, () => s.RoomDuplicate(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Dx, body.Dy, body.Dz, body.Output)));

        app.MapPost("/api/room/delete", (HttpContext context, RoomActorRequest body, ServerSession s) =>
            Handle(context, () => s.RoomDelete(body.Room ?? string.Empty, body.Actor ?? string.Empty, body.Output)));

        app.MapPost("/api/room/install", (HttpContext context, RoomInstallRequest body, ServerSession s) =>
            Handle(context, () => s.RoomInstall(body.Room ?? string.Empty, body.Path)));

        app.MapPost("/api/seed", (HttpContext context, SeedRequest body, ServerSession s) =>
            Handle(context, () => s.SeedFor(body.Text ?? string.Empty)));

        app.MapGet("/api/changes", (HttpContext context, ServerSession s) =>
            Handle(context, () => s.Changes(context.Request.Query["path"])));

        app.MapPost("/api/changes/revert", (HttpContext context, RoomRequest body, ServerSession s, EventHub h) =>
        {
            IResult answer = Handle(context, () => s.RevertRoom(body.Room));
            h.Publish("layout-changed");
            return answer;
        });

        app.MapGet("/api/seeds", (HttpContext context, ServerSession s) => Handle(context, () => s.Seeds()));

        app.MapPost("/api/seed/keep", (HttpContext context, SeedRequest body, ServerSession s) =>
            Handle(context, () => s.SeedKeep(body.Text)));

        app.MapPost("/api/seed/forget", (HttpContext context, SeedRequest body, ServerSession s) =>
            Handle(context, () => s.SeedForget(body.Text)));

        app.MapPost("/api/seed/save", (HttpContext context, SeedSaveRequest body, ServerSession s) =>
            Handle(context, () => s.SeedFromSave(body.Text ?? string.Empty, body.Save)));

        app.MapPost("/api/seed/open", (HttpContext context, SeedRequest body, ServerSession s, EventHub h) =>
            Handle(context, () => { object result = s.SeedOpen(body.Text ?? string.Empty); h.Publish("layout-opened"); return result; }));

        app.MapPost("/api/write", async (HttpContext context, WriteRequest body, ServerSession s, EventHub h) =>
        {
            try
            {
                object result = await s.WriteAsync(body.Path, body.Force);
                h.Publish("layout-written");
                return Ok(result);
            }
            catch (SessionException error)
            {
                return Fail(context, error.Code, error.Message, error.Status);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or LayoutWriteException)
            {
                return Fail(context, "write_failed", error.Message, 500);
            }
        });

        app.MapPost("/api/install", async (HttpContext context, InstallRequest body, ServerSession s, EventHub h) =>
        {
            try
            {
                object result = await s.InstallAsync(body.Name, body.Force);
                h.Publish("layout-installed");
                return Ok(result);
            }
            catch (SessionException error)
            {
                return Fail(context, error.Code, error.Message, error.Status);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return Fail(context, "install_failed", error.Message, 500);
            }
        });

        app.MapGet("/api/games", (HttpContext context, ServerSession s) => Handle(context, () => s.Games()));

        app.MapGet("/api/mods", (HttpContext context, ServerSession s) => ModHandle(context, () => s.Mods()));

        app.MapPost("/api/mods/pack", (HttpContext context, ModPackRequest body, ServerSession s) =>
            ModHandle(context, () => s.PackMod(body.Folder, body.Output)));

        app.MapPost("/api/mods/verify", (HttpContext context, ModFileRequest body, ServerSession s) =>
            ModHandle(context, () => s.CheckMod(body.File)));

        app.MapPost("/api/mods/install", (HttpContext context, ModInstallRequest body, ServerSession s) =>
            ModHandle(context, () => s.InstallMod(body.File, body.Force)));

        app.MapPost("/api/mods/uninstall", (HttpContext context, ModNameRequest body, ServerSession s) =>
            ModHandle(context, () => s.UninstallMod(body.Name)));

        app.MapPost("/api/mods/undo", (HttpContext context, ModNameRequest body, ServerSession s) =>
            ModHandle(context, () => s.UndoMod(body.Name)));

        app.MapGet("/api/mods/paks", (HttpContext context, ServerSession s) =>
            ModHandle(context, () => s.PakList()));

        app.MapPost("/api/mods/pak-install", (HttpContext context, ModFileRequest body, ServerSession s) =>
            ModHandle(context, () => s.InstallPak(body.File)));

        app.MapPost("/api/mods/pak-undo", (HttpContext context, ModNameRequest body, ServerSession s) =>
            ModHandle(context, () => s.UndoPak(body.Name)));

        app.MapGet("/api/content", (HttpContext context, ServerSession s) =>
            ModHandle(context, () => s.Library(context.Request.Query["kind"])));

        app.MapPost("/api/content/add", (HttpContext context, ContentRequest body, ServerSession s) =>
            ModHandle(context, () => s.LibraryAdd(body.Kind, body.Path)));

        app.MapPost("/api/content/remove", (HttpContext context, ContentRequest body, ServerSession s) =>
            ModHandle(context, () => s.LibraryRemove(body.Kind, body.Name)));

        app.MapPost("/api/content/item", (HttpContext context, ContentRequest body, ServerSession s) =>
            ModHandle(context, () => s.LibraryItem(body.Kind, body.Name)));

        app.MapGet("/api/events", async (HttpContext context, EventHub hub) =>
        {
            context.Response.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";

            (Guid id, ChannelReader<string> reader) = hub.Subscribe();

            try
            {
                await context.Response.WriteAsync(": connected\n\n");
                await context.Response.Body.FlushAsync();

                await foreach (string message in reader.ReadAllAsync(context.RequestAborted))
                {
                    await context.Response.WriteAsync($"data: {message}\n\n");
                    await context.Response.Body.FlushAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // The page went away; that is how a stream ends.
            }
            finally
            {
                hub.Unsubscribe(id);
            }
        });

        app.MapGet("/api/openapi.json", () => Ok(OpenApi()));

        app.MapFallback("/api/{**rest}", (HttpContext context) =>
            Fail(context, "not_found", $"no route for {context.Request.Method} {context.Request.Path}", 404));

        return app;
    }

    private static string Version()
    {
        var attribute = typeof(CvrServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string text = attribute?.InformationalVersion ?? "0.0.0";
        int build = text.IndexOf('+', StringComparison.Ordinal);
        return build < 0 ? text : text[..build];
    }

    private static IResult Ok(object? payload) => Results.Json(payload, Json);

    private static IResult Fail(HttpContext context, string code, string message, int status) =>
        Results.Json(new { error = new { code, message, requestId = context.Items[RequestIdKey] as string ?? string.Empty } }, Json, statusCode: status);

    /// <summary>
    /// One error shape for the mod routes. A refusal a person can act on is a 400,
    /// a mod that is already there is a 409, and a failed read or write is a 500.
    /// </summary>
    private static IResult ModHandle(HttpContext context, Func<object?> action)
    {
        try
        {
            return Ok(action());
        }
        catch (SessionException error)
        {
            return Fail(context, error.Code, error.Message, error.Status);
        }
        catch (InvalidDataException error)
        {
            return Fail(context, "mod_bad", error.Message, 400);
        }
        catch (InvalidOperationException error)
        {
            return Fail(context, "mod_conflict", error.Message, 409);
        }
        catch (ArgumentException error)
        {
            return Fail(context, "mod_bad", error.Message, 400);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Fail(context, "mod_io", error.Message, 500);
        }
    }

    private static IResult Handle(HttpContext context, Func<object?> action)
    {
        try
        {
            return Ok(action());
        }
        catch (SessionException error)
        {
            return Fail(context, error.Code, error.Message, error.Status);
        }
        catch (LayoutFormatException error)
        {
            return Fail(context, "layout_unreadable", error.Message, 400);
        }
        catch (LayoutEditException error)
        {
            return Fail(context, "bad_edit", error.Message, 400);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Fail(context, "io", error.Message, 500);
        }
    }

    private static object OpenApi() => new
    {
        openapi = "3.1.0",
        info = new { title = "CVR Modding Toolkit", version = Version(), description = "Local API for layouts, rooms, validation and the content index." },
        servers = new[] { new { url = "/" } },
        paths = new Dictionary<string, object>
        {
            ["/api/health"] = Get("Liveness and version."),
            ["/api/state"] = Get("Game folder, content index, areas, the workspace file and the open layout."),
            ["/api/areas"] = Get("The 14 area codes with their colours."),
            ["/api/index"] = Get("Content index summary and the rooms it has no package for."),
            ["/api/maps"] = Get("Every layout in the game folder's Maps folder."),
            ["/api/game"] = Post("Connect a game folder.", "folder"),
            ["/api/open"] = Post("Open a layout by file name.", "name"),
            ["/api/move"] = Post("Move a room.", "room", "x", "z"),
            ["/api/add"] = Post("Add a room to an area, with an entered size and doors or with the base map's.", "area", "x", "z", "width", "height", "doors"),
            ["/api/new"] = Post("Make an empty layout with a file name; a shipped name is refused.", "name"),
            ["/api/pair"] = Post("Put a room beside another one and pair their doors in one step.", "room", "side", "area", "width", "height", "doors"),
            ["/api/remove"] = Post("Remove a room.", "room"),
            ["/api/duplicate"] = Post("Duplicate a room beside itself, with the next free name.", "room"),
            ["/api/undo"] = Post("Take the last change back."),
            ["/api/redo"] = Post("Put the last undone change back."),
            ["/api/diff"] = Post("Compare the open layout with a file on disk.", "path"),
            ["/api/save"] = Post("Set or clear the save room flag.", "room", "save"),
            ["/api/revert"] = Post("Load the open layout from disk again."),
            ["/api/reimport"] = Post("Read the open layout again and save a fresh import."),
            ["/api/room/art"] = Post("Actors and art layers for the rooms the page draws, from a cache.", "rooms"),
            ["/api/room/actors"] = Post("List every actor in one room map, with its class and place.", "room"),
            ["/api/room/check"] = Post("Write a room map out again and say whether every byte survived.", "room"),
            ["/api/room/properties"] = Post("Every property of one actor, with the game's name and a plain label.", "room", "actor"),
            ["/api/room/property"] = Post("Set one property of one actor in a copy of the room package, and read it back.", "room", "actor", "owner", "name", "part", "value", "output"),
            ["/api/room/place"] = Post("Put a copy of an actor at a place, in its room or in another room that holds the same class.", "room", "actor", "target", "x", "y", "z", "output"),
            ["/api/drops"] = Get("The game's drop tables: enemy drops, candle and crate drops, and the drop groups."),
            ["/api/drop"] = Post("Set one value of one drop row, in a copy of the table.", "table", "row", "field", "value", "output"),
            ["/api/tables"] = Get("Every DataTable in the game folder, with the room sheet and the enemy sheet."),
            ["/api/table"] = Get("One table: every row and value, grouped by its sheet when it has one. ?key=DT_RoomParameter"),
            ["/api/table/set"] = Post("Set one value of one table row in a copy, read it back, and compare every other value.", "key", "row", "field", "value", "dryRun", "output"),
            ["/api/table/add"] = Post("Add a row to a table as a copy of one that is there, with values you give, and read the copy back.", "key", "template", "row", "values", "dryRun", "output"),
            ["/api/room/tiles"] = Get("The tile grid of one room layer: its size, its used cells and every cell."),
            ["/api/room/tile"] = Post("Paint one cell with one tile, or take the tile away, in a copy of the layer package.", "room", "layer", "x", "y", "tile", "flip", "erase", "dryRun", "output"),
            ["/api/chests"] = Get("The rooms of the open layout, and the chests of one of them when room is named."),
            ["/api/chest/set"] = Post("Set one value of one chest in a copy of the room package, and read the copy back.", "room", "actor", "field", "value", "dryRun", "output"),
            ["/api/room/move"] = Post("Move an actor in a copy of the room package, and turn it when a rotation is given.", "room", "actor", "x", "y", "z", "pitch", "yaw", "roll", "output"),
            ["/api/room/duplicate"] = Post("Copy an actor and its parts into a copy of the room package.", "room", "actor", "dx", "dy", "dz", "output"),
            ["/api/room/delete"] = Post("Delete an actor from a copy of the room package.", "room", "actor", "output"),
            ["/api/room/install"] = Post("Put the edited copy of a room package in the game folder, keeping what was there as .bak.", "room", "path"),
            ["/api/changes"] = Get("The open layout beside its file, room by room, with both sides and a revert for each."),
            ["/api/changes/revert"] = Post("Put one room back the way the file has it.", "room"),
            ["/api/seeds"] = Get("The seeds this person kept, and whether the pool order is proven."),
            ["/api/seed/keep"] = Post("Keep the seed in the box, with the layout it picks now.", "text"),
            ["/api/seed/forget"] = Post("Forget one kept seed.", "text"),
            ["/api/seed"] = Post("The layout a seed text picks from Maps, the seed number and the pool in the order it was read.", "text"),
            ["/api/seed/save"] = Post("Compare the layout a save names with the layout the seed picks.", "text", "save"),
            ["/api/seed/open"] = Post("Open the layout the seed picks, when it is in the Maps pool.", "text"),
            ["/api/write"] = Post("Write the open layout to a path.", "path", "force"),
            ["/api/install"] = Post("Write the open layout into the game's Maps folder, keeping what was there as .bak.", "name", "force"),
            ["/api/games"] = Get("Every game folder this machine knows: the shipped build and the source project, with their layouts."),
            ["/api/mods"] = Get("The mods installed in the connected game folder, in load order."),
            ["/api/mods/pack"] = Post("Pack a mod folder into one archive, with a hash for every file.", "folder", "output"),
            ["/api/mods/verify"] = Post("Check an archive against its own manifest.", "file"),
            ["/api/mods/install"] = Post("Install a checked archive into the game folder, keeping what was there as .bak.", "file", "force"),
            ["/api/mods/uninstall"] = Post("Remove a mod and put the previous files back.", "name"),
            ["/api/mods/undo"] = Post("Undo one install in one step, with file count and bytes before and after.", "name"),
            ["/api/mods/paks"] = Get("The one list of packs this toolkit wrote into the game's Content/Paks folder, with the undo sentence."),
            ["/api/mods/pak-install"] = Post("Install a .pak into Content/Paks under a name that mounts after the game's own, read back.", "file"),
            ["/api/mods/pak-undo"] = Post("Remove one pack this toolkit wrote, by file name.", "name"),
            ["/api/content"] = Get("The person's own shelves: content packs, textures and art, or scripts. ?kind=packs|textures|scripts"),
            ["/api/content/add"] = Post("Copy a file or a folder onto a shelf.", "kind", "path"),
            ["/api/content/remove"] = Post("Take one item off a shelf, keeping a copy in .removed.", "kind", "name"),
            ["/api/content/item"] = Post("Open one item on a shelf: its files, and its mod.json when it has one.", "kind", "name"),
            ["/api/events"] = Get("Server-sent events: layout-changed, layout-written, layout-opened, game-connected."),
        },
    };

    private static object Get(string description) => new
    {
        get = new { summary = description, responses = new Dictionary<string, object> { ["200"] = new { description = "ok" } } },
    };

    private static object Post(string description, params string[] properties) => new
    {
        post = new
        {
            summary = description,
            requestBody = new
            {
                content = new Dictionary<string, object>
                {
                    ["application/json"] = new { schema = new { type = "object", properties = properties.ToDictionary(name => name, _ => (object)new { }) } },
                },
            },
            responses = new Dictionary<string, object>
            {
                ["200"] = new { description = "ok" },
                ["400"] = new { description = "refused" },
                ["404"] = new { description = "not found" },
            },
        },
    };

    public sealed record ConnectRequest(string? Folder);

    public sealed record OpenRequest(string? Name);

    public sealed record MoveRequest(string? Room, int X, int Z);

    public sealed record AddRequest(string? Area, int X, int Z, int? Width = null, int? Height = null, string[]? Doors = null);

    public sealed record NewRequest(string? Name);

    public sealed record PairRequest(string? Room, string? Side, string? Area, int? Width = null, int? Height = null, string[]? Doors = null);

    public sealed record RoomRequest(string? Room);

    public sealed record RoomActorRequest(string? Room, string? Actor, string? Output);

    public sealed record RoomMoveRequest(string? Room, string? Actor, double X, double Y, double Z, double? Pitch = null, double? Yaw = null, double? Roll = null, string? Output = null);

    public sealed record RoomDuplicateRequest(string? Room, string? Actor, double Dx, double Dy, double Dz, string? Output = null);

    public sealed record RoomInstallRequest(string? Room, string? Path);

    public sealed record RoomPropertyRequest(string? Room, string? Actor, string? Owner, string? Name, string? Part, string? Value, string? Output);

    public sealed record RoomPlaceRequest(string? Room, string? Actor, string? Target, double X, double Y, double Z, double? Pitch = null, double? Yaw = null, double? Roll = null, string? Output = null);

        public sealed record RoomTileRequest(string? Room, string? Layer, int X, int Y, int? Tile, int Flip = 0, bool Erase = false, bool DryRun = false, string? Output = null);

        public sealed record TableAddRequest(string? Key, string? Template, string? Row, Dictionary<string, string>? Values, bool DryRun = false, string? Output = null);

            public sealed record DropRequest(string? Table, string? Row, string? Field, string? Value, string? Output, bool DryRun = false);

    public sealed record ChestSetRequest(string? Room, string? Actor, string? Field, string? Value, bool DryRun = false, string? Output = null);

    public sealed record LayerMoveRequest(string? Room, string? Actor, double X, double Y, double Z, bool DryRun = false, string? Output = null);

    public sealed record StartAddRequest(string? Room, string? Actor, double X, double Y, double Z, bool DryRun = false, string? Output = null);

    public sealed record SoundSetRequest(string? Room, string? Track, bool DryRun = false, string? Output = null);

    public sealed record CollisionSetRequest(string? Room, double Thickness, bool DryRun = false, string? Output = null);

    public sealed record StringSetRequest(string? Table, string? Key, string? Value, bool DryRun = false, string? Output = null);

    public sealed record PlacementAddRequest(string? Room, string? Actor, string? Spawn, int Weight, double X, double Y, double Z, bool DryRun = false, string? Output = null);

    public sealed record TableSetRequest(string? Key, string? Row, string? Field, string? Value, bool DryRun = false, string? Output = null);

    public sealed record SeedRequest(string? Text);

    public sealed record SeedSaveRequest(string? Text, string? Save);

    public sealed record RoomsRequest(string[]? Rooms);

    public sealed record SaveRequest(string? Room, bool Save);

    public sealed record WriteRequest(string? Path, bool Force);

    public sealed record InstallRequest(string? Name, bool Force);

    public sealed record DiffRequest(string? Path);

    public sealed record ModPackRequest(string? Folder, string? Output);

    public sealed record ModFileRequest(string? File);

    public sealed record ModInstallRequest(string? File, bool Force);

    public sealed record ModNameRequest(string? Name);

    public sealed record ContentRequest(string? Kind, string? Path, string? Name);
}

/// <summary>Fans change notices out to every open event stream.</summary>
public sealed class EventHub
{
    private readonly Dictionary<Guid, Channel<string>> _listeners = new();

    public (Guid Id, ChannelReader<string> Reader) Subscribe()
    {
        var channel = Channel.CreateUnbounded<string>();
        var id = Guid.NewGuid();

        lock (_listeners)
        {
            _listeners[id] = channel;
        }

        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        lock (_listeners)
        {
            if (_listeners.Remove(id, out Channel<string>? channel)) channel.Writer.TryComplete();
        }
    }

    public void Publish(string message)
    {
        lock (_listeners)
        {
            foreach (Channel<string> channel in _listeners.Values) channel.Writer.TryWrite(message);
        }
    }
}
