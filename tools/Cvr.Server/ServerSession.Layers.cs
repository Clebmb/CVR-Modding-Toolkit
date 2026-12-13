using Cvr.Core.Layers;

namespace Cvr.Server;

/// <summary>
/// The layers of one room: read, and moved in a copy of the room package. This is
/// phase 30 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The rooms of the open layout, and the layers of one of them when one is named.</summary>
    public object Layers(string? room)
    {
        string game = RequireGame();
        Cvr.Core.Model.Project? project;

        lock (_gate)
        {
            project = Project;
        }

        string[] rooms = project?.Rooms.Select(item => item.Name.Text).OrderBy(name => name, StringComparer.Ordinal).ToArray()
            ?? Array.Empty<string>();

        if (string.IsNullOrWhiteSpace(room))
        {
            return new
            {
                game,
                rooms,
                room = (string?)null,
                note = rooms.Length == 0
                    ? "No layout is open, so there is no room to pick. Open a map first."
                    : "Pick a room to read its layers.",
                layers = Array.Empty<object>(),
            };
        }

        if (rooms.Length > 0 && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            throw new SessionException("room_not_in_layout", $"the open layout has no room named '{room}'.", 404);
        }

        try
        {
            RoomLayersReport report = RoomLayers.Read(game, room!);

            return new
            {
                game,
                rooms,
                report.Room,
                report.Path,
                report.Bytes,
                report.Layers,
                report.Milliseconds,
                note = report.Layers.Count == 0
                    ? $"{room} holds no layer actor. A layer is BP_RoomLayer in the room package."
                    : string.Empty,
            };
        }
        catch (FileNotFoundException error)
        {
            throw new SessionException("room_package_missing", error.Message, 404);
        }
        catch (LayerException error)
        {
            throw new SessionException("bad_layer", error.Message);
        }
    }

    /// <summary>Move one layer in a copy of the room package.</summary>
    public object LayerMove(string room, string actor, double x, double y, double z, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(actor))
        {
            throw new SessionException("layer_edit_missing", "a room and a layer are needed.", 400);
        }

        string target = output ?? EditPath(room);

        try
        {
            return RoomLayers.Move(game, room, actor, x, y, z, target, dryRun);
        }
        catch (LayerException error)
        {
            throw new SessionException("bad_layer_edit", error.Message);
        }
    }
}
