using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cvr.Core.Hooks;

/// <summary>A folder that is not a hook mod, or a hook that cannot be loaded. The message is shown as it is.</summary>
public sealed class HookException : Exception
{
    public HookException(string message) : base(message) { }
}

/// <summary>One mod the host loaded, and what it asked for.</summary>
/// <param name="Name">Name the manifest gives, or the class name.</param>
/// <param name="Version">Version from the manifest, or <c>0.0.0</c>.</param>
/// <param name="File">The assembly, relative to the mod folder.</param>
/// <param name="Events">Event names this mod asked for.</param>
/// <param name="Handlers">How many handlers it registered.</param>
public sealed record LoadedHookMod(string Name, string Version, string File, IReadOnlyList<string> Events, int Handlers);

/// <summary>What one event did, after every hook that asked for it had its turn.</summary>
/// <param name="Event">The event that fired.</param>
/// <param name="Room">Room it happened in.</param>
/// <param name="Subject">Enemy class, chest actor or door side.</param>
/// <param name="ItemIn">The item the game offered.</param>
/// <param name="Item">The item after the hooks ran.</param>
/// <param name="AmountIn">The amount the game gave.</param>
/// <param name="Amount">The amount after the hooks ran.</param>
/// <param name="Allowed">Whether the game may still do it.</param>
/// <param name="Steps">One line for each hook that ran.</param>
/// <param name="Errors">One line for each hook that stopped with an error.</param>
public sealed record HookOutcome(
    GameEvent Event,
    string Room,
    string Subject,
    string ItemIn,
    string Item,
    double AmountIn,
    double Amount,
    bool Allowed,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> Errors)
{
    /// <summary>True when a hook changed what the game would do. A note alone does not count.</summary>
    public bool Changed =>
        Math.Abs(Amount - AmountIn) > double.Epsilon
        || !string.Equals(Item, ItemIn, StringComparison.Ordinal)
        || !Allowed;
}

/// <summary>
/// Loads C# mods and fires game events through them. No editor, no game and no
/// server: a mod folder, the assemblies it names, and this host.
/// </summary>
/// <remarks>
/// A mod assembly is loaded into its own collectible context, while the toolkit's
/// own assemblies come from the host, so a mod and the toolkit share one
/// <see cref="ICvrMod"/>. A hook that throws loses only its own change: the error
/// is reported and the next hook still runs.
/// </remarks>
public sealed class HookHost : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly List<Subscription> _subscriptions = new();
    private readonly List<LoadedHookMod> _mods = new();
    private readonly List<AssemblyLoadContext> _contexts = new();
    private readonly List<ICvrMod> _loaded = new();

    /// <summary>The mods that loaded, in load order.</summary>
    public IReadOnlyList<LoadedHookMod> Mods => _mods;

    /// <summary>How many handlers the mods registered in total.</summary>
    public int Handlers => _subscriptions.Count;

    /// <summary>
    /// Load a mod folder: its <c>mod.json</c> names the hook assemblies. Without a
    /// manifest, every DLL in the folder is a candidate.
    /// </summary>
    public static HookHost Load(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new HookException("no mod folder was named");
        }

        string root = Path.GetFullPath(folder);

        if (!Directory.Exists(root))
        {
            throw new HookException($"no mod folder at '{root}'");
        }

        (string name, string version, List<string> files) = Manifest(root);
        var host = new HookHost();

        foreach (string file in files)
        {
            string path = Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(path))
            {
                throw new HookException($"'{file}' is named in the manifest but is not in '{root}'");
            }

            host.LoadOne(root, path, name, version);
        }

        if (host._mods.Count == 0)
        {
            throw new HookException($"'{root}' holds no class that implements ICvrMod, so no hook would fire");
        }

        return host;
    }

    /// <summary>Fire one event through every hook that asked for it.</summary>
    public HookOutcome Fire(HookCall call)
    {
        ArgumentNullException.ThrowIfNull(call);

        var steps = new List<string>();
        var errors = new List<string>();
        double amountIn = call.Amount;
        string itemIn = call.Item;

        foreach (Subscription subscription in _subscriptions.Where(item => item.Event == call.Event).ToArray())
        {
            double amount = call.Amount;
            string item = call.Item;
            bool allowed = call.Allowed;
            string note = call.Note;

            try
            {
                subscription.Handler(call);
            }
            catch (Exception error)
            {
                // A hook that throws loses only its own change.
                call.Amount = amount;
                call.Item = item;
                call.Allowed = allowed;
                call.Note = note;
                errors.Add($"{subscription.Mod}: stopped with '{error.Message}', so its change was dropped");

                continue;
            }

            var said = new List<string>();

            if (Math.Abs(call.Amount - amount) > double.Epsilon)
            {
                said.Add($"amount {Show(amount)} -> {Show(call.Amount)}");
            }

            if (!string.Equals(call.Item, item, StringComparison.Ordinal))
            {
                said.Add($"item '{item}' -> '{call.Item}'");
            }

            if (call.Allowed != allowed)
            {
                said.Add(call.Allowed ? "allowed" : "stopped");
            }

            if (!string.IsNullOrWhiteSpace(call.Note) && !string.Equals(call.Note, note, StringComparison.Ordinal))
            {
                said.Add(call.Note);
            }

            steps.Add(said.Count == 0
                ? $"{subscription.Mod}: saw it, changed nothing"
                : $"{subscription.Mod}: {string.Join(", ", said)}");

            // The note belongs to the hook that wrote it, not to the next one.
            call.Note = string.Empty;
        }

        return new HookOutcome(call.Event, call.Room, call.Subject, itemIn, call.Item, amountIn, call.Amount, call.Allowed, steps, errors);
    }

    /// <summary>Fire one event for each event kind, with a call a test can read.</summary>
    public IReadOnlyList<HookOutcome> FireAll(string room = "DAC_000")
    {
        return new[]
        {
            Fire(new HookCall(GameEvent.Damage, room, "BP_EnemyPlaceholder_C_1", amount: 10)),
            Fire(new HookCall(GameEvent.ItemPickup, room, "BP_Chest_C_1", item: "Potion", amount: 1)),
            Fire(new HookCall(GameEvent.Door, room, "right")),
            Fire(new HookCall(GameEvent.ChestOpened, room, "BP_Chest_C_1", item: "Gold", amount: 1)),
            Fire(new HookCall(GameEvent.EnemyKilled, room, "BP_EnemyPlaceholder_C_1", amount: 1)),
        };
    }

    public void Dispose()
    {
        _subscriptions.Clear();

        foreach (ICvrMod mod in _loaded)
        {
            try
            {
                (mod as IDisposable)?.Dispose();
            }
            catch
            {
                // A mod's own cleanup failing is not the host's to report.
            }
        }

        _loaded.Clear();

        foreach (AssemblyLoadContext context in _contexts)
        {
            context.Unload();
        }

        _contexts.Clear();
        _mods.Clear();

        // A collectible context frees its files only after a collection. Windows
        // keeps a loaded assembly locked until then, which would block deleting a
        // mod folder in the same session.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private void LoadOne(string root, string path, string manifestName, string version)
    {
        Assembly assembly;

        try
        {
            var context = new ModLoadContext();
            assembly = context.LoadFromAssemblyPath(path);
            _contexts.Add(context);
        }
        catch (Exception error) when (error is not HookException)
        {
            throw new HookException($"'{Path.GetFileName(path)}' could not be loaded: {error.Message}");
        }

        Type[] types;

        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException error)
        {
            string reason = error.LoaderExceptions.FirstOrDefault(inner => inner is not null)?.Message ?? error.Message;
            throw new HookException($"'{Path.GetFileName(path)}' holds types this toolkit cannot read: {reason}");
        }
        catch (Exception error)
        {
            throw new HookException($"'{Path.GetFileName(path)}' holds types this toolkit cannot read: {error.Message}");
        }

        var found = types
            .Where(type => type is { IsClass: true, IsAbstract: false, IsPublic: true } && typeof(ICvrMod).IsAssignableFrom(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        if (found.Length == 0)
        {
            throw new HookException($"'{Path.GetFileName(path)}' has no public class that implements ICvrMod. Build it against this toolkit's Cvr.Core.");
        }

        foreach (Type type in found)
        {
            ICvrMod mod;

            try
            {
                mod = (ICvrMod)Activator.CreateInstance(type)!;
            }
            catch (Exception error)
            {
                throw new HookException($"{type.Name} could not be created: {error.Message}");
            }

            string name = string.IsNullOrWhiteSpace(mod.Name) ? manifestName : mod.Name;
            var sink = new Sink(this, name);

            try
            {
                mod.Load(sink);
            }
            catch (Exception error)
            {
                throw new HookException($"{name} failed while loading: {error.Message}");
            }

            _loaded.Add(mod);

            Subscription[] asked = _subscriptions.Where(item => item.Mod == name).ToArray();

            _mods.Add(new LoadedHookMod(
                name,
                version,
                Path.GetRelativePath(root, path).Replace('\\', '/'),
                asked.Select(item => GameEvents.Name(item.Event)).Distinct(StringComparer.Ordinal).ToArray(),
                asked.Length));
        }
    }

    private static (string Name, string Version, List<string> Files) Manifest(string root)
    {
        string path = Path.Combine(root, "mod.json");

        if (!File.Exists(path))
        {
            List<string> loose = Directory.GetFiles(root, "*.dll")
                .Where(file => !IsShared(file))
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Select(name => name!)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            if (loose.Count == 0)
            {
                throw new HookException($"'{root}' has no mod.json and no .dll, so it is not a hook mod");
            }

            return (Path.GetFileName(root), "0.0.0", loose);
        }

        HookManifest? manifest;

        try
        {
            manifest = JsonSerializer.Deserialize<HookManifest>(File.ReadAllText(path), Json);
        }
        catch (JsonException error)
        {
            throw new HookException($"'{path}' is not readable as JSON: {error.Message}");
        }

        if (manifest is null)
        {
            throw new HookException($"'{path}' is empty");
        }

        string name = string.IsNullOrWhiteSpace(manifest.Name) ? Path.GetFileName(root) : manifest.Name!;
        List<string> hooks = manifest.Hooks ?? new List<string>();

        if (hooks.Count == 0)
        {
            throw new HookException($"'{path}' names no hooks, so nothing would load");
        }

        foreach (string file in hooks)
        {
            if (string.IsNullOrWhiteSpace(file) || Path.IsPathRooted(file) || file.Contains("..", StringComparison.Ordinal))
            {
                throw new HookException($"a hook file must be a path inside the mod folder, not '{file}'");
            }

            if (!file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                throw new HookException($"a hook file must end in .dll, not '{file}'");
            }
        }

        return (name, manifest.Version ?? "0.0.0", hooks);
    }

    /// <summary>True when an assembly with this name is already part of the running toolkit.</summary>
    private static bool IsShared(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);

        return AppDomain.CurrentDomain.GetAssemblies()
            .Any(assembly => string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static string Show(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private sealed record Subscription(string Mod, GameEvent Event, Action<HookCall> Handler);

    /// <summary>Gives one mod its own name on every subscription it makes.</summary>
    private sealed class Sink : IHookSink
    {
        private readonly HookHost _host;
        private readonly string _mod;

        public Sink(HookHost host, string mod)
        {
            _host = host;
            _mod = mod;
        }

        public void On(GameEvent kind, Action<HookCall> handler)
        {
            ArgumentNullException.ThrowIfNull(handler);
            _host._subscriptions.Add(new Subscription(_mod, kind, handler));
        }
    }

    /// <summary>
    /// A context for one mod assembly. It answers no assembly itself, so every
    /// dependency comes from the running toolkit and the types are the same ones.
    /// </summary>
    private sealed class ModLoadContext : AssemblyLoadContext
    {
        public ModLoadContext() : base("cvr-mod-" + Guid.NewGuid().ToString("n")[..6], isCollectible: true) { }

        protected override Assembly? Load(AssemblyName name) => null;
    }

    private sealed class HookManifest
    {
        [JsonPropertyName("name")] public string? Name { get; set; }

        [JsonPropertyName("version")] public string? Version { get; set; }

        [JsonPropertyName("hooks")] public List<string>? Hooks { get; set; }
    }
}
