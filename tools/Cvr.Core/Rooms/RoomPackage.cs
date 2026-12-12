using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Rooms;

/// <summary>One actor in a room map, with its class and its place in the room.</summary>
/// <param name="Name">Export name, which is the actor's name in the map.</param>
/// <param name="Class">Class of the actor, such as <c>BP_CandleSmall_DAC_C</c>.</param>
/// <param name="X">Root component X, in centimetres.</param>
/// <param name="Y">Root component Y, in centimetres.</param>
/// <param name="Z">Root component Z, in centimetres.</param>
/// <param name="Pitch">Root component pitch, in degrees.</param>
/// <param name="Yaw">Root component yaw, in degrees.</param>
/// <param name="Roll">Root component roll, in degrees.</param>
public sealed record RoomActor(string Name, string Class, double X, double Y, double Z, double Pitch, double Yaw, double Roll)
{
    /// <summary>The class name without the <c>_C</c> a blueprint class ends with.</summary>
    public string Kind => Class.EndsWith("_C", StringComparison.Ordinal) ? Class[..^2] : Class;

    /// <summary>One line: the class, the name, and where it is.</summary>
    public string Describe() => $"{Kind} {Name} at ({X:0.##}, {Y:0.##}, {Z:0.##})";
}

/// <summary>What one room package holds.</summary>
/// <param name="Room">Room name, such as <c>DAC_000</c>.</param>
/// <param name="Path">The package that was read.</param>
/// <param name="Bytes">Size of the package.</param>
/// <param name="Actors">Every actor, in export order.</param>
/// <param name="Milliseconds">How long the read took.</param>
public sealed record RoomActorReport(string Room, string Path, long Bytes, IReadOnlyList<RoomActor> Actors, int Milliseconds)
{
    /// <summary>Actors per class, largest group first.</summary>
    public IReadOnlyList<(string Kind, int Count)> Kinds => Actors
        .GroupBy(actor => actor.Kind, StringComparer.Ordinal)
        .Select(group => (group.Key, group.Count()))
        .OrderByDescending(group => group.Item2)
        .ThenBy(group => group.Key, StringComparer.Ordinal)
        .ToArray();
}

/// <summary>What came back from writing a package out again and comparing it.</summary>
/// <param name="Path">The package that was read.</param>
/// <param name="CopyPath">Where the copy went.</param>
/// <param name="Bytes">Size of the original package.</param>
/// <param name="SameBytes">True when the copy is byte for byte the same as the original.</param>
/// <param name="SameActors">True when the copy reads back with the same actor list.</param>
/// <param name="Actors">Number of actors in the list.</param>
/// <param name="ReadMilliseconds">How long reading took.</param>
/// <param name="WriteMilliseconds">How long writing took.</param>
public sealed record WriteCheck(string Path, string CopyPath, long Bytes, bool SameBytes, bool SameActors, int Actors, int ReadMilliseconds, int WriteMilliseconds);

/// <summary>
/// Reads one room map and lists its actors. This is the phase 12 spike: it answers
/// whether a room can be read without the editor, and whether it can be written
/// back without losing anything.
/// </summary>
/// <remarks>
/// The package reader is <c>UAssetAPI</c>. An actor is an export that names a root
/// component; its place comes from that component's <c>RelativeLocation</c> and
/// <c>RelativeRotation</c>. This build reads; it does not edit a room.
/// </remarks>
public static class RoomPackage
{
    /// <summary>Read a room package and list its actors.</summary>
    public static RoomActorReport Read(string room, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"no room package at '{path}'", path);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        UAsset asset = Load(path);
        List<RoomActor> actors = Actors(asset);
        watch.Stop();

        return new RoomActorReport(room, path, new FileInfo(path).Length, actors, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Read a package, write it to <paramref name="copyPath"/> with the package
    /// reader, and say whether the copy is the same bytes and still lists the same
    /// actors. The original is never changed.
    /// </summary>
    public static WriteCheck Check(string room, string path, string copyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(copyPath);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"no room package at '{path}'", path);
        }

        var read = System.Diagnostics.Stopwatch.StartNew();
        UAsset asset = Load(path);
        List<RoomActor> before = Actors(asset);
        read.Stop();

        string? folder = System.IO.Path.GetDirectoryName(copyPath);

        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        var write = System.Diagnostics.Stopwatch.StartNew();
        asset.Write(copyPath);
        write.Stop();

        byte[] original = File.ReadAllBytes(path);
        byte[] copy = File.ReadAllBytes(copyPath);
        List<RoomActor> after = Actors(Load(copyPath));

        return new WriteCheck(
            path,
            copyPath,
            original.Length,
            original.AsSpan().SequenceEqual(copy),
            before.SequenceEqual(after),
            before.Count,
            (int)read.ElapsedMilliseconds,
            (int)write.ElapsedMilliseconds);
    }

    /// <summary>The package path of a room: <c>Content/Level/&lt;AREA&gt;/&lt;ROOM&gt;.umap</c>.</summary>
    public static string PathOf(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        // Every transition room shares one package.
        if (room.StartsWith("Transition", StringComparison.Ordinal))
        {
            return System.IO.Path.Combine(gameFolder, "Content", "Level", "Transition", "Transition.umap");
        }

        int mark = room.IndexOf('_', StringComparison.Ordinal);

        if (mark <= 0)
        {
            throw new ArgumentException($"'{room}' is not a room name; it needs an area code and an index, like DAC_000.", nameof(room));
        }

        string area = room[..mark];

        return System.IO.Path.Combine(gameFolder, "Content", "Level", area, room + ".umap");
    }

    internal static UAsset Load(string path) => new(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

    internal static List<RoomActor> Actors(UAsset asset)
    {
        var actors = new List<RoomActor>();

        foreach (Export export in asset.Exports)
        {
            if (export is not NormalExport normal || normal.Data is null) continue;

            ObjectPropertyData? root = normal.Data.OfType<ObjectPropertyData>().FirstOrDefault(property => property.Name.ToString() == "RootComponent");

            if (root is null) continue;

            (double x, double y, double z) = (0, 0, 0);
            (double pitch, double yaw, double roll) = (0, 0, 0);

            if (root.Value.Index > 0 && root.Value.Index <= asset.Exports.Count
                && asset.Exports[root.Value.Index - 1] is NormalExport component
                && component.Data is not null)
            {
                VectorPropertyData? location = Find<VectorPropertyData>(component, "RelativeLocation");

                if (location is not null)
                {
                    x = location.Value.X;
                    y = location.Value.Y;
                    z = location.Value.Z;
                }

                RotatorPropertyData? rotation = Find<RotatorPropertyData>(component, "RelativeRotation");

                if (rotation is not null)
                {
                    pitch = rotation.Value.Pitch;
                    yaw = rotation.Value.Yaw;
                    roll = rotation.Value.Roll;
                }
            }

            actors.Add(new RoomActor(
                export.ObjectName.ToString(),
                export.GetExportClassType().ToString(),
                x,
                y,
                z,
                pitch,
                yaw,
                roll));
        }

        return actors;
    }

    private static T? Find<T>(NormalExport export, string name)
        where T : PropertyData
    {
        if (export.Data is null) return null;

        foreach (PropertyData property in export.Data)
        {
            if (property is StructPropertyData structure
                && structure.Name.ToString() == name
                && structure.Value?.FirstOrDefault(item => item is T) is T found)
            {
                return found;
            }
        }

        return null;
    }
}
