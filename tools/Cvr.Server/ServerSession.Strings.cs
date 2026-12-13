using Cvr.Core.Strings;

namespace Cvr.Server;

/// <summary>
/// The three string tables and one value of one table, written in a copy. This is
/// phase 52 of the roadmap.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>One string table: its keys and the text under each, in file order.</summary>
    public object Strings(string? table)
    {
        string game = RequireGame();
        string name = string.IsNullOrWhiteSpace(table) ? StringTables.Names[0] : table;

        try
        {
            StringTableReport report = StringTables.Read(game, name);

            return new
            {
                report.Name,
                report.Path,
                report.Bytes,
                report.TableId,
                Tables = StringTables.Names,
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

    /// <summary>Set one key's text in a copy of the table, then read the copy back.</summary>
    public object StringsSet(string? table, string key, string value, bool dryRun, string? output)
    {
        string game = RequireGame();
        string name = string.IsNullOrWhiteSpace(table) ? StringTables.Names[0] : table;

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new SessionException("text_missing", "a key is needed.", 400);
        }

        string target = output ?? TextPath(name);

        try
        {
            return StringTables.Set(game, name, key, value ?? string.Empty, target, dryRun);
        }
        catch (StringTableException error)
        {
            throw new SessionException("bad_text_edit", error.Message);
        }
    }

    /// <summary>Where a string edit writes its copy: beside the workspace file, never in the game folder.</summary>
    private string TextPath(string table)
    {
        string? workspace = WorkspacePath;
        string folder = (workspace is null ? null : System.IO.Path.GetDirectoryName(workspace)) ?? System.IO.Path.GetTempPath();

        return System.IO.Path.Combine(folder, "edits", table + ".uasset");
    }
}
