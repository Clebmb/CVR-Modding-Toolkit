using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using Cvr.Core.Rooms;

namespace Cvr.Core.Drops;

/// <summary>A drop table that is not there, or a row or value it does not hold. The message is shown as it is.</summary>
public sealed class DropException : Exception
{
    public DropException(string message) : base(message) { }
}

/// <summary>One value of one drop row: the column the game has, the name without its build suffix, and what it holds.</summary>
/// <param name="Column">The column name as the package holds it, with the build suffix.</param>
/// <param name="Name">The same name without the suffix, such as <c>DropRatio</c>.</param>
/// <param name="Kind">int, float, bool, or a shape this build only reads.</param>
/// <param name="Value">The value as text.</param>
/// <param name="Editable">True when this build may write a new value.</param>
public sealed record DropField(string Column, string Name, string Kind, string Value, bool Editable);

/// <summary>One row of a drop table: the item or group name, and its values.</summary>
public sealed record DropRow(string Name, IReadOnlyList<DropField> Fields);

/// <summary>One drop table as it is on disk.</summary>
/// <param name="Table">The short key: <c>enemy</c>, <c>candle</c> or <c>candle-group</c>.</param>
/// <param name="Title">The table in plain words.</param>
/// <param name="Path">The package that was read.</param>
/// <param name="RowStruct">The row struct the table uses, such as <c>SEnemyDropParameter</c>.</param>
/// <param name="Rows">Every row, in the order the table holds them.</param>
/// <param name="Editable">How many values this build may write.</param>
/// <param name="Bytes">Size of the package.</param>
/// <param name="Milliseconds">How long the read took.</param>
public sealed record DropTableReport(
    string Table,
    string Title,
    string Path,
    string RowStruct,
    IReadOnlyList<DropRow> Rows,
    int Editable,
    long Bytes,
    int Milliseconds);

/// <summary>What one written drop table copy did.</summary>
/// <param name="Table">The short key.</param>
/// <param name="Row">The row that changed.</param>
/// <param name="Field">The column that changed, without its suffix.</param>
/// <param name="Value">The value the copy reads back as.</param>
/// <param name="Output">The copy that was written.</param>
/// <param name="Backup">The file that was at the output path, kept as <c>.bak</c>, or null.</param>
/// <param name="BytesBefore">Size before the edit.</param>
/// <param name="BytesAfter">Size after the edit.</param>
/// <param name="RowsBefore">Rows before the edit.</param>
/// <param name="RowsAfter">Rows in the written copy.</param>
/// <param name="SameRows">True when every row and value other than the edit reads back the same.</param>
public sealed record DropWriteResult(
    string Table,
    string Row,
    string Field,
    string Value,
    string Output,
    string? Backup,
    long BytesBefore,
    long BytesAfter,
    int RowsBefore,
    int RowsAfter,
    bool SameRows,
    bool DryRun,
    string Summary);

/// <summary>
/// Reads the game's drop tables and sets one value in a copy. No editor and no
/// game: the tables are ordinary packages, and a value this build understands is
/// written, read back and compared with every other row.
/// </summary>
/// <remarks>
/// A row is an item: <c>Potion</c> in the enemy table, <c>HeartSmall</c> in the
/// candle table. A column carries a build suffix in the package, so
/// <c>DropRatio_3_D48368B5…</c> is shown as <c>DropRatio</c>.
/// </remarks>
public static class DropTables
{
    /// <summary>The tables this toolkit knows, by short key.</summary>
    public static readonly IReadOnlyList<(string Key, string File, string Title)> Known = new[]
    {
        ("enemy", "DT_EnemyDropParameter", "Enemy drops"),
        ("candle", "DT_CandleDropParameter", "Candle and crate drops"),
        ("candle-group", "DT_CandleDropGroupParameter", "Drop groups"),
    };

    /// <summary>The package of one known table.</summary>
    public static string PathOf(string gameFolder, string table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        foreach ((string key, string file, string title) in Known)
        {
            if (!string.Equals(key, table, StringComparison.OrdinalIgnoreCase)) continue;

            return System.IO.Path.Combine(gameFolder, "Content", "DataTable", file + ".uasset");
        }

        throw new DropException($"'{table}' is not a drop table this build knows. Use enemy, candle or candle-group.");
    }

    /// <summary>The title of a table key, for a report.</summary>
    public static string TitleOf(string table)
    {
        foreach ((string key, string _, string title) in Known)
        {
            if (string.Equals(key, table, StringComparison.OrdinalIgnoreCase)) return title;
        }

        return table;
    }

    /// <summary>Read one drop table.</summary>
    public static DropTableReport Read(string gameFolder, string table)
    {
        string path = PathOf(gameFolder, table);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        IReadOnlyList<DropRow> rows = Rows(data);

        watch.Stop();

        return new DropTableReport(
            table,
            TitleOf(table),
            path,
            RowStructOf(data),
            rows,
            rows.Sum(row => row.Fields.Count(field => field.Editable)),
            new FileInfo(path).Length,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Set one value of one row in a copy of a drop table. The copy is read back and
    /// must hold the value asked for, and every other row must be unchanged.
    /// </summary>
    public static DropWriteResult Set(string gameFolder, string table, string row, string field, string value, string output, bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string path = PathOf(gameFolder, table);
        string target = System.IO.Path.GetFullPath(output);
        string? folder = System.IO.Path.GetDirectoryName(target);

        if (folder is null) throw new DropException($"'{target}' is not a file path");

        Directory.CreateDirectory(folder);

        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        IReadOnlyList<DropRow> before = Rows(data);

        StructPropertyData found = RowOf(data, row);
        PropertyData column = ColumnOf(found, field)
            ?? throw new DropException($"{row} has no value named '{field}', so nothing was written");

        if (!ActorProperties.CanWrite(column, string.Empty))
        {
            throw new DropException($"{row}.{Clean(column.Name.ToString())} is a {column.GetType().Name}, which this build reads but does not write, so nothing was written");
        }

        string expected;

        try
        {
            expected = ActorProperties.Set(asset, column, string.Empty, value);
        }
        catch (RoomEditException error)
        {
            throw new DropException(error.Message);
        }
        string temp = System.IO.Path.Combine(folder, "." + System.IO.Path.GetFileName(target) + ".drop-" + Guid.NewGuid().ToString("n")[..8]);

        try
        {
            asset.Write(temp);
            UAsset written = Load(temp);
            DataTableExport copy = TableOf(written, temp);
            IReadOnlyList<DropRow> after = Rows(copy);

            string? now = after.FirstOrDefault(item => item.Name == row)?.Fields
                .FirstOrDefault(item => string.Equals(item.Name, Clean(found.Name.ToString()), StringComparison.Ordinal) || item.Column == column.Name.ToString())?.Value;

            if (!string.Equals(now, expected, StringComparison.Ordinal))
            {
                throw new DropException($"{row}.{Clean(found.Name.ToString())} read back as '{now}' instead of '{expected}', so nothing was written");
            }

            bool same = SameRows(before, after, row, Clean(column.Name.ToString()));

            if (!same)
            {
                throw new DropException("a row other than the edited one changed on write, so nothing was written");
            }

            if (dryRun)
            {
                return new DropWriteResult(
                    table,
                    row,
                    Clean(column.Name.ToString()),
                    expected,
                    target,
                    null,
                    new FileInfo(path).Length,
                    new FileInfo(temp).Length,
                    before.Count,
                    after.Count,
                    same,
                    true,
                    $"dry run: {table}: {row}.{Clean(column.Name.ToString())} would be {expected}; nothing was written");
            }

            string? backup = null;

            if (File.Exists(target))
            {
                backup = target + ".bak";
                File.Copy(target, backup, overwrite: true);
            }

            File.Move(temp, target, overwrite: true);

            return new DropWriteResult(
                table,
                row,
                Clean(column.Name.ToString()),
                expected,
                target,
                backup,
                new FileInfo(path).Length == 0 ? 0 : new FileInfo(path).Length,
                new FileInfo(target).Length,
                before.Count,
                after.Count,
                same,
                false,
                $"{table}: {row}.{Clean(column.Name.ToString())} set to {expected}");
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static UAsset Load(string path)
    {
        if (!File.Exists(path)) throw new DropException($"no drop table at '{path}'");

        return Cvr.Core.Packages.PackageFile.Open(path);
    }

    private static DataTableExport TableOf(UAsset asset, string path)
    {
        foreach (Export export in asset.Exports)
        {
            if (export is DataTableExport table) return table;
        }

        throw new DropException($"'{path}' holds no data table");
    }

    private static List<StructPropertyData> RowsOf(DataTableExport table)
    {
        object? held = typeof(DataTableExport)
            .GetField("Table", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(table);

        if (held is null) return new List<StructPropertyData>();

        object? rows = held.GetType().GetField("Data", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(held)
            ?? held.GetType().GetProperty("Data", BindingFlags.Public | BindingFlags.Instance)?.GetValue(held);

        return rows is System.Collections.IEnumerable list
            ? list.OfType<StructPropertyData>().ToList()
            : new List<StructPropertyData>();
    }

    private static IReadOnlyList<DropRow> Rows(DataTableExport table) =>
        RowsOf(table)
            .Select(row => new DropRow(
                row.Name.ToString(),
                (row.Value ?? new List<PropertyData>())
                    .Select(column => new DropField(
                        column.Name.ToString(),
                        Clean(column.Name.ToString()),
                        Kind(column),
                        ActorProperties.Format(column, string.Empty),
                        ActorProperties.CanWrite(column, string.Empty)))
                    .ToArray()))
            .ToArray();

    private static StructPropertyData RowOf(DataTableExport table, string name) =>
        RowsOf(table).FirstOrDefault(row => string.Equals(row.Name.ToString(), name, StringComparison.OrdinalIgnoreCase))
        ?? throw new DropException($"the table has no row named '{name}', so nothing was written");

    private static PropertyData? ColumnOf(StructPropertyData row, string field) =>
        (row.Value ?? new List<PropertyData>()).FirstOrDefault(column =>
            string.Equals(Clean(column.Name.ToString()), field, StringComparison.OrdinalIgnoreCase)
            || string.Equals(column.Name.ToString(), field, StringComparison.OrdinalIgnoreCase));

    private static string RowStructOf(DataTableExport table)
    {
        // The table names the struct it rows are cut from in its own first values.
        foreach (PropertyData item in table.Data ?? new List<PropertyData>())
        {
            if (item is not StructPropertyData structure || structure.Name.ToString() != "RowStructPathName") continue;

            foreach (PropertyData value in structure.Value ?? new List<PropertyData>())
            {
                if (value.Name.ToString() == "AssetName") return ActorProperties.Format(value, string.Empty);
            }
        }

        return string.Empty;
    }

    private static bool SameRows(IReadOnlyList<DropRow> before, IReadOnlyList<DropRow> after, string row, string field)
    {
        if (before.Count != after.Count) return false;

        for (int index = 0; index < before.Count; index++)
        {
            if (before[index].Name != after[index].Name) return false;
            if (before[index].Fields.Count != after[index].Fields.Count) return false;

            for (int column = 0; column < before[index].Fields.Count; column++)
            {
                DropField left = before[index].Fields[column];
                DropField right = after[index].Fields[column];

                if (left.Column != right.Column) return false;
                if (left.Value == right.Value) continue;

                bool edited = before[index].Name == row && string.Equals(left.Name, field, StringComparison.Ordinal);

                if (!edited) return false;
            }
        }

        return true;
    }

    /// <summary>The column name without the build suffix: <c>DropRatio_3_D4…</c> becomes <c>DropRatio</c>.</summary>
    public static string Clean(string column)
    {
        string[] parts = column.Split('_');

        return parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? parts[0]
            : column;
    }

    private static string Kind(PropertyData property)
    {
        string type = property.GetType().Name;

        if (type is "BoolPropertyData") return "bool";
        if (type is "IntPropertyData" or "Int8PropertyData" or "Int16PropertyData" or "Int64PropertyData" or "BytePropertyData") return "int";
        if (type is "FloatPropertyData" or "DoublePropertyData") return "float";
        if (type is "NamePropertyData") return "name";
        if (type is "StrPropertyData") return "text";
        if (type is "ObjectPropertyData") return "object";

        return "other";
    }
}
