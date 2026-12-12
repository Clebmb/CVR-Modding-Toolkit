using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Rooms;

namespace Cvr.Core.Editor;

/// <summary>One layout in a game folder, as the editor plugin sees it.</summary>
public sealed record BridgeLayout(string Name, string Path, long Bytes, int Rooms, int SaveRooms, string? Problem);

/// <summary>One room of a layout, with the package the editor opens for it.</summary>
public sealed record BridgeRoom(string Name, string Area, int X, int Z, bool Save, string Package);

/// <summary>Every room of one layout, in file order.</summary>
public sealed record BridgeRooms(string Path, string Name, int Count, IReadOnlyList<BridgeRoom> Rooms);

/// <summary>
/// The small answers an editor plugin needs, worked out here so the plugin holds no
/// rule of its own. The plugin runs <c>cvr editor …</c> and reads the JSON.
/// </summary>
public static class EditorBridge
{
    /// <summary>Every <c>.cvr</c> in the game folder's <c>Maps</c> folder, in name order.</summary>
    public static IReadOnlyList<BridgeLayout> Layouts(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = System.IO.Path.GetFullPath(gameFolder);
        var check = Cvr.Core.Install.GameInstall.CheckGameFolder(root);

        if (!check.IsGame)
        {
            throw new ArgumentException(check.Why, nameof(gameFolder));
        }

        var layouts = new List<BridgeLayout>();

        foreach (string file in Directory.EnumerateFiles(check.MapsFolder, "*.cvr").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            string name = System.IO.Path.GetFileName(file);

            try
            {
                Layout layout = CvrLayoutReader.Read(file);

                layouts.Add(new BridgeLayout(name, file, new FileInfo(file).Length, layout.RoomCount, layout.SaveRoomCount, null));
            }
            catch (LayoutFormatException error)
            {
                layouts.Add(new BridgeLayout(name, file, new FileInfo(file).Length, 0, 0, error.Message));
            }
        }

        return layouts;
    }

    /// <summary>
    /// Every room of one layout, with the package the editor opens for it. The
    /// package comes from <see cref="RoomPackage.PathOf"/>, so a transition room
    /// opens the one shared package and nothing else.
    /// </summary>
    public static BridgeRooms Rooms(string layoutPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layoutPath);

        string path = System.IO.Path.GetFullPath(layoutPath);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"no layout at '{path}'", path);
        }

        Layout layout = CvrLayoutReader.Read(path);
        string game = GameFolderOf(path);
        var rooms = new List<BridgeRoom>(layout.Rooms.Count);

        foreach (Room room in layout.Rooms)
        {
            rooms.Add(new BridgeRoom(room.Name, room.Area, room.X, room.Z, room.SaveRoom, RoomPackage.PathOf(game, room.Name)));
        }

        return new BridgeRooms(path, System.IO.Path.GetFileName(path), rooms.Count, rooms);
    }

    /// <summary>The package path of one room: <c>Content/Level/&lt;AREA&gt;/&lt;ROOM&gt;.umap</c>.</summary>
    public static string PackagePath(string gameFolder, string room)
    {
        string game = System.IO.Path.GetFullPath(gameFolder);
        var check = Cvr.Core.Install.GameInstall.CheckGameFolder(game);

        if (!check.IsGame)
        {
            throw new ArgumentException(check.Why, nameof(gameFolder));
        }

        try
        {
            return RoomPackage.PathOf(game, room);
        }
        catch (ArgumentException error) when (error.ParamName == "room")
        {
            // The plugin prints this line to a person, so drop the .NET suffix.
            int cut = error.Message.IndexOf(" (Parameter", StringComparison.Ordinal);

            // No parameter name: the line goes to the panel unchanged.
            throw new ArgumentException(cut > 0 ? error.Message[..cut] : error.Message);
        }
    }

    /// <summary>
    /// The game folder of a layout: the folder above <c>Maps</c>. A layout outside a
    /// <c>Maps</c> folder is refused, because a room package cannot be placed then.
    /// </summary>
    public static string GameFolderOf(string layoutPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layoutPath);

        string path = System.IO.Path.GetFullPath(layoutPath);
        string maps = System.IO.Path.GetDirectoryName(path) ?? string.Empty;

        if (!string.Equals(System.IO.Path.GetFileName(maps), "Maps", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{path}' is not inside a Maps folder, so its game folder is unknown.", nameof(layoutPath));
        }

        return System.IO.Path.GetDirectoryName(maps) ?? throw new ArgumentException($"'{path}' has no game folder above it.", nameof(layoutPath));
    }
}
