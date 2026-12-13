namespace Cvr.Core.Text;

using Cvr.Core.Strings;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

/// <summary>A text that cannot be looked up. The message is shown as it is.</summary>
public sealed class TextShowException : Exception
{
    public TextShowException(string message) : base(message) { }
}

/// <summary>One package that names a string key, with the table it names beside it.</summary>
public sealed record TextShow(string Package, string Asset, int Count, IReadOnlyList<string> Tables);

/// <summary>One rich-text table: what its rows hold, and whether they hold text.</summary>
public sealed record RichTextTable(string Name, string Path, int Rows, IReadOnlyList<string> Fields, bool HoldsText);

/// <summary>Where one text shows: the widgets that name its key, and the rich-text tables.</summary>
public sealed record TextShowsReport(
    string Key,
    string Text,
    string Table,
    IReadOnlyList<TextShow> Shows,
    IReadOnlyList<RichTextTable> RichText,
    string Sum,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>
/// Finds where a text shows. A widget package in a cooked game keeps the pair: the
/// key, and the string table it belongs to. This build looks for the key's bytes in
/// every <c>UW_*</c> and <c>WBP_*</c> package, then reports the package and the table
/// name it finds beside it. Nothing is guessed: a key that occurs nowhere is reported
/// as such.
/// </summary>
public static class TextShows
{
    /// <summary>The prefixes of the widget packages that can name a key.</summary>
    public static readonly IReadOnlyList<string> WidgetPrefixes = new[] { "UW_", "WBP_" };

    /// <summary>The rich-text tables, and whether their rows hold text.</summary>
    public static readonly IReadOnlyList<string> RichTextFolders = new[] { "Text" };

    /// <summary>The rich-text tables of the game by name.</summary>
    public static readonly IReadOnlyList<string> RichTextNames = new[] { "DT_RichTextStyle", "DT_RichTextImage" };

    /// <summary>The key, its text, the widgets that name it and the rich-text tables.</summary>
    public static TextShowsReport Look(string gameFolder, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string content = System.IO.Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new TextShowException($"the game has no Content folder at '{content}', so no widget was read.");
        }

        (string text, string table) = TextOf(gameFolder, key);
        var shows = new List<TextShow>();
        var notes = new List<string>();

        foreach (string file in WidgetFiles(content))
        {
            byte[] bytes = System.IO.File.ReadAllBytes(file);
            int count = Count(bytes, key);

            if (count == 0) continue;

            shows.Add(new TextShow(file, Path.GetFileNameWithoutExtension(file), count, TablesIn(bytes)));
        }

        IReadOnlyList<RichTextTable> rich = RichText(gameFolder, notes);
        string sum = shows.Count == 0
            ? $"No widget package names the key '{key}'. {string.Join(" ", notes)}"
            : $"The key '{key}' shows in {shows.Count} widget package(s): {string.Join(", ", shows.Select(show => show.Asset))}.";
        watch.Stop();

        return new TextShowsReport(key, text, table, shows, rich, sum.Trim(), notes, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The text the key holds, and the table that holds it.</summary>
    private static (string Text, string Table) TextOf(string gameFolder, string key)
    {
        foreach (string name in StringTables.Names)
        {
            StringTableReport report = StringTables.Read(gameFolder, name);
            StringEntry? entry = report.Entries.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));

            if (entry is not null) return (entry.Value, name);
        }

        throw new TextShowException($"no string table holds the key '{key}', so there is no text to look up.");
    }

    /// <summary>Every widget package of the game.</summary>
    private static IEnumerable<string> WidgetFiles(string content) =>
        WidgetPrefixes.SelectMany(prefix => Directory.EnumerateFiles(content, prefix + "*.uasset", SearchOption.AllDirectories))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>How often a key occurs as its own string in a package.</summary>
    private static int Count(byte[] file, string key)
    {
        ReadOnlySpan<byte> needle = System.Text.Encoding.UTF8.GetBytes(key);
        ReadOnlySpan<byte> body = file;
        int count = 0;
        int at = body.IndexOf(needle);

        while (at >= 0)
        {
            count++;
            body = body[(at + needle.Length)..];
            at = body.IndexOf(needle);
        }

        return count;
    }

    /// <summary>The string table names a package also holds, so the pair is visible.</summary>
    private static IReadOnlyList<string> TablesIn(byte[] file) =>
        StringTables.Names.Where(name => file.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(name)) >= 0).ToArray();

    /// <summary>The rich-text tables, read for their rows and their fields.</summary>
    private static IReadOnlyList<RichTextTable> RichText(string gameFolder, List<string> notes)
    {
        var tables = new List<RichTextTable>();

        foreach (string name in RichTextNames)
        {
            string? path = Directory.EnumerateFiles(System.IO.Path.Combine(gameFolder, "Content"), name + ".uasset", SearchOption.AllDirectories).FirstOrDefault();

            if (path is null)
            {
                notes.Add($"the game holds no {name}, so that table was not read.");
                continue;
            }

            try
            {
                var asset = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
                DataTableExport? data = asset.Exports.OfType<DataTableExport>().FirstOrDefault();

                if (data?.Table?.Data is null)
                {
                    notes.Add($"{name}.uasset holds no data table, so its rows were not read.");
                    continue;
                }

                var fields = new List<string>();
                bool text = false;

                foreach (var row in data.Table.Data)
                {
                    foreach (StructPropertyData structure in row.Value?.OfType<StructPropertyData>() ?? Enumerable.Empty<StructPropertyData>())
                    {
                        foreach (var field in structure.Value ?? new List<PropertyData>())
                        {
                            string fieldName = field.Name.ToString();

                            if (!fields.Contains(fieldName)) fields.Add(fieldName);
                            // Only an FText is a sentence; a name or a path is not.
                            if (field is TextPropertyData) text = true;
                        }
                    }
                }

                tables.Add(new RichTextTable(name, path, data.Table.Data.Count, fields, text));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException)
            {
                notes.Add($"{name}.uasset could not be read: {error.Message}");
            }
        }

        return tables;
    }
}
