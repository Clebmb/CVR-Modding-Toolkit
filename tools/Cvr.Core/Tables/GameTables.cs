using System.Globalization;
using System.Reflection;
using Cvr.Core.Rooms;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Tables;

/// <summary>A table that is not there, a row or a value it does not hold, or a value this build cannot write. The message is shown as it is.</summary>
public sealed class TableException : Exception
{
    public TableException(string message) : base(message) { }
}

/// <summary>One value of one row: the column the game has, the name without its build suffix, and what it holds.</summary>
/// <param name="Column">The column name as the package holds it, with the build suffix.</param>
/// <param name="Name">The same name without the suffix, such as <c>RoomWidth</c>.</param>
/// <param name="Label">The name in plain words.</param>
/// <param name="Kind">bool, int, float, name, text, or a shape this build only reads.</param>
/// <param name="Value">The value as text.</param>
/// <param name="Editable">True when this build may write a new value.</param>
public sealed record GameTableField(string Column, string Name, string Label, string Kind, string Value, bool Editable);

/// <summary>One row of a table: the row name and every value it holds.</summary>
public sealed record GameTableRow(string Name, IReadOnlyList<GameTableField> Fields);

/// <summary>A named group of values on a sheet, in the order the page shows them.</summary>
public sealed record TableGroup(string Title, IReadOnlyList<string> Fields);

/// <summary>A sheet: the values of one table, grouped and named in plain words.</summary>
/// <param name="Key">The table key, such as <c>DT_RoomParameter</c>.</param>
/// <param name="Title">The sheet in plain words, such as <c>Rooms</c>.</param>
/// <param name="Blurb">One sentence on what the sheet is for.</param>
/// <param name="Groups">The groups of value names, without build suffixes.</param>
public sealed record TableSheet(string Key, string Title, string Blurb, IReadOnlyList<TableGroup> Groups);

/// <summary>One DataTable in the game folder, as the page lists it.</summary>
public sealed record TableCatalogEntry(string Key, string Title, string File, long Bytes, bool IsSheet);

/// <summary>One table as it is on disk.</summary>
public sealed record GameTableReport(
    string Key,
    string Title,
    string Path,
    string RowStruct,
    TableSheet? Sheet,
    IReadOnlyList<GameTableRow> Rows,
    int Editable,
    long Bytes,
    int Milliseconds);

/// <summary>What one written table copy did.</summary>
/// <param name="DryRun">True when the check ran and nothing was kept.</param>
/// <param name="OtherValuesUnchanged">True when every value other than the edit reads back the same.</param>
public sealed record TableWriteResult(
    string Table,
    string Row,
    string Field,
    string Value,
    string Output,
    string? Backup,
    bool DryRun,
    long BytesBefore,
    long BytesAfter,
    int RowsBefore,
    int RowsAfter,
    bool OtherValuesUnchanged,
    string Summary);

/// <summary>One value of a new row: the value the template held, and the value asked for.</summary>
public sealed record TableRowValue(string Field, string Before, string After);

/// <summary>
/// What one added row did: the template it came from, the values it changed, and
/// the checks the written copy passed.
/// </summary>
public sealed record TableAddResult(
    string Table,
    string Template,
    string Row,
    string Output,
    string? Backup,
    bool DryRun,
    long BytesBefore,
    long BytesAfter,
    int RowsBefore,
    int RowsAfter,
    IReadOnlyList<TableRowValue> Changed,
    bool OtherRowsUnchanged,
    string Summary);

/// <summary>
/// Reads any DataTable in the game folder and sets one value in a copy. No editor
/// and no game: a table is an ordinary package, and a value this build understands
/// is written, read back and compared with every other value.
/// </summary>
/// <remarks>
/// A column carries a build suffix in the package, so
/// <c>RoomWidth_11_71F169…</c> is shown as <c>RoomWidth</c>. The file the game
/// folder holds is never opened for writing: a set writes a copy that the caller
/// names, and the copy replaces only a file that is not inside the game's own
/// <c>Content/DataTable</c> folder.
/// </remarks>
public static class GameTables
{
    /// <summary>Where the tables live in a game folder.</summary>
    public static string Root(string gameFolder) => System.IO.Path.Combine(gameFolder, "Content", "DataTable");

    /// <summary>Every DataTable in the game folder, sorted by key.</summary>
    public static IReadOnlyList<TableCatalogEntry> Catalog(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = Root(gameFolder);

        if (!Directory.Exists(root))
        {
            throw new TableException($"no table folder at '{root}'");
        }

        var entries = new List<TableCatalogEntry>();

        foreach (string path in Directory.EnumerateFiles(root, "*.uasset", SearchOption.AllDirectories))
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);

            if (!name.StartsWith("DT_", StringComparison.OrdinalIgnoreCase)) continue;

            string key = System.IO.Path.GetRelativePath(root, System.IO.Path.ChangeExtension(path, null)).Replace('\\', '/');

            entries.Add(new TableCatalogEntry(
                key,
                TitleOf(name),
                System.IO.Path.GetFullPath(path),
                new FileInfo(path).Length,
                Sheets.Find(key) is not null));
        }

        return entries
            .OrderByDescending(entry => entry.IsSheet)
            .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>The package of one table, checked to be inside the game's table folder.</summary>
    public static string PathOf(string gameFolder, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        string root = System.IO.Path.GetFullPath(Root(gameFolder));
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, key.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".uasset"));

        if (!path.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new TableException($"'{key}' is not a table in this game folder");
        }

        if (!File.Exists(path))
        {
            throw new TableException($"no table at '{path}'");
        }

        return path;
    }

    /// <summary>The title of one table key, for a report.</summary>
    public static string TitleOf(string key)
    {
        string name = key;
        int slash = name.LastIndexOf('/');

        if (slash >= 0) name = name[(slash + 1)..];

        if (name.StartsWith("DT_", StringComparison.OrdinalIgnoreCase)) name = name[3..];

        return ActorProperties.Label(name.Replace("Parameter", string.Empty, StringComparison.Ordinal).Trim());
    }

    /// <summary>Read one table: every row, every value, and which values this build may write.</summary>
    public static GameTableReport Read(string gameFolder, string key) =>
        ReadFile(PathOf(gameFolder, key), key);

    /// <summary>Read one table file by its path, for a copy that is not in a game folder.</summary>
    public static GameTableReport ReadFile(string path, string key)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        IReadOnlyList<GameTableRow> rows = Rows(data, asset);

        watch.Stop();

        return new GameTableReport(
            key,
            TitleOf(key),
            path,
            RowStructOf(data),
            Sheets.Find(key),
            rows,
            rows.Sum(row => row.Fields.Count(field => field.Editable)),
            new FileInfo(path).Length,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Set one value of one row in a copy of a table. The copy is read back and must
    /// hold the value asked for, and every other value must be unchanged. With
    /// <paramref name="dryRun"/> the whole check runs and nothing is kept.
    /// </summary>
    public static TableWriteResult Set(
        string gameFolder,
        string key,
        string row,
        string field,
        string value,
        string output,
        bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string path = PathOf(gameFolder, key);
        string target = System.IO.Path.GetFullPath(output);
        string? folder = System.IO.Path.GetDirectoryName(target);

        if (folder is null) throw new TableException($"'{target}' is not a file path");

        RefuseGameWrite(gameFolder, target);

        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        IReadOnlyList<GameTableRow> before = Rows(data, asset);

        StructPropertyData found = RowOf(data, row);
        PropertyData column = ColumnOf(found, field)
            ?? throw new TableException($"{row} has no value named '{field}', so nothing was written");

        if (!ActorProperties.CanWrite(column, string.Empty))
        {
            throw new TableException(
                $"{row}.{Clean(column.Name.ToString())} is a {column.GetType().Name}, which this build reads but does not write, so nothing was written");
        }

        string expected;

        try
        {
            expected = ActorProperties.Set(asset, column, string.Empty, value);
        }
        catch (RoomEditException error)
        {
            throw new TableException(error.Message);
        }

        Directory.CreateDirectory(folder);

        string temp = System.IO.Path.Combine(folder, "." + System.IO.Path.GetFileName(target) + ".table-" + Guid.NewGuid().ToString("n")[..8]);

        try
        {
            asset.Write(temp);

            UAsset written = Load(temp);
            DataTableExport copy = TableOf(written, temp);
            IReadOnlyList<GameTableRow> after = Rows(copy, written);

            string? now = after.FirstOrDefault(item => item.Name == row)?.Fields
                .FirstOrDefault(item => string.Equals(item.Name, Clean(found.Name.ToString()), StringComparison.Ordinal)
                    || item.Column == column.Name.ToString())?.Value;

            if (!string.Equals(now, expected, StringComparison.Ordinal))
            {
                throw new TableException(
                    $"{row}.{Clean(column.Name.ToString())} read back as '{now}' instead of '{expected}', so nothing was written");
            }

            if (!SameValues(before, after, row, Clean(column.Name.ToString())))
            {
                throw new TableException("a value other than the edited one changed on write, so nothing was written");
            }

            long bytesAfter = new FileInfo(temp).Length;
            string summary = dryRun
                ? $"dry run: {row}.{Clean(column.Name.ToString())} would be {expected}; nothing was written"
                : $"{key}: {row}.{Clean(column.Name.ToString())} set to {expected}";

            if (dryRun)
            {
                return new TableWriteResult(
                    key, row, Clean(column.Name.ToString()), expected, target, null, true,
                    new FileInfo(path).Length, bytesAfter, before.Count, after.Count, true, summary);
            }

            string? backup = null;

            if (File.Exists(target))
            {
                backup = target + ".bak";
                File.Copy(target, backup, overwrite: true);
            }

            File.Move(temp, target, overwrite: true);

            return new TableWriteResult(
                key, row, Clean(column.Name.ToString()), expected, target, backup, false,
                new FileInfo(path).Length, new FileInfo(target).Length, before.Count, after.Count, true, summary);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>
    /// Add one row to a copy of a table. The row starts as a copy of one that is
    /// already there, which keeps its class and every value it does not set, and the
    /// values asked for are written on top. A name the table already holds is
    /// refused, and so is a value this build does not write.
    /// </summary>
    public static TableAddResult AddRow(
        string gameFolder,
        string key,
        string template,
        string row,
        IReadOnlyDictionary<string, string> values,
        string output,
        bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentNullException.ThrowIfNull(values);

        string name = row.Trim();

        if (name.Length == 0)
        {
            throw new TableException("a new row needs a name, so nothing was written");
        }

        string path = PathOf(gameFolder, key);
        string target = System.IO.Path.GetFullPath(output);
        string? folder = System.IO.Path.GetDirectoryName(target);

        if (folder is null) throw new TableException($"'{target}' is not a file path");

        RefuseGameWrite(gameFolder, target);

        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        List<StructPropertyData> rows = RowList(data);
        IReadOnlyList<GameTableRow> before = Rows(data, asset);

        StructPropertyData from = rows.FirstOrDefault(item => string.Equals(item.Name.ToString(), template, StringComparison.OrdinalIgnoreCase))
            ?? throw new TableException($"the table has no row named '{template}' to copy, so nothing was written");

        if (rows.Any(item => string.Equals(item.Name.ToString(), name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new TableException($"the table already holds a row named '{name}', so nothing was written");
        }

        StructPropertyData copy = (StructPropertyData)Clone(from);
        copy.Name = new FName(asset, name, 0);

        var changed = new List<TableRowValue>();

        foreach ((string field, string value) in values)
        {
            PropertyData column = (copy.Value ?? new List<PropertyData>())
                .FirstOrDefault(item => string.Equals(Clean(item.Name.ToString()), field, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name.ToString(), field, StringComparison.OrdinalIgnoreCase))
                ?? throw new TableException($"{template} has no value named '{field}', so nothing was written");

            if (!ActorProperties.CanWrite(column, string.Empty))
            {
                throw new TableException(
                    $"{template}.{Clean(column.Name.ToString())} is a {column.GetType().Name}, which this build reads but does not write, so nothing was written");
            }

            string was = ActorProperties.Format(column, string.Empty);
            string now;

            try
            {
                now = ActorProperties.Set(asset, column, string.Empty, value);
            }
            catch (RoomEditException error)
            {
                throw new TableException(error.Message);
            }

            changed.Add(new TableRowValue(Clean(column.Name.ToString()), was, now));
        }

        rows.Add(copy);

        Directory.CreateDirectory(folder);

        string temp = System.IO.Path.Combine(folder, "." + System.IO.Path.GetFileName(target) + ".row-" + Guid.NewGuid().ToString("n")[..8]);

        try
        {
            asset.Write(temp);

            UAsset written = Load(temp);
            DataTableExport table = TableOf(written, temp);
            IReadOnlyList<GameTableRow> after = Rows(table, written);

            if (after.Count != before.Count + 1)
            {
                throw new TableException($"the copy holds {after.Count} rows where {before.Count + 1} were asked for, so nothing was written");
            }

            GameTableRow? made = after.FirstOrDefault(item => item.Name == name)
                ?? throw new TableException($"the new row '{name}' does not read back, so nothing was written");

            foreach (TableRowValue value in changed)
            {
                string? now = made.Fields.FirstOrDefault(item => string.Equals(item.Name, value.Field, StringComparison.Ordinal))?.Value;

                if (!string.Equals(now, value.After, StringComparison.Ordinal))
                {
                    throw new TableException($"{name}.{value.Field} read back as '{now}' instead of '{value.After}', so nothing was written");
                }
            }

            bool others = SameRows(before, after, name);

            if (!others)
            {
                throw new TableException("a row other than the new one changed on write, so nothing was written");
            }

            long bytesAfter = new FileInfo(temp).Length;
            string summary = dryRun
                ? $"dry run: {key} would gain the row {name} from {template}; nothing was written"
                : $"{key}: the row {name} was added from {template} with {changed.Count} value(s) changed";

            if (dryRun)
            {
                return new TableAddResult(key, template, name, target, null, true, new FileInfo(path).Length, bytesAfter, before.Count, after.Count, changed, others, summary);
            }

            string? backup = null;

            if (File.Exists(target))
            {
                backup = target + ".bak";
                File.Copy(target, backup, overwrite: true);
            }

            File.Move(temp, target, overwrite: true);

            return new TableAddResult(key, template, name, target, backup, false, new FileInfo(path).Length, new FileInfo(target).Length, before.Count, after.Count, changed, others, summary);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>
    /// The asset path of one soft object value, for every row that sets it. A table
    /// shows an asset as the word <c>asset</c> in the page; a rule needs the path the
    /// row points at, so it can ask whether that package is in the game folder.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AssetPaths(string gameFolder, string key, string field)
    {
        string path = PathOf(gameFolder, key);
        UAsset asset = Load(path);
        DataTableExport data = TableOf(asset, path);
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (StructPropertyData row in RowsOf(data))
        {
            PropertyData? column = ColumnOf(row, field);

            if (column is null) continue;

            string value = AssetPath(column);

            if (value.Length > 0) paths[row.Name.ToString()] = value;
        }

        return paths;
    }

    /// <summary>The package path of a soft object value, or empty when the value names none.</summary>
    private static string AssetPath(PropertyData property)
    {
        foreach (string name in new[] { "AssetPathName", "Value" })
        {
            object? held = property.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(property);
            string text = (held?.ToString() ?? string.Empty).Trim();

            // Some shapes print as a tuple: (/Game/…/BP_X, BP_X_C, ). Take the path.
            if (text.StartsWith('('))
            {
                int comma = text.IndexOf(',', StringComparison.Ordinal);
                if (comma > 1) text = text[1..comma].Trim();
            }

            if (text.Length > 0 && !string.Equals(text, "None", StringComparison.Ordinal)) return text;
        }

        return string.Empty;
    }

    /// <summary>Refuse a write inside the game's own table folder; the copy belongs somewhere else.</summary>
    public static void RefuseGameWrite(string gameFolder, string output)
    {
        string root = System.IO.Path.GetFullPath(Root(gameFolder)) + System.IO.Path.DirectorySeparatorChar;
        string target = System.IO.Path.GetFullPath(output);

        if (target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new TableException(
                $"'{target}' is in the game's own table folder. Write the copy somewhere else; an install step puts it in the game.");
        }
    }

    /// <summary>The column name without the build suffix: <c>RoomWidth_11_71F1…</c> becomes <c>RoomWidth</c>.</summary>
    public static string Clean(string column)
    {
        string[] parts = column.Split('_');

        return parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? parts[0]
            : column;
    }

    private static UAsset Load(string path) => Cvr.Core.Packages.PackageFile.Open(path);

    private static DataTableExport TableOf(UAsset asset, string path)
    {
        foreach (Export export in asset.Exports)
        {
            if (export is DataTableExport table) return table;
        }

        throw new TableException($"'{path}' holds no data table");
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

    /// <summary>
    /// The row list itself, so one row can be added. The table holds it in a field a
    /// caller cannot reach through the public shape, exactly as the reader does.
    /// </summary>
    private static List<StructPropertyData> RowList(DataTableExport table)
    {
        object? held = typeof(DataTableExport)
            .GetField("Table", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(table);

        object? rows = held?.GetType().GetField("Data", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(held)
            ?? held?.GetType().GetProperty("Data", BindingFlags.Public | BindingFlags.Instance)?.GetValue(held);

        return rows as List<StructPropertyData>
            ?? throw new TableException("this table keeps its rows in a shape this build cannot add to, so nothing was written");
    }

    /// <summary>A property and every value under it, with no shared lists with the original.</summary>
    private static PropertyData Clone(PropertyData property)
    {
        PropertyData copy = (PropertyData)property.Clone();

        switch (copy)
        {
            case StructPropertyData structure when structure.Value is not null:
                structure.Value = structure.Value.Select(Clone).ToList();
                break;
            case ArrayPropertyData array when array.Value is not null:
                array.Value = array.Value.Select(Clone).ToArray();
                break;
        }

        return copy;
    }

    /// <summary>True when every row other than the new one reads back as it was.</summary>
    private static bool SameRows(IReadOnlyList<GameTableRow> before, IReadOnlyList<GameTableRow> after, string added)
    {
        foreach (GameTableRow row in before)
        {
            GameTableRow? now = after.FirstOrDefault(item => item.Name == row.Name);

            if (now is null || now.Fields.Count != row.Fields.Count) return false;

            for (int index = 0; index < row.Fields.Count; index++)
            {
                if (row.Fields[index].Column != now.Fields[index].Column) return false;
                if (row.Fields[index].Value != now.Fields[index].Value) return false;
            }
        }

        return !before.Any(row => row.Name == added);
    }

    private static IReadOnlyList<GameTableRow> Rows(DataTableExport table, UAsset asset) =>
        RowsOf(table)
            .Select(row => new GameTableRow(
                row.Name.ToString(),
                (row.Value ?? new List<PropertyData>())
                    .Select(column =>
                    {
                        string name = Clean(column.Name.ToString());
                        string kind = Kind(column);
                        string value = ActorProperties.Format(column, string.Empty);

                        // An object value holds the import it names; show that name, not
                        // the word "object", so a track or a class can be read.
                        if (column is ObjectPropertyData named && named.Value.Index < 0 && -named.Value.Index <= asset.Imports.Count)
                        {
                            value = asset.Imports[-named.Value.Index - 1].ObjectName.ToString();
                        }

                        // A shape this build only reads shows its kind, not the name
                        // of a C# type a person does not care about.
                        if (string.Equals(value, column.GetType().Name, StringComparison.Ordinal)) value = kind;

                        return new GameTableField(
                            column.Name.ToString(),
                            name,
                            ActorProperties.Label(name),
                            kind,
                            value,
                            ActorProperties.CanWrite(column, string.Empty));
                    })
                    .ToArray()))
            .ToArray();

    private static StructPropertyData RowOf(DataTableExport table, string name) =>
        RowsOf(table).FirstOrDefault(row => string.Equals(row.Name.ToString(), name, StringComparison.OrdinalIgnoreCase))
        ?? throw new TableException($"the table has no row named '{name}', so nothing was written");

    private static PropertyData? ColumnOf(StructPropertyData row, string field) =>
        (row.Value ?? new List<PropertyData>()).FirstOrDefault(column =>
            string.Equals(Clean(column.Name.ToString()), field, StringComparison.OrdinalIgnoreCase)
            || string.Equals(column.Name.ToString(), field, StringComparison.OrdinalIgnoreCase));

    private static string RowStructOf(DataTableExport table)
    {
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

    private static bool SameValues(IReadOnlyList<GameTableRow> before, IReadOnlyList<GameTableRow> after, string row, string field)
    {
        if (before.Count != after.Count) return false;

        for (int index = 0; index < before.Count; index++)
        {
            if (before[index].Name != after[index].Name) return false;
            if (before[index].Fields.Count != after[index].Fields.Count) return false;

            for (int column = 0; column < before[index].Fields.Count; column++)
            {
                GameTableField left = before[index].Fields[column];
                GameTableField right = after[index].Fields[column];

                if (left.Column != right.Column) return false;
                if (left.Value == right.Value) continue;

                bool edited = before[index].Name == row && string.Equals(left.Name, field, StringComparison.Ordinal);

                if (!edited) return false;
            }
        }

        return true;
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
        if (type is "StructPropertyData") return "struct";
        if (type is "ArrayPropertyData") return "array";
        if (type is "MapPropertyData") return "map";
        if (type is "EnumPropertyData") return "enum";
        if (type is "SoftObjectPropertyData" or "SoftObjectPathPropertyData") return "asset";

        return "other";
    }
}
