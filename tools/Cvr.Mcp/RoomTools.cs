using System.ComponentModel;
using System.Text.Json;
using Cvr.Core.Rooms;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// Room package tools: list a room's actors, and move, copy or delete one actor in
/// a copy of the package. The game's own package is only touched by the explicit
/// install tool, which keeps what was there as <c>.bak</c>.
/// </summary>
[McpServerToolType]
public static class RoomTools
{
    [McpServerTool(Name = "room_actors", ReadOnly = true, Idempotent = true)]
    [Description("List every actor in one room map, with its class, place and rotation.")]
    public static string RoomActors(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room)
    {
        try
        {
            RoomActorReport report = RoomPackage.Read(room, Package(game, room));

            return Text(new
            {
                room = report.Room,
                path = report.Path,
                bytes = report.Bytes,
                actors = report.Actors,
                kinds = report.Kinds.Select(kind => new { kind = kind.Kind, count = kind.Count }),
                milliseconds = report.Milliseconds,
            });
        }
        catch (Exception error) when (error is FileNotFoundException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "room_move", ReadOnly = false, Idempotent = false)]
    [Description("Move one actor in a copy of a room package, and turn it when pitch, yaw or roll is given. Nothing is written into the game folder.")]
    public static string RoomMove(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Actor name, for example BP_CandleSmall_DarkChapel_C_1.")] string actor,
        [Description("Where the copy goes, as a full .umap path outside the game folder.")] string output,
        double x,
        double y,
        double z,
        double? pitch = null,
        double? yaw = null,
        double? roll = null,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        bool turn = pitch is not null || yaw is not null || roll is not null;
        var place = new ActorPlace(x, y, z, pitch ?? 0, yaw ?? 0, roll ?? 0);
        string target = WriteGuard.Check(output, confirm, "room_move");

        return Edit("room_move", () => RoomEditor.Move(room, Package(game, room), actor, place, Copy(game, target), turn));
    }

    [McpServerTool(Name = "room_duplicate", ReadOnly = false, Idempotent = false)]
    [Description("Copy one actor and its parts, moved by an offset, into a copy of the room package. Nothing is written into the game folder.")]
    public static string RoomDuplicate(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Actor name to copy.")] string actor,
        [Description("Where the copy goes, as a full .umap path outside the game folder.")] string output,
        double dx = 0,
        double dy = 0,
        double dz = 0,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "room_duplicate");

        return Edit("room_duplicate", () => RoomEditor.Duplicate(room, Package(game, room), actor, dx, dy, dz, Copy(game, target)));
    }

    [McpServerTool(Name = "room_delete", ReadOnly = false, Idempotent = false)]
    [Description("Delete one actor and its parts from a copy of the room package. Nothing is written into the game folder.")]
    public static string RoomDelete(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Actor name to delete.")] string actor,
        [Description("Where the copy goes, as a full .umap path outside the game folder.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "room_delete");

        return Edit("room_delete", () => RoomEditor.Delete(room, Package(game, room), actor, Copy(game, target)));
    }

    [McpServerTool(Name = "room_install", ReadOnly = false, Idempotent = false)]
    [Description("Put an edited room package in the game folder as this room, keeping the package that was there as .bak. This is the only room tool that writes in the game folder.")]
    public static string RoomInstall(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name the package is installed as.")] string room,
        [Description("The edited .umap copy to install.")] string path,
        [Description("Install the file. False installs nothing and names the file it would have installed.")] bool confirm = false)
    {
        WriteGuard.Check(path, confirm, "room_install");

        try
        {
            RoomInstallResult result = RoomEditor.Install(room, game, path);

            WriteGuard.Record("room_install", result.Target, result.Bytes, result.Sha256);

            return Text(new
            {
                room = result.Room,
                source = result.Source,
                target = result.Target,
                backup = result.Backup,
                bytes = result.Bytes,
                sha256 = result.Sha256,
            });
        }
        catch (RoomEditException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "room_grid_read", ReadOnly = true, Idempotent = true)]
    [Description("Read the tile grid of one room layer: its size, how many cells hold a tile, and every cell's tile number. Every cell of the room's floor, walls and ledges is one of these.")]
    public static string RoomGridRead(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Layer to read: FG, BG1 or BG2.")] string layer = "FG")
    {
        try
        {
            string path = RoomTiles.LayerPath(game, room, layer.ToUpperInvariant());
            RoomTileReport report = RoomTiles.Read(room, path);

            return Text(new
            {
                room = report.Room,
                layer,
                path = report.Path,
                bytes = report.Bytes,
                layers = report.Layers,
                cells = RoomTiles.Cells(room, path, 0),
                milliseconds = report.Milliseconds,
            });
        }
        catch (Exception error) when (error is RoomTileException or FileNotFoundException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "room_tile_paint", ReadOnly = false, Idempotent = false)]
    [Description("Paint one cell of a room's tile grid with one tile of the sheet, in a copy of the layer package. The copy is read back before it is kept, and nothing is written into the game folder.")]
    public static string RoomTilePaint(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Layer to paint: FG, BG1 or BG2.")] string layer,
        [Description("Cell column, from 0 at the left.")] int x,
        [Description("Cell row, from 0 at the top.")] int y,
        [Description("Tile number in the sheet, from 0.")] int tile,
        [Description("Where the copy goes, as a full .uasset path outside the game folder.")] string output,
        [Description("Flip the tile: 0, 1, 2 or 3.")] int flip = 0,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "room_tile_paint");
        string picked = layer.ToUpperInvariant();

        try
        {
            RoomTileWriteResult result = RoomTiles.Paint(room, RoomTiles.LayerPath(game, room, picked), 0, x, y, tile, flip, target, false, game);
            WriteGuard.Record("room_tile_paint", result.Output, result.BytesAfter, string.Empty);

            return Text(new
            {
                kind = result.Kind,
                room = result.Room,
                layer = picked,
                x = result.X,
                y = result.Y,
                before = RoomTiles.TileOf(result.Before),
                after = RoomTiles.TileOf(result.After),
                change = result.Summary,
                output = result.Output,
                backup = result.Backup,
                cells = result.CellsAfter,
                checks = new { proved = result.Proved },
            });
        }
        catch (Exception error) when (error is RoomTileException or FileNotFoundException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "room_tile_erase", ReadOnly = false, Idempotent = false)]
    [Description("Take the tile away from one cell of a room's tile grid, in a copy of the layer package. The copy is read back before it is kept, and nothing is written into the game folder.")]
    public static string RoomTileErase(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Layer to change: FG, BG1 or BG2.")] string layer,
        [Description("Cell column, from 0 at the left.")] int x,
        [Description("Cell row, from 0 at the top.")] int y,
        [Description("Where the copy goes, as a full .uasset path outside the game folder.")] string output,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "room_tile_erase");
        string picked = layer.ToUpperInvariant();

        try
        {
            RoomTileWriteResult result = RoomTiles.Erase(room, RoomTiles.LayerPath(game, room, picked), 0, x, y, target, false, game);
            WriteGuard.Record("room_tile_erase", result.Output, result.BytesAfter, string.Empty);

            return Text(new
            {
                kind = result.Kind,
                room = result.Room,
                layer = picked,
                x = result.X,
                y = result.Y,
                before = RoomTiles.TileOf(result.Before),
                after = RoomTiles.TileOf(result.After),
                change = result.Summary,
                output = result.Output,
                backup = result.Backup,
                cells = result.CellsAfter,
                checks = new { proved = result.Proved },
            });
        }
        catch (Exception error) when (error is RoomTileException or FileNotFoundException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "room_place", ReadOnly = false, Idempotent = false)]
    [Description("Put a copy of one actor of a room at a place you give, in a copy of the room package. The copy keeps the actor's class and every part it owns. Nothing is written into the game folder.")]
    public static string RoomPlace(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Actor in the room to copy, for example BP_EnemyPlaceholder_C_1.")] string actor,
        [Description("Where the copy goes, as a full .umap path outside the game folder.")] string output,
        double x,
        double y,
        double z,
        double? pitch = null,
        double? yaw = null,
        double? roll = null,
        [Description("Write the file. False writes nothing and names the file it would have written.")] bool confirm = false)
    {
        string target = WriteGuard.Check(output, confirm, "room_place");

        return Edit("room_place", () => RoomEditor.Place(room, Package(game, room), actor, new ActorPlace(x, y, z, pitch ?? 0, yaw ?? 0, roll ?? 0), Copy(game, target)));
    }

    private static string Package(string game, string room)
    {
        try
        {
            return RoomPackage.PathOf(game, room);
        }
        catch (ArgumentException error)
        {
            throw new McpException(error.Message);
        }
    }

    /// <summary>The copy path, checked so an edit cannot write into the game's own room folder.</summary>
    private static string Copy(string game, string output)
    {
        try
        {
            RoomEditor.RefuseGameWrite(game, output);
            return Path.GetFullPath(output);
        }
        catch (RoomEditException error)
        {
            throw new McpException(error.Message);
        }
    }

    private static string Edit(string tool, Func<RoomEditResult> edit)
    {
        try
        {
            RoomEditResult result = edit();
            WriteGuard.Record(tool, result.Output, result.BytesAfter, result.Sha256After);

            return Text(new
            {
                kind = result.Kind,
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
            });
        }
        catch (Exception error) when (error is RoomEditException or FileNotFoundException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    private static string Text(object value) =>
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
}
