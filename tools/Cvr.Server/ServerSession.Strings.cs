using Cvr.Core.Locres;
using Cvr.Core.Strings;

namespace Cvr.Server;

/// <summary>
/// The three string tables and the locres file, and one value of one of them,
/// written in a copy. These are phases 52 and 53 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The file a person picks beside the three tables, so both kinds sit in one list.</summary>
    public const string LocresName = "Game.locres";

    /// <summary>One file: its keys and the text under each, in file order.</summary>
    public object Strings(string? table)
    {
        string game = RequireGame();
        string name = string.IsNullOrWhiteSpace(table) ? StringTables.Names[0] : table;

        if (IsLocres(name)) return Locres(game);

        try
        {
            StringTableReport report = StringTables.Read(game, name);

            return new
            {
                report.Name,
                report.Path,
                report.Bytes,
                report.TableId,
                Tables = Names(),
                Entries = report.Entries,
                report.Skipped,
                report.Milliseconds,
                Note = "Each key keeps its file order. Every byte of the payload is read: the 13-byte header, the table id, the count, the key and value pairs, and the 4-byte tail.",
            };
        }
        catch (StringTableException error)
        {
            throw new SessionException("text_unreadable", error.Message);
        }
    }

    /// <summary>Set one key's text in a copy of the table or the locres file, then read the copy back.</summary>
    public object StringsSet(string? table, string key, string value, bool dryRun, string? output)
    {
        string game = RequireGame();
        string name = string.IsNullOrWhiteSpace(table) ? StringTables.Names[0] : table;

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new SessionException("text_missing", "a key is needed.", 400);
        }

        if (IsLocres(name))
        {
            int dot = key.IndexOf('.', StringComparison.Ordinal);

            if (dot <= 0 || dot == key.Length - 1)
            {
                throw new SessionException("text_missing", $"'{key}' is not a locres key of the form Namespace.Key.", 400);
            }

            try
            {
                return LocresFile.Set(game, key[..dot], key[(dot + 1)..], value ?? string.Empty, output ?? TextPath(LocresName), dryRun);
            }
            catch (LocresException error)
            {
                throw new SessionException("bad_text_edit", error.Message);
            }
        }

        try
        {
            return StringTables.Set(game, name, key, value ?? string.Empty, output ?? TextPath(name), dryRun);
        }
        catch (StringTableException error)
        {
            throw new SessionException("bad_text_edit", error.Message);
        }
    }

    private object Locres(string game)
    {
        try
        {
            LocresReport report = LocresFile.Read(game);

            return new
            {
                report.Path,
                report.Bytes,
                Name = LocresName,
                TableId = string.Join(", ", report.Namespaces),
                Tables = Names(),
                Entries = report.Entries.Select(entry => new
                {
                    Key = entry.Namespace + "." + entry.Key,
                    entry.Value,
                    Space = entry.Namespace,
                }),
                Skipped = Array.Empty<string>(),
                report.Milliseconds,
                Note = $"Version {report.Version} with a text table of {report.Texts.Count} text(s) for {report.Entries.Count} key(s): "
                    + $"{report.Texts.Count(text => text.References > 1)} text(s) are shared by more than one key, and a text a copy changes is split so the other key keeps its own.",
            };
        }
        catch (LocresException error)
        {
            throw new SessionException("text_unreadable", error.Message);
        }
    }

    private static bool IsLocres(string name) => string.Equals(name, LocresName, StringComparison.OrdinalIgnoreCase);

    private static string[] Names() => StringTables.Names.Append(LocresName).ToArray();

    /// <summary>Where a string edit writes its copy: beside the workspace file, never in the game folder.</summary>
    private string TextPath(string table)
    {
        string? workspace = WorkspacePath;
        string folder = (workspace is null ? null : System.IO.Path.GetDirectoryName(workspace)) ?? System.IO.Path.GetTempPath();

        return System.IO.Path.Combine(folder, "edits", table + (IsLocres(table) ? string.Empty : ".uasset"));
    }
}
