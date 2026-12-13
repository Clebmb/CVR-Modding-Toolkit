namespace Cvr.Core.Drops;

using Cvr.Core.Tables;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

/// <summary>A drop pool that cannot be read. The message is shown as it is.</summary>
public sealed class DropPoolException : Exception
{
    public DropPoolException(string message) : base(message) { }
}

/// <summary>One item of a drop pool: its ratio and its share of the pool's total.</summary>
public sealed record DropPoolItem(string Item, string Ratio, double Share);

/// <summary>The enemy drop pool, the enemy's rates, and what the ratios do not say.</summary>
public sealed record DropPoolReport(
    string Table,
    string Path,
    int Rows,
    int WithRatio,
    int Total,
    IReadOnlyList<DropPoolItem> Items,
    IReadOnlyList<string> WithoutRatio,
    double BaseItemDropRate,
    double GoldenItemDropRate,
    string RatesNote,
    int CandleGroups,
    int CandleTotal,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>
/// The link from an enemy to the items it drops. The pool is the rows of
/// <c>DT_EnemyDropParameter</c>; the chance that a drop happens at all is
/// <c>BaseItemDropRate</c> and <c>GoldenItemDropRate</c> on <c>BP_Enemy</c>.
/// </summary>
/// <remarks>
/// The ratio is a weight, not a percent: the ten values add to 114, and the candle
/// drops of the same game hold a ratio of 200. The pick itself is bytecode, so this
/// build shows each item's share of the total and never calls it a chance.
/// </remarks>
public static class EnemyDropPool
{
    /// <summary>The table whose rows are the items an enemy can drop.</summary>
    public const string TableName = "DT_EnemyDropParameter";

    /// <summary>The table whose rows are the candle drop groups, for the ratio beside this one.</summary>
    public const string CandleTable = "DT_CandleDropGroupParameter";

    /// <summary>The enemy blueprint that holds the two drop rates.</summary>
    public static string EnemyBlueprint(string gameFolder) =>
        System.IO.Path.Combine(gameFolder, "Content", "Character", "BP_Enemy.uasset");

    /// <summary>The pool, the shares and the two rates.</summary>
    public static DropPoolReport Read(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        GameTableReport table;

        try
        {
            table = GameTables.Read(gameFolder, TableName);
        }
        catch (Exception error) when (error is TableException or IOException or UnauthorizedAccessException)
        {
            throw new DropPoolException(error.Message);
        }

        if (table.Rows.Count == 0)
        {
            throw new DropPoolException($"{TableName} holds no row, so there is no drop pool to read.");
        }

        var items = new List<DropPoolItem>();
        var without = new List<string>();
        var total = 0;

        foreach (GameTableRow row in table.Rows)
        {
            string? text = row.Fields.FirstOrDefault(field => field.Name == "DropRatio")?.Value;

            if (!int.TryParse(text, out int ratio))
            {
                without.Add(row.Name);
                continue;
            }

            total += ratio;
            items.Add(new DropPoolItem(row.Name, ratio.ToString(), 0));
        }

        var shares = items
            .Select(item => item with { Share = total == 0 ? 0 : Math.Round(100.0 * int.Parse(item.Ratio) / total, 1) })
            .ToArray();

        (double baseRate, double goldenRate, string ratesNote) = Rates(gameFolder);
        (int groups, int candleTotal, string candleNote) = CandleRatios(gameFolder);
        var notes = new List<string> { candleNote };
        watch.Stop();

        return new DropPoolReport(
            TableName,
            table.Path,
            table.Rows.Count,
            items.Count,
            total,
            shares,
            without,
            baseRate,
            goldenRate,
            ratesNote,
            groups,
            candleTotal,
            notes.Where(note => note.Length > 0).ToArray(),
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The two rates on the enemy blueprint, or zero with the reason it could not be read.</summary>
    private static (double Base, double Golden, string Note) Rates(string gameFolder)
    {
        string path = EnemyBlueprint(gameFolder);

        if (!File.Exists(path))
        {
            return (0, 0, $"there is no file at '{path}', so the two drop rates were not read.");
        }

        try
        {
            var asset = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
            NormalExport? defaults = asset.Exports
                .OfType<NormalExport>()
                .FirstOrDefault(export => export.ObjectName.ToString().StartsWith("Default__BP_Enemy", StringComparison.Ordinal));

            if (defaults?.Data is null)
            {
                return (0, 0, "BP_Enemy.uasset holds no default export, so the two drop rates were not read.");
            }

            double baseRate = defaults.Data.OfType<DoublePropertyData>().FirstOrDefault(property => property.Name.ToString() == "BaseItemDropRate")?.Value ?? 0;
            double goldenRate = defaults.Data.OfType<DoublePropertyData>().FirstOrDefault(property => property.Name.ToString() == "GoldenItemDropRate")?.Value ?? 0;

            return (baseRate, goldenRate, string.Empty);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException)
        {
            return (0, 0, $"BP_Enemy.uasset could not be read: {error.Message}");
        }
    }

    /// <summary>The candle drop groups, whose ratio of 200 says the same numbers are weights.</summary>
    private static (int Groups, int Total, string Note) CandleRatios(string gameFolder)
    {
        try
        {
            GameTableReport table = GameTables.Read(gameFolder, CandleTable);
            int total = table.Rows.Sum(row => int.TryParse(row.Fields.FirstOrDefault(field => field.Name == "DropRatio")?.Value, out int ratio) ? ratio : 0);

            return (table.Rows.Count, total, string.Empty);
        }
        catch (Exception error) when (error is TableException or IOException or UnauthorizedAccessException)
        {
            return (0, 0, $"{CandleTable} was not read: {error.Message}");
        }
    }
}
