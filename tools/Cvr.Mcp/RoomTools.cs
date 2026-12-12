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
        double? roll = null)
    {
        bool turn = pitch is not null || yaw is not null || roll is not null;
        var place = new ActorPlace(x, y, z, pitch ?? 0, yaw ?? 0, roll ?? 0);

        return Edit(() => RoomEditor.Move(room, Package(game, room), actor, place, Copy(game, output), turn));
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
        double dz = 0)
    {
        return Edit(() => RoomEditor.Duplicate(room, Package(game, room), actor, dx, dy, dz, Copy(game, output)));
    }

    [McpServerTool(Name = "room_delete", ReadOnly = false, Idempotent = false)]
    [Description("Delete one actor and its parts from a copy of the room package. Nothing is written into the game folder.")]
    public static string RoomDelete(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name, for example DAC_000.")] string room,
        [Description("Actor name to delete.")] string actor,
        [Description("Where the copy goes, as a full .umap path outside the game folder.")] string output)
    {
        return Edit(() => RoomEditor.Delete(room, Package(game, room), actor, Copy(game, output)));
    }

    [McpServerTool(Name = "room_install", ReadOnly = false, Idempotent = false)]
    [Description("Put an edited room package in the game folder as this room, keeping the package that was there as .bak. This is the only room tool that writes in the game folder.")]
    public static string RoomInstall(
        [Description("The game folder that holds Content/Level.")] string game,
        [Description("Room name the package is installed as.")] string room,
        [Description("The edited .umap copy to install.")] string path)
    {
        try
        {
            RoomInstallResult result = RoomEditor.Install(room, game, path);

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

    private static string Edit(Func<RoomEditResult> edit)
    {
        try
        {
            RoomEditResult result = edit();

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
