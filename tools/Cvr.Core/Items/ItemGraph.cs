namespace Cvr.Core.Items;

using Cvr.Core.Saves;
using Cvr.Core.Tables;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

/// <summary>A table or save that cannot be read. The message is shown as it is.</summary>
public sealed class ItemException : Exception
{
    public ItemException(string message) : base(message) { }
}

/// <summary>One field of a row, as the panel shows it.</summary>
public sealed record ItemField(string Name, string Value);

/// <summary>The kind row of an item: which table holds it, and what it says.</summary>
public sealed record ItemKind(string Table, IReadOnlyList<ItemField> Fields);

/// <summary>A class an item's use names, and whether a package for it is there.</summary>
public sealed record ItemPoint(string Row, string Field, string Asset, string Class, string Package, bool Found);

/// <summary>A pool that can drop this item, with its weight and its share of the pool.</summary>
public sealed record ItemDrop(string Pool, string Ratio, double Share);

/// <summary>A save list that holds this name.</summary>
public sealed record ItemHolder(string List, int Count);

/// <summary>Everything one item is and everything that uses it.</summary>
public sealed record ItemCard(
    string Name,
    bool HasRow,
    IReadOnlyList<ItemField> Base,
    IReadOnlyList<ItemKind> Kinds,
    IReadOnlyList<ItemPoint> Points,
    IReadOnlyList<ItemDrop> Drops,
    IReadOnlyList<ItemHolder> Lists,
    IReadOnlyList<string> Faults);

/// <summary>The card of one name, and the names anything refers to with no row.</summary>
public sealed record ItemReport(
    int Rows,
    int PoolNames,
    int SaveNames,
    int Referenced,
    int MissingRows,
    string Sum,
    ItemCard Card,
    IReadOnlyList<string> Missing,
    IReadOnlyList<ItemPoint> BrokenPoints,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>
/// What an item is and what uses it, in one place: its base row in
/// <c>DT_ItemParameter</c>, its kind row, the class its use names, the pools that drop
/// it, and the save lists that hold it. A name a pool or a save list holds with no row
/// is the fault that breaks a run, so it is a fault on that name's own card.
/// </summary>
public static class ItemGraph
{
    /// <summary>The item table's rows, read once, so one count serves the status bar and every panel.</summary>
    public static IReadOnlyList<string> RowNames(string gameFolder) =>
        Table(gameFolder, BaseTable).Rows.Select(row => row.Name).ToArray();

    /// <summary>Where the item table sits, resolved by the same code that reads it.</summary>
    public static string RowPath(string gameFolder) => Cvr.Core.Tables.GameTables.PathOf(gameFolder, BaseTable);

    /// <summary>The base table every item has a row in.</summary>
    public const string BaseTable = "DT_ItemParameter";

    /// <summary>The kind tables, each holding the rows of one kind of item.</summary>
    public static readonly IReadOnlyList<string> KindTables = new[]
    {
        "Item/DT_WeaponParameter",
        "Item/DT_ConsumableParameter",
        "Item/DT_UpgradeParameter",
        "Item/DT_SpecialParameter",
        "Item/DT_ArmorParameter",
        "Item/DT_AccessoryParameter",
        "Item/DT_FoodParameter",
    };

    /// <summary>The pool of enemy drops: a row is named after an item.</summary>
    public const string PoolTable = "DT_EnemyDropParameter";

    /// <summary>The candle drops, which are pickups and not items.</summary>
    public const string CandleTable = "DT_CandleDropParameter";

    /// <summary>The candle groups, which name a common and a rare pickup.</summary>
    public const string CandleGroupTable = "DT_CandleDropGroupParameter";

    /// <summary>One name, with the pools, lists and classes that point at it.</summary>
    public static ItemReport Read(string gameFolder, string name, string? savePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string content = Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new ItemException($"the game has no Content folder at '{content}', so no item was read.");
        }

        var notes = new List<string>();
        GameTableReport baseTable = Table(gameFolder, BaseTable);
        var baseRows = baseTable.Rows.ToDictionary(row => row.Name, StringComparer.Ordinal);
        var kinds = KindTables.Select(key => Table(gameFolder, key)).ToArray();
        GameTableReport pools = Table(gameFolder, PoolTable);
        GameTableReport candles = Table(gameFolder, CandleTable);
        GameTableReport groups = Table(gameFolder, CandleGroupTable);

        SaveFile? save = Save(gameFolder, savePath, notes);

        // Every name a pool or a save list holds is a name a run can ask for.
        var referenced = new SortedSet<string>(pools.Rows.Select(row => row.Name), StringComparer.Ordinal);

        if (save is not null)
        {
            foreach (SaveProperty property in Lists(save))
            {
                foreach (SaveEntry entry in property.Entries) referenced.Add(entry.Value);
            }
        }

        // The classes the kind rows name, read once for every row of every kind table.
        var points = kinds.SelectMany(table => Points(gameFolder, table, notes)).ToArray();

        IReadOnlyList<string> missing = ItemFaults.Names(referenced, baseRows.Keys);
        var broken = points.Where(point => !point.Found).ToArray();
        var card = Card(name, baseRows, kinds, pools, candles, groups, save, points, notes);

        int saved = save is null ? 0 : Lists(save).Sum(property => property.Entries.Count);

        string sum = missing.Count == 0 && broken.Length == 0
            ? $"{BaseTable} holds {baseRows.Count} row(s). A drop pool names {pools.Rows.Count} of them, the save's lists hold {saved}, and no name uses a row that does not exist. Every class a kind row names has a package."
            : $"{BaseTable} holds {baseRows.Count} row(s). {missing.Count} name(s) a pool or a save list holds has no row, and {broken.Length} class(es) a kind row names has no package.";

        watch.Stop();

        return new ItemReport(
            baseRows.Count,
            pools.Rows.Count,
            saved,
            referenced.Count,
            missing.Count,
            sum.Trim(),
            card,
            missing,
            broken,
            notes.Distinct(StringComparer.Ordinal).ToArray(),
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The names that something refers to and no row exists for.</summary>
    private static ItemCard Card(
        string name,
        IReadOnlyDictionary<string, GameTableRow> baseRows,
        IReadOnlyList<GameTableReport> kinds,
        GameTableReport pools,
        GameTableReport candles,
        GameTableReport groups,
        SaveFile? save,
        IReadOnlyList<ItemPoint> points,
        List<string> notes)
    {
        var faults = new List<string>();
        baseRows.TryGetValue(name, out GameTableRow? baseRow);

        var own = kinds
            .Where(table => table.Rows.Any(row => row.Name == name))
            .Select(table => new ItemKind(
                table.Key,
                table.Rows.First(row => row.Name == name).Fields.Select(field => new ItemField(field.Name, field.Value)).ToArray()))
            .ToArray();

        int total = pools.Rows.Sum(Ratio);
        var drops = pools.Rows
            .Where(row => row.Name == name)
            .Select(row => new ItemDrop(PoolTable, Value(row, "DropRatio"), total == 0 ? 0 : Math.Round(Ratio(row) * 100.0 / total, 1)))
            .ToArray();

        var lists = save is null
            ? Array.Empty<ItemHolder>()
            : Lists(save)
                .Where(property => property.Entries.Any(entry => entry.Value == name))
                .Select(property => new ItemHolder(property.Name, property.Entries.Count))
                .ToArray();

        var ownPoints = points.Where(point => point.Row == name).ToArray();

        // A candle name is a pickup, not an item, and that is worth saying once.
        if (candles.Rows.Any(row => row.Name == name) && !groups.Rows.Any(row => row.Name == name))
        {
            notes.Add($"'{name}' is a candle drop, not an item: {CandleTable} holds it and {BaseTable} does not.");
        }

        if (!baseRows.ContainsKey(name) && drops.Length > 0)
        {
            faults.Add(
                $"A drop pool names this item and {BaseTable} holds no row for it. A run that rolls this drop has nothing to give, which is the fault that breaks a run.");
        }

        if (!baseRows.ContainsKey(name) && lists.Length > 0)
        {
            faults.Add($"The save's {string.Join(" and ", lists.Select(list => list.List))} holds this name and {BaseTable} holds no row for it.");
        }

        foreach (ItemPoint point in ownPoints.Where(point => !point.Found))
        {
            faults.Add($"Its {point.Field} names '{point.Class}' and no package is at '{point.Package}'.");
        }

        return new ItemCard(
            name,
            baseRows.ContainsKey(name),
            (baseRow?.Fields.Select(field => new ItemField(field.Name, field.Value)) ?? Array.Empty<ItemField>()).ToArray(),
            own,
            ownPoints,
            drops,
            lists,
            faults);
    }

    /// <summary>Every row of one table that names a class, with the package it needs.</summary>
    private static IEnumerable<ItemPoint> Points(string gameFolder, GameTableReport table, List<string> notes)
    {
        if (table.Path is null || !File.Exists(table.Path)) yield break;

        UAsset package;

        try
        {
            package = new UAsset(table.Path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            notes.Add($"{table.Key} could not be read for the class it names: {error.Message}");
            yield break;
        }

        DataTableExport? data = package.Exports.OfType<DataTableExport>().FirstOrDefault();
        if (data?.Table?.Data is null) yield break;

        foreach (var row in data.Table.Data)
        {
            foreach (SoftObjectPropertyData soft in (row.Value ?? new List<PropertyData>()).OfType<SoftObjectPropertyData>())
            {
                string text = soft.Value.ToString() ?? string.Empty;
                int open = text.IndexOf('(');
                int comma = open >= 0 ? text.IndexOf(',', open) : -1;
                string asset = open >= 0 && comma > open ? text[(open + 1)..comma].Trim() : text;

                if (asset.Length == 0) continue;

                int slash = asset.LastIndexOf('/');
                string shortName = slash >= 0 ? asset[(slash + 1)..] : asset;
                string path = PackageOf(gameFolder, asset);

                yield return new ItemPoint(row.Name.ToString(), FieldName(soft.Name.ToString()), asset, shortName + "_C", path, File.Exists(path));
            }
        }
    }

    /// <summary>A soft path as a package path under the game's Content folder.</summary>
    private static string PackageOf(string gameFolder, string asset)
    {
        string relative = asset.StartsWith("/Game/", StringComparison.Ordinal) ? asset["/Game/".Length..] : asset.TrimStart('/');

        return Path.Combine(gameFolder, "Content", relative.Replace('/', Path.DirectorySeparatorChar) + ".uasset");
    }

    /// <summary>A field name without its generated suffix, such as <c>SpawnClass</c>.</summary>
    private static string FieldName(string field)
    {
        int under = field.IndexOf('_');

        return under > 0 ? field[..under] : field;
    }

    /// <summary>The first <c>.sav</c> in the save folder, or the one asked for.</summary>
    private static SaveFile? Save(string gameFolder, string? savePath, List<string> notes)
    {
        string folder = Path.Combine(gameFolder, "Saved", "SaveGames");
        string? file = savePath ?? (Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.sav", SearchOption.TopDirectoryOnly)
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
            : null);

        if (file is null)
        {
            notes.Add("there is no save to read, so no save list was checked.");
            return null;
        }

        try
        {
            return Gvas.Read(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or SaveFormatException)
        {
            notes.Add($"the save at '{file}' could not be read: {error.Message}");
            return null;
        }
    }

    /// <summary>The save's item lists.</summary>
    private static IEnumerable<SaveProperty> Lists(SaveFile save) =>
        save.Properties.Where(property => property.Name.EndsWith("List", StringComparison.Ordinal));

    private static string Value(GameTableRow row, string field) =>
        row.Fields.FirstOrDefault(item => item.Name == field)?.Value ?? string.Empty;

    private static int Ratio(GameTableRow row) =>
        int.TryParse(Value(row, "DropRatio"), out int value) ? value : 0;

    /// <summary>One table of the game, refused with a sentence when it is not there.</summary>
    private static GameTableReport Table(string gameFolder, string key)
    {
        try
        {
            return GameTables.Read(gameFolder, key);
        }
        catch (TableException error)
        {
            throw new ItemException($"the item graph needs {key}, and {error.Message}.");
        }
    }
}

/// <summary>The fault rule of the item graph, as a function that takes two name sets.</summary>
public static class ItemFaults
{
    /// <summary>The names that something refers to and no row exists for.</summary>
    public static IReadOnlyList<string> Names(IEnumerable<string> referenced, IEnumerable<string> rows)
    {
        var known = rows.ToHashSet(StringComparer.Ordinal);

        return referenced
            .Where(name => name.Length > 0 && !known.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }
}
