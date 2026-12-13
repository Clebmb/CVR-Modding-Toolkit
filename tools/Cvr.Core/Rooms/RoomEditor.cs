using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Rooms;

/// <summary>A room edit that cannot be done safely. The message is shown as it is.</summary>
public sealed class RoomEditException : Exception
{
    public RoomEditException(string message) : base(message) { }
}

/// <summary>What an install of one edited package did.</summary>
/// <param name="Room">Room name, such as <c>DAC_000</c>.</param>
/// <param name="Source">The edited copy that was installed.</param>
/// <param name="Target">The package in the game folder.</param>
/// <param name="Backup">The file that was there, kept as <c>.bak</c>, or null.</param>
/// <param name="Bytes">Size of the installed package.</param>
/// <param name="Sha256">Hash of the installed package.</param>
public sealed record RoomInstallResult(string Room, string Source, string Target, string? Backup, long Bytes, string Sha256);

/// <summary>One run of bytes that differ between the package before and after an edit.</summary>
/// <param name="Offset">Byte offset of the run.</param>
/// <param name="Length">Length of the run in bytes.</param>
public sealed record ByteChange(long Offset, int Length);

/// <summary>Where an actor stands and which way it faces, as an edit asks for it.</summary>
public sealed record ActorPlace(double X, double Y, double Z, double Pitch, double Yaw, double Roll)
{
    public static ActorPlace Of(RoomActor actor) => new(actor.X, actor.Y, actor.Z, actor.Pitch, actor.Yaw, actor.Roll);
}

/// <summary>
/// What one room edit did: the files, the bytes, the hashes, the actors before and
/// after, and the checks that were made on the written copy.
/// </summary>
public sealed record RoomEditResult(
    string Room,
    string Kind,
    string Actor,
    string Source,
    string Output,
    string? Backup,
    long BytesBefore,
    long BytesAfter,
    string Sha256Before,
    string Sha256After,
    int ChangedBytes,
    IReadOnlyList<ByteChange> Changes,
    IReadOnlyList<RoomActor> ActorsBefore,
    IReadOnlyList<RoomActor> ActorsAfter,
    int Added,
    int Removed,
    int Changed,
    bool ActorsMatch,
    bool OthersUnchanged,
    bool Parses,
    string Summary);

/// <summary>
/// Edits one room package without Unreal: move or rotate an actor, copy an actor
/// beside itself, or delete an actor.
/// </summary>
/// <remarks>
/// Every edit works on a copy. The copy is written to a temporary file, read back,
/// and checked against what was asked: the actors that should be there are there,
/// and every other actor is unchanged. Only then does the copy replace the output
/// path, and an output that was already there is kept as <c>.bak</c>. When the
/// check fails, or when the package holds a reference this editor cannot move
/// safely, the edit refuses with a plain reason and nothing is written.
/// </remarks>
public static class RoomEditor
{
    /// <summary>Move an actor to a place, and turn it when a rotation is given.</summary>
    public static RoomEditResult Move(string room, string path, string actor, ActorPlace place, string output, bool rotate = false) =>
        Apply(room, path, output, "move", actor, asset =>
        {
            NormalExport export = Actor(asset, actor);
            int component = RootComponent(asset, export);
            SetPlace(asset, component, place, rotate);
            return null;
        });

    /// <summary>
    /// Move one part of an actor to a place, and turn it when a rotation is given.
    /// A layer holds its place on its PaperTileMap part, not on its root, so this
    /// asks for the part by name.
    /// </summary>
    public static RoomEditResult MovePart(string room, string path, string actor, string part, ActorPlace place, string output, bool rotate = false) =>
        Apply(room, path, output, "move part", actor, asset =>
        {
            NormalExport export = Actor(asset, actor);
            int component = PartOf(asset, export, part);
            SetPlace(asset, component, place, rotate);
            return null;
        });

    /// <summary>
    /// Put an edited copy into the game folder, as its own step. The package that is
    /// there is kept as <c>.bak</c>. Nothing in this editor calls this; the caller
    /// has to ask for it.
    /// </summary>
    public static RoomInstallResult Install(string room, string gameFolder, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(room);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new RoomEditException($"no edited package at '{path}'");
        }

        string target = RoomPackage.PathOf(gameFolder, room);
        string? folder = Path.GetDirectoryName(target);

        if (folder is null)
        {
            throw new RoomEditException($"'{target}' is not a file path");
        }

        Directory.CreateDirectory(folder);

        string? backup = File.Exists(target) ? target + ".bak" : null;

        if (backup is not null)
        {
            File.Copy(target, backup, overwrite: true);
        }

        File.Copy(path, target, overwrite: true);

        byte[] bytes = File.ReadAllBytes(target);

        // Read the installed file again, so an install cannot report a package the
        // reader cannot open.
        try
        {
            RoomPackage.Read(room, target);
        }
        catch (Exception error) when (error is not RoomEditException)
        {
            throw new RoomEditException($"the installed package did not read back: {error.Message}");
        }

        return new RoomInstallResult(room, Path.GetFullPath(path), target, backup, bytes.Length, Hash(bytes));
    }

    /// <summary>
    /// Refuse an edit that writes into the game's own room packages. The copy must
    /// go somewhere else, and only an explicit install puts it in the game folder.
    /// </summary>
    public static void RefuseGameWrite(string gameFolder, string output)
    {
        string levels = Path.GetFullPath(Path.Combine(gameFolder, "Content", "Level"));
        string target = Path.GetFullPath(output);

        if (target.StartsWith(levels, StringComparison.OrdinalIgnoreCase))
        {
            throw new RoomEditException($"'{target}' is in the game's own room folder. Write the copy somewhere else, then install it with the install step.");
        }
    }

    /// <summary>Copy an actor, its parts, and its place, moved by an offset.</summary>
    public static RoomEditResult Duplicate(string room, string path, string actor, double dx, double dy, double dz, string output) =>
        Apply(room, path, output, "duplicate", actor, asset => CopyActor(asset, actor, dx, dy, dz));

    /// <summary>
    /// Put a copy of an actor at a place that is given, so a person can click where
    /// a thing goes. The copy keeps the actor's class and every part it owns.
    /// </summary>
    public static RoomEditResult Place(string room, string path, string actor, ActorPlace place, string output, bool rotate = true) =>
        Apply(room, path, output, "place", actor, asset =>
        {
            CopyActor(asset, actor, 0, 0, 0);

            NormalExport copy = asset.Exports
                .OfType<NormalExport>()
                .Last(export => export.ObjectName.ToString().StartsWith(actor + "_copy", StringComparison.Ordinal)
                    && export.Data is not null
                    && export.Data.Any(property => property.Name.ToString() == "RootComponent"));

            SetPlace(asset, RootComponent(asset, copy), place, rotate);

            return $"{copy.ObjectName} placed at ({place.X:0.##}, {place.Y:0.##}, {place.Z:0.##})";
        });

    /// <summary>Delete an actor and every part it owns.</summary>
    public static RoomEditResult Delete(string room, string path, string actor, string output) =>
        Apply(room, path, output, "delete", actor, asset => DeleteActor(asset, actor));

    /// <summary>
    /// Set one property of one actor in a copy of the package. The copy is read back
    /// and must hold the value that was asked for; anything else writes nothing.
    /// </summary>
    public static RoomEditResult SetProperty(
        string room,
        string path,
        string actor,
        string owner,
        string name,
        string part,
        string value,
        string output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        string expected = string.Empty;
        string where = string.IsNullOrEmpty(part) ? name : $"{name}.{part}";

        return Apply(
            room,
            path,
            output,
            "set",
            actor,
            asset =>
            {
                NormalExport export = Actor(asset, actor);
                PropertyData property = ActorProperties.Find(asset, export, owner, name)
                    ?? throw new RoomEditException($"{actor} has no property named '{name}' in its {owner}, so nothing was written");

                if (!ActorProperties.CanWrite(property, part))
                {
                    throw new RoomEditException($"{where} is not a value this build writes, so nothing was written");
                }

                expected = ActorProperties.Set(asset, property, part, value);

                return $"{actor}: {where} set to {expected}";
            },
            written =>
            {
                NormalExport export = Actor(written, actor);
                PropertyData? property = ActorProperties.Find(written, export, owner, name);

                if (property is null) return $"{name} is not in the written copy";

                string now = ActorProperties.Format(property, part);

                return string.Equals(now, expected, StringComparison.Ordinal)
                    ? null
                    : $"{where} read back as '{now}' instead of '{expected}'";
            });
    }

    /// <summary>The export of one actor by name, for a reader that needs its properties.</summary>
    internal static NormalExport ActorExport(UAsset asset, string actor) => Actor(asset, actor);

    private static RoomEditResult Apply(
        string room,
        string path,
        string output,
        string kind,
        string actor,
        Func<UAsset, string?> edit,
        Func<UAsset, string?>? verify = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        if (!File.Exists(path))
        {
            throw new RoomEditException($"no room package at '{path}'");
        }

        string target = Path.GetFullPath(output);
        string source = Path.GetFullPath(path);
        string? folder = Path.GetDirectoryName(target);

        if (folder is null)
        {
            throw new RoomEditException($"'{target}' is not a file path");
        }

        Directory.CreateDirectory(folder);

        // The edit is made on a copy. The original file is never opened for writing.
        UAsset asset = RoomPackage.Load(source);
        List<RoomActor> before = RoomPackage.Actors(asset);
        string? note = edit(asset);

        string temp = Path.Combine(folder, "." + Path.GetFileName(target) + ".edit-" + Guid.NewGuid().ToString("n")[..8]);

        try
        {
            asset.Write(temp);

            UAsset written = RoomPackage.Load(temp);
            List<RoomActor> after = RoomPackage.Actors(written);
            bool parses = true;

            (bool actorsMatch, bool othersUnchanged, int added, int removed, int changed) = Compare(kind, actor, before, after);

            if (!parses || !actorsMatch || !othersUnchanged)
            {
                throw new RoomEditException(
                    $"the written copy did not read back as asked ({added} added, {removed} removed, {changed} changed), so nothing was written");
            }

            string? problem = verify?.Invoke(written);

            if (problem is not null)
            {
                throw new RoomEditException($"{problem}, so nothing was written");
            }

            byte[] original = File.ReadAllBytes(source);
            byte[] copy = File.ReadAllBytes(temp);

            string? backup = Backup(target);
            File.Move(temp, target, overwrite: true);

            string hashBefore = Hash(original);
            string hashAfter = Hash(copy);
            List<ByteChange> changes = Diff(original, copy);

            string summary = note ?? $"{actor} {Verb(kind)} in {room}";

            return new RoomEditResult(
                room,
                kind,
                actor,
                source,
                target,
                backup,
                original.Length,
                copy.Length,
                hashBefore,
                hashAfter,
                changes.Sum(change => change.Length),
                changes,
                before,
                after,
                added,
                removed,
                changed,
                actorsMatch,
                othersUnchanged,
                parses,
                summary);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>Move and, when asked, turn one component.</summary>
    private static void SetPlace(UAsset asset, int componentIndex, ActorPlace place, bool rotate)
    {
        NormalExport component = (NormalExport)asset.Exports[componentIndex - 1];
        StructPropertyData? location = component.Data?
            .OfType<StructPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "RelativeLocation");

        VectorPropertyData? vector = location?.Value?.OfType<VectorPropertyData>().FirstOrDefault();

        if (vector is null)
        {
            throw new RoomEditException($"{component.ObjectName} holds no place to move, so nothing was written");
        }

        vector.Value = new FVector(place.X, place.Y, place.Z);

        if (!rotate)
        {
            return;
        }

        StructPropertyData? rotation = component.Data?
            .OfType<StructPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "RelativeRotation");

        RotatorPropertyData? rotator = rotation?.Value?.OfType<RotatorPropertyData>().FirstOrDefault();

        if (rotator is null)
        {
            throw new RoomEditException($"{component.ObjectName} holds no rotation to change, so nothing was written");
        }

        rotator.Value = new FRotator(place.Pitch, place.Yaw, place.Roll);
    }

    /// <summary>
    /// Copy an actor and every export it owns, point the copies at each other, add
    /// the actor to the level's actor list, and move the copy by the offset.
    /// </summary>
    private static string CopyActor(UAsset asset, string actor, double dx, double dy, double dz)
    {
        int index = asset.Exports.IndexOf(Actor(asset, actor)) + 1;
        int[] owned = Enumerable.Range(1, asset.Exports.Count)
            .Where(candidate => asset.Exports[candidate - 1].OuterIndex.Index == index)
            .ToArray();

        LevelExport? level = asset.Exports.OfType<LevelExport>().FirstOrDefault();

        if (level is null)
        {
            throw new RoomEditException("the package has no level actor list, so a copy cannot be added safely, and nothing was written");
        }

        int[] order = new[] { index }.Concat(owned).ToArray();
        var map = new Dictionary<int, int>();

        for (int step = 0; step < order.Length; step++)
        {
            map[order[step]] = asset.Exports.Count + 1 + step;
        }

        foreach (int old in order)
        {
            Export original = asset.Exports[old - 1];
            Export copy = (Export)original.Clone();

            if (copy is NormalExport normal && original is NormalExport source && source.Data is not null)
            {
                normal.Data = source.Data.Select(DeepCopy).ToList();
            }

            copy.Asset = asset;
            Detach(copy);
            asset.Exports.Add(copy);
        }

        int copyIndex = map[index];
        string name = FreeName(asset, actor);

        asset.Exports[copyIndex - 1].ObjectName = new FName(asset, name, 0);

        foreach (int old in order)
        {
            Export export = asset.Exports[map[old] - 1];
            Remap(export, pointer => map.TryGetValue(pointer, out int mapped) ? mapped : pointer);
        }

        NormalExport copyActor = (NormalExport)asset.Exports[copyIndex - 1];
        int component = RootComponent(asset, copyActor);
        NormalExport root = (NormalExport)asset.Exports[component - 1];
        StructPropertyData? location = root.Data?
            .OfType<StructPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "RelativeLocation");
        VectorPropertyData? vector = location?.Value?.OfType<VectorPropertyData>().FirstOrDefault();

        if (vector is null)
        {
            throw new RoomEditException($"{actor} holds no place to copy, so nothing was written");
        }

        FVector place = vector.Value;
        vector.Value = new FVector(place.X + dx, place.Y + dy, place.Z + dz);
        level.Actors.Add(new FPackageIndex(copyIndex));

        return $"{name} copied beside {actor} at ({vector.Value.X:0.##}, {vector.Value.Y:0.##}, {vector.Value.Z:0.##})";
    }

    /// <summary>Delete an actor and its parts, and take it out of the level's actor list.</summary>
    private static string DeleteActor(UAsset asset, string actor)
    {
        int index = asset.Exports.IndexOf(Actor(asset, actor)) + 1;
        var removed = new HashSet<int>(
            Enumerable.Range(1, asset.Exports.Count).Where(candidate => asset.Exports[candidate - 1].OuterIndex.Index == index))
        {
            index,
        };

        LevelExport? level = asset.Exports.OfType<LevelExport>().FirstOrDefault();
        var users = new List<string>();

        for (int candidate = 1; candidate <= asset.Exports.Count; candidate++)
        {
            if (removed.Contains(candidate)) continue;

            Export export = asset.Exports[candidate - 1];

            foreach (int pointer in Pointers(export))
            {
                if (!removed.Contains(pointer)) continue;

                bool listedByLevel = export == level && level.Actors.Any(item => item.Index == pointer);

                if (!listedByLevel)
                {
                    users.Add($"{export.ObjectName} uses {asset.Exports[pointer - 1].ObjectName}");
                }
            }
        }

        if (users.Count > 0)
        {
            throw new RoomEditException($"{actor} is used by {string.Join(" and ", users.Distinct(StringComparer.Ordinal))}, so it cannot be deleted, and nothing was written");
        }

        if (level is not null)
        {
            foreach (int pointer in removed)
            {
                level.Actors.RemoveAll(item => item.Index == pointer);
            }
        }

        int Shift(int old) => old - removed.Count(candidate => candidate < old);

        foreach (int old in removed.OrderByDescending(candidate => candidate))
        {
            asset.Exports.RemoveAt(old - 1);

            if (old - 1 < asset.DependsMap.Count)
            {
                asset.DependsMap.RemoveAt(old - 1);
            }
        }

        foreach (Export export in asset.Exports)
        {
            Remap(export, Shift);
        }

        return $"{actor} deleted with {removed.Count - 1} of its own parts";
    }

    private static NormalExport Actor(UAsset asset, string name)
    {
        NormalExport? found = asset.Exports
            .OfType<NormalExport>()
            .FirstOrDefault(export => export.Data is not null
                && export.ObjectName.ToString() == name
                && export.Data.Any(property => property.Name.ToString() == "RootComponent"));

        return found ?? throw new RoomEditException($"no actor named '{name}' in this package, so nothing was written");
    }

    private static int PartOf(UAsset asset, NormalExport actor, string part)
    {
        ObjectPropertyData? property = actor.Data?
            .OfType<ObjectPropertyData>()
            .FirstOrDefault(item => item.Name.ToString() == part);

        if (property is null || property.Value.Index <= 0 || property.Value.Index > asset.Exports.Count)
        {
            throw new RoomEditException($"{actor.ObjectName} holds no part named '{part}', so nothing was moved");
        }

        return property.Value.Index;
    }

    private static int RootComponent(UAsset asset, NormalExport actor)
    {
        ObjectPropertyData? root = actor.Data?
            .OfType<ObjectPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "RootComponent");

        if (root is null || root.Value.Index <= 0 || root.Value.Index > asset.Exports.Count)
        {
            throw new RoomEditException($"{actor.ObjectName} has no part with a place, so nothing was written");
        }

        return root.Value.Index;
    }

    /// <summary>A name no export in this package uses yet: <c>NAME_copy</c>, then <c>NAME_copy2</c>.</summary>
    private static string FreeName(UAsset asset, string name)
    {
        var used = new HashSet<string>(asset.Exports.Select(export => export.ObjectName.ToString()), StringComparer.Ordinal);

        string candidate = name + "_copy";

        for (int step = 2; used.Contains(candidate); step++)
        {
            candidate = name + "_copy" + step;
        }

        return candidate;
    }

    /// <summary>
    /// What the edit should have done to the actor list, and what it did. The named
    /// actor must be the only one that differs.
    /// </summary>
    private static (bool ActorsMatch, bool OthersUnchanged, int Added, int Removed, int Changed) Compare(
        string kind,
        string actor,
        IReadOnlyList<RoomActor> before,
        IReadOnlyList<RoomActor> after)
    {
        Dictionary<string, RoomActor> start = before.ToDictionary(item => item.Name, StringComparer.Ordinal);
        Dictionary<string, RoomActor> end = after.ToDictionary(item => item.Name, StringComparer.Ordinal);

        int added = end.Keys.Count(name => !start.ContainsKey(name));
        int removed = start.Keys.Count(name => !end.ContainsKey(name));
        int changed = start.Keys.Count(name => end.TryGetValue(name, out RoomActor? now) && now != start[name]);

        bool expected = kind switch
        {
            "delete" => added == 0 && removed == 1 && !end.ContainsKey(actor),
            "duplicate" or "place" => added == 1 && removed == 0 && start.Keys.All(end.ContainsKey) && changed == 0,
            _ => added == 0 && removed == 0 && changed <= 1 && start.ContainsKey(actor) && end.ContainsKey(actor),
        };

        bool othersUnchanged = kind is "duplicate" or "place"
            ? start.All(pair => end.TryGetValue(pair.Key, out RoomActor? now) && now == pair.Value)
            : start.Where(pair => pair.Key != actor).All(pair => end.TryGetValue(pair.Key, out RoomActor? now) && now == pair.Value)
                && (kind == "delete" || end.Count == start.Count);

        return (expected, othersUnchanged, added, removed, changed);
    }

    private static string Verb(string kind) => kind switch
    {
        "duplicate" => "copied",
        "delete" => "deleted",
        "place" => "placed",
        "set" => "changed",
        _ => "moved",
    };

    /// <summary>Keep the file that is at the output path as <c>.bak</c>, the way install does.</summary>
    private static string? Backup(string target)
    {
        if (!File.Exists(target)) return null;

        string backup = target + ".bak";
        File.Copy(target, backup, overwrite: true);

        return backup;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>Every run of bytes that differs, with a cap so a small edit reports a small list.</summary>
    private static List<ByteChange> Diff(byte[] before, byte[] after)
    {
        var changes = new List<ByteChange>();
        int limit = Math.Min(before.Length, after.Length);
        int start = -1;

        for (int index = 0; index < limit; index++)
        {
            bool differs = before[index] != after[index];

            if (differs && start < 0)
            {
                start = index;
            }
            else if (!differs && start >= 0)
            {
                changes.Add(new ByteChange(start, index - start));
                start = -1;
            }
        }

        if (start >= 0)
        {
            changes.Add(new ByteChange(start, limit - start));
        }

        if (after.Length > limit)
        {
            changes.Add(new ByteChange(limit, after.Length - limit));
        }
        else if (before.Length > limit)
        {
            changes.Add(new ByteChange(limit, before.Length - limit));
        }

        return changes;
    }

    /// <summary>A property and everything under it, with no shared lists with the original.</summary>
    private static PropertyData DeepCopy(PropertyData property)
    {
        PropertyData copy = (PropertyData)property.Clone();

        switch (copy)
        {
            case StructPropertyData structure when structure.Value is not null:
                structure.Value = structure.Value.Select(DeepCopy).ToList();
                break;
            case ArrayPropertyData array when array.Value is not null:
                array.Value = array.Value.Select(DeepCopy).ToArray();
                break;
        }

        return copy;
    }

    /// <summary>Every export index this export points at, from its data and its dependencies.</summary>
    private static IEnumerable<int> Pointers(Export export)
    {
        var found = new List<int>();

        Walk(export, value =>
        {
            foreach (FPackageIndex pointer in Pointers(value))
            {
                found.Add(pointer.Index);
            }
        });

        return found;
    }

    private static IEnumerable<FPackageIndex> Pointers(object value)
    {
        foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.FieldType == typeof(FPackageIndex) && field.GetValue(value) is FPackageIndex pointer)
            {
                yield return pointer;
            }
            else if (field.FieldType == typeof(List<FPackageIndex>) && field.GetValue(value) is List<FPackageIndex> list)
            {
                foreach (FPackageIndex item in list) yield return item;
            }
        }

        foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
            if (property.Name is "RawValue" or "DefaultValue") continue;
            if (Skip(property.PropertyType)) continue;

            object? held;

            try
            {
                held = property.GetValue(value);
            }
            catch
            {
                continue;
            }

            if (held is FPackageIndex single)
            {
                yield return single;
            }
            else if (held is List<FPackageIndex> many)
            {
                foreach (FPackageIndex item in many) yield return item;
            }
        }
    }

    /// <summary>
    /// Give a copied export its own pointers and dependency lists, so moving one in
    /// the copy cannot move one in the export it was copied from.
    /// </summary>
    private static void Detach(object root)
    {
        Walk(root, value =>
        {
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(FPackageIndex) && field.GetValue(value) is FPackageIndex pointer)
                {
                    field.SetValue(value, new FPackageIndex(pointer.Index));
                }
                else if (field.FieldType == typeof(List<FPackageIndex>) && field.GetValue(value) is List<FPackageIndex> list)
                {
                    field.SetValue(value, list.Select(item => new FPackageIndex(item.Index)).ToList());
                }
            }

            foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
                if (property.Name is "RawValue" or "DefaultValue") continue;

                if (property.PropertyType == typeof(FPackageIndex) && property.GetValue(value) is FPackageIndex single)
                {
                    property.SetValue(value, new FPackageIndex(single.Index));
                }
            }
        });
    }

    /// <summary>Point every export index in one export at its new place.</summary>
    private static void Remap(Export export, Func<int, int> map)
    {
        export.OuterIndex.Index = map(export.OuterIndex.Index);
        export.ClassIndex.Index = map(export.ClassIndex.Index);
        export.SuperIndex.Index = map(export.SuperIndex.Index);
        export.TemplateIndex.Index = map(export.TemplateIndex.Index);

        Walk(export, value =>
        {
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(FPackageIndex) && field.GetValue(value) is FPackageIndex pointer)
                {
                    pointer.Index = map(pointer.Index);
                }
                else if (field.FieldType == typeof(List<FPackageIndex>) && field.GetValue(value) is List<FPackageIndex> list)
                {
                    foreach (FPackageIndex item in list) item.Index = map(item.Index);
                }
            }

            foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
                if (property.Name is "RawValue" or "DefaultValue") continue;
                if (Skip(property.PropertyType)) continue;

                object? held;

                try
                {
                    held = property.GetValue(value);
                }
                catch
                {
                    continue;
                }

                if (held is FPackageIndex single)
                {
                    single.Index = map(single.Index);
                }
                else if (held is List<FPackageIndex> many)
                {
                    foreach (FPackageIndex item in many) item.Index = map(item.Index);
                }
            }
        });
    }

    /// <summary>Visit the export and every object under it, once each, without reading the package again.</summary>
    private static void Walk(object root, Action<object> visit)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            object current = stack.Pop();

            if (current is string || current is StringBuilder || !seen.Add(current)) continue;

            visit(current);

            foreach (FieldInfo field in current.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (Skip(field.FieldType)) continue;

                Push(field.GetValue(current));
            }

            foreach (PropertyInfo property in current.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
                if (property.Name is "RawValue" or "DefaultValue") continue;
                if (Skip(property.PropertyType)) continue;

                object? value;

                try
                {
                    value = property.GetValue(current);
                }
                catch
                {
                    continue;
                }

                Push(value);
            }
        }

        void Push(object? value)
        {
            if (value is null) return;
            if (value is string || value is UAsset || value is FName || value is FString || value is INameMap) return;
            if (value.GetType().IsPrimitive || value.GetType().IsEnum) return;

            if (value is System.Collections.IEnumerable items)
            {
                foreach (object item in items)
                {
                    if (item is FPackageIndex) continue;
                    if (item is not null && item.GetType().IsClass) stack.Push(item);
                }

                return;
            }

            if (value.GetType().IsClass) stack.Push(value);
        }
    }

    private static bool Skip(Type type) =>
        type.IsPrimitive
        || type.IsEnum
        || type == typeof(string)
        || type == typeof(FName)
        || type == typeof(FString)
        || type == typeof(UAsset)
        || typeof(INameMap).IsAssignableFrom(type);
}
