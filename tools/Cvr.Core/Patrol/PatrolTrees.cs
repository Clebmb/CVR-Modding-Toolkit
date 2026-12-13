namespace Cvr.Core.Patrol;

using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

/// <summary>A behaviour tree or a task blueprint that cannot be read. The message is shown as it is.</summary>
public sealed class PatrolException : Exception
{
    public PatrolException(string message) : base(message) { }
}

/// <summary>One number of a patrol task, as its blueprint holds it.</summary>
public sealed record PatrolValue(string Name, string Value);

/// <summary>One node of a behaviour tree, with the task blueprint behind it.</summary>
public sealed record PatrolNode(
    string Name,
    string Kind,
    string Class,
    string Parent,
    IReadOnlyList<string> Children,
    bool Patrol,
    IReadOnlyList<PatrolValue> Values);

/// <summary>One behaviour tree that holds a patrol task.</summary>
public sealed record PatrolTree(string Name, string Path, long Bytes, int Nodes, int PatrolTasks, IReadOnlyList<PatrolNode> PatrolNodes, string Note);

/// <summary>Every behaviour tree of the game that holds a patrol task.</summary>
public sealed record PatrolReport(IReadOnlyList<PatrolTree> Trees, IReadOnlyList<string> Notes, int Milliseconds);

/// <summary>
/// Reads the patrol of the game's enemies. A tree is a <c>BT_*</c> package; its
/// nodes are exports of a <c>BT*</c> class, and a patrol task is a node whose class
/// or name says patrol. The numbers of that task are the numbers its own blueprint
/// (<c>BTT_*</c>) holds, which is where they can be read as a value.
/// </summary>
public static class PatrolTrees
{
    /// <summary>The folder name that holds the trees and their tasks.</summary>
    public const string AiFolder = "AI";

    /// <summary>The name a patrol task carries.</summary>
    public const string PatrolHint = "Patrol";

    /// <summary>The values a task blueprint holds that are a number or a range.</summary>
    public static PatrolReport Read(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var notes = new List<string>();

        string content = System.IO.Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new PatrolException($"the game has no Content folder at '{content}', so no behaviour tree was read.");
        }

        var trees = new List<PatrolTree>();
        Dictionary<string, string> blueprints = TaskBlueprints(content);

        foreach (string path in TreeFiles(content))
        {
            try
            {
                PatrolTree? tree = ReadTree(path, notes, blueprints);

                if (tree is not null) trees.Add(tree);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException or ArgumentException)
            {
                notes.Add($"{Path.GetFileName(path)}: {error.Message}");
            }
        }

        watch.Stop();

        return new PatrolReport(
            trees.OrderBy(tree => tree.Name, StringComparer.Ordinal).ToArray(),
            notes,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Every <c>BT_*</c> package whose bytes name a patrol, so only those are opened.</summary>
    private static IEnumerable<string> TreeFiles(string content)
    {
        byte[] hint = System.Text.Encoding.ASCII.GetBytes(PatrolHint);

        foreach (string file in Directory.EnumerateFiles(content, "BT_*.uasset", SearchOption.AllDirectories))
        {
            if (!Path.GetFileName(file).StartsWith("BT_", StringComparison.OrdinalIgnoreCase)) continue;
            if (Path.GetFileName(Path.GetDirectoryName(file) ?? string.Empty) is null) continue;

            if (System.IO.File.ReadAllBytes(file).AsSpan().IndexOf(hint) >= 0) yield return file;
        }
    }

    /// <summary>One tree, or null when it holds no patrol task.</summary>
    private static PatrolTree? ReadTree(string path, List<string> notes, IReadOnlyDictionary<string, string> blueprints)
    {
        byte[] file = System.IO.File.ReadAllBytes(path);
        UAsset asset = Load(path, file);
        var nodes = new List<PatrolNode>();

        foreach (Export export in asset.Exports)
        {
            string kind = export.GetExportClassType().ToString();

            if (!kind.StartsWith("BT", StringComparison.Ordinal)) continue;

            // The tree asset itself is the first export and is not a node.
            if (string.Equals(kind, "BehaviorTree", StringComparison.Ordinal)) continue;

            string name = export.ObjectName.ToString();
            string parent = ParentOf(asset, export);
            var children = ChildrenOf(asset, export);
            bool patrol = name.Contains(PatrolHint, StringComparison.OrdinalIgnoreCase)
                || kind.Contains(PatrolHint, StringComparison.OrdinalIgnoreCase);

            nodes.Add(new PatrolNode(name, KindOf(kind), kind, parent, children, patrol, Array.Empty<PatrolValue>()));
        }

        var patrolNodes = new List<PatrolNode>();
        var own = new List<string>();
        int patrolTasks = 0;

        foreach (PatrolNode node in nodes.Where(node => node.Patrol))
        {
            patrolTasks++;
            patrolNodes.Add(node with { Values = ValuesOf(path, node.Class, node.Name, own, blueprints) });
        }

        if (patrolTasks == 0) return null;

        notes.AddRange(own);

        return new PatrolTree(
            Path.GetFileNameWithoutExtension(path),
            path,
            file.LongLength,
            nodes.Count,
            patrolTasks,
            patrolNodes,
            string.Join(" ", own));
    }

    /// <summary>The numbers the task's own blueprint holds under <c>Default__&lt;class&gt;</c>.</summary>
    private static IReadOnlyList<PatrolValue> ValuesOf(string treePath, string taskClass, string taskName, List<string> notes, IReadOnlyDictionary<string, string> blueprints)
    {
        // A node instance is a class like BTT_FleaManPatrol_C, and its blueprint is BTT_FleaManPatrol.uasset beside the tree.
        string blueprintName = taskClass.EndsWith("_C", StringComparison.Ordinal) ? taskClass[..^2] : taskClass;

        if (!blueprintName.StartsWith("BTT", StringComparison.Ordinal))
        {
            notes.Add($"{taskName} is a {taskClass}, which is not a blueprint this build reads numbers from.");
            return Array.Empty<PatrolValue>();
        }

        // A task often sits beside its tree; a shared one sits under a common folder.
        string folder = Path.GetDirectoryName(treePath) ?? string.Empty;
        string beside = Path.Combine(folder, blueprintName + ".uasset");
        string blueprint = File.Exists(beside) ? beside : blueprints.TryGetValue(blueprintName, out string? found) ? found : beside;

        if (!File.Exists(blueprint))
        {
            notes.Add($"{taskName} needs {blueprintName}.uasset, and there is no file of that name under Content.");
            return Array.Empty<PatrolValue>();
        }

        UAsset asset = Load(blueprint, System.IO.File.ReadAllBytes(blueprint));
        NormalExport? defaults = asset.Exports
            .OfType<NormalExport>()
            .FirstOrDefault(export => export.ObjectName.ToString().StartsWith("Default__", StringComparison.Ordinal));

        if (defaults?.Data is null)
        {
            notes.Add($"{blueprintName}.uasset holds no default export, so its numbers were not read.");
            return Array.Empty<PatrolValue>();
        }

        var values = new List<PatrolValue>();

        foreach (var property in defaults.Data)
        {
            string name = property.Name.ToString();

            if (name.StartsWith("UberGraphFrame", StringComparison.Ordinal)) continue;

            switch (property)
            {
                case FloatPropertyData single:
                    values.Add(new PatrolValue(name, Number(single.Value)));
                    break;
                case DoublePropertyData wide:
                    values.Add(new PatrolValue(name, Number(wide.Value)));
                    break;
                case IntPropertyData whole:
                    values.Add(new PatrolValue(name, whole.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                case StructPropertyData range when range.Value is not null && HoldsRange(range):
                    float? low = range.Value.OfType<FloatPropertyData>().FirstOrDefault(item => item.Name.ToString() == "Min")?.Value;
                    float? high = range.Value.OfType<FloatPropertyData>().FirstOrDefault(item => item.Name.ToString() == "Max")?.Value;

                    if (low is not null && high is not null)
                    {
                        values.Add(new PatrolValue(name, $"{Number(low.Value)} to {Number(high.Value)}"));
                    }

                    break;
            }
        }

        return values;
    }

    /// <summary>A struct that holds Min and Max as numbers is a range this build can show.</summary>
    private static bool HoldsRange(StructPropertyData range) =>
        range.Value!.Any(item => item.Name.ToString() == "Min") && range.Value!.Any(item => item.Name.ToString() == "Max");

    private static string Number(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The kind of a node, from its class: a composite, a decorator, a service or a task.</summary>
    private static string KindOf(string kind)
    {
        if (kind.Contains("Decorator", StringComparison.Ordinal)) return "decorator";
        if (kind.Contains("Service", StringComparison.Ordinal)) return "service";
        if (kind.StartsWith("BTComposite", StringComparison.Ordinal)) return "composite";
        return "task";
    }

    /// <summary>The node this node hangs under, by the export index its <c>ParentNode</c> names.</summary>
    private static string ParentOf(UAsset asset, Export export)
    {
        if (export is not NormalExport normal || normal.Data is null) return string.Empty;

        ObjectPropertyData? parent = normal.Data.OfType<ObjectPropertyData>()
            .FirstOrDefault(property => property.Name.ToString() == "ParentNode");

        return NameOf(asset, parent?.Value.Index ?? 0);
    }

    /// <summary>The nodes under this one, from its arrays of links.</summary>
    private static IReadOnlyList<string> ChildrenOf(UAsset asset, Export export)
    {
        if (export is not NormalExport normal || normal.Data is null) return Array.Empty<string>();

        var names = new List<string>();

        foreach (ArrayPropertyData array in normal.Data.OfType<ArrayPropertyData>())
        {
            if (array.Name.ToString() is not ("Children" or "SubNodes" or "Decorators" or "Services")) continue;

            foreach (var item in array.Value.OfType<ObjectPropertyData>())
            {
                string name = NameOf(asset, item.Value.Index);

                if (name.Length > 0) names.Add(name);
            }
        }

        return names;
    }

    /// <summary>The name of an export or import by its package index, or empty for none.</summary>
    private static string NameOf(UAsset asset, int index)
    {
        if (index > 0 && index <= asset.Exports.Count) return asset.Exports[index - 1].ObjectName.ToString();

        if (index < 0 && -index <= asset.Imports.Count) return asset.Imports[-index - 1].ObjectName.ToString();

        return string.Empty;
    }

    /// <summary>Every task blueprint under Content, by file name, so a shared task is found.</summary>
    private static Dictionary<string, string> TaskBlueprints(string content)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string file in Directory.EnumerateFiles(content, "BTT_*.uasset", SearchOption.AllDirectories))
        {
            found.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        }

        return found;
    }

    private static UAsset Load(string path, byte[] file)
    {
        try
        {
            return new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error)
        {
            throw new PatrolException($"'{Path.GetFileName(path)}' ({file.Length} bytes) is not a package this build can open: {error.Message}");
        }
    }
}
