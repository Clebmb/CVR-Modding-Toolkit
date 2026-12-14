using Cvr.Core.Tables;

namespace Cvr.Server;

/// <summary>
/// The game's own tables: every DataTable in the folder, the room sheet and the
/// enemy sheet, and one value written to a copy. This is phase 29 and 34 of the
/// roadmap, on the shared table engine in <see cref="GameTables"/>.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every table in the game folder, with the sheets this build knows.</summary>
    public object Tables()
    {
        string game = RequireGame();

        try
        {
            IReadOnlyList<TableCatalogEntry> catalog = GameTables.Catalog(game);

            return new
            {
                game,
                root = GameTables.Root(game),
                count = catalog.Count,
                sheets = Sheets.All,
                tables = catalog,
                summary = $"{catalog.Count} table(s) under Content/DataTable, {catalog.Count(entry => entry.IsSheet)} with a sheet.",
            };
        }
        catch (TableException error)
        {
            throw new SessionException("tables_unreadable", error.Message);
        }
    }

    /// <summary>One table: every row, every value, and the sheet groups when it has one.</summary>
    public object Table(string? key)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new SessionException("table_key_missing", "name the table to read, such as DT_RoomParameter.", 400);
        }

        try
        {
            return GameTables.Read(game, key);
        }
        catch (TableException error)
        {
            throw new SessionException("table_unreadable", error.Message);
        }
    }

    /// <summary>Set one value of one row, in a copy under the toolkit's own edits folder.</summary>
    public object TableSet(string? key, string? row, string? field, string? value, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(row)
            || string.IsNullOrWhiteSpace(field) || value is null)
        {
            throw new SessionException("table_edit_missing", "a table, a row, a value name and a new value are needed.", 400);
        }

        string target = output ?? TablePath(key);

        try
        {
            TableWriteResult result = GameTables.Set(game, key, row, field, value, target, dryRun);

            return new
            {
                result.Table,
                result.Row,
                result.Field,
                result.Value,
                result.Output,
                result.Backup,
                result.DryRun,
                result.BytesBefore,
                result.BytesAfter,
                result.RowsBefore,
                result.RowsAfter,
                result.OtherValuesUnchanged,
                result.Summary,
                report = Table(key),
            };
        }
        catch (TableException error)
        {
            throw new SessionException("bad_table_edit", error.Message);
        }
    }

    /// <summary>Add one row to a table as a copy of one that is there, with values you give.</summary>
    public object TableAdd(string? key, string? template, string? row, IReadOnlyDictionary<string, string>? values, bool dryRun, string? output)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(template) || string.IsNullOrWhiteSpace(row))
        {
            throw new SessionException("row_add_missing", "a table, a row to copy and a name for the new row are needed.", 400);
        }

        string target = output ?? TablePath(key);

        try
        {
            TableAddResult result = GameTables.AddRow(game, key, template, row, values ?? new Dictionary<string, string>(), target, dryRun);

            return new
            {
                result.Table,
                result.Template,
                result.Row,
                result.Output,
                result.Backup,
                result.DryRun,
                result.BytesBefore,
                result.BytesAfter,
                result.RowsBefore,
                result.RowsAfter,
                result.Changed,
                result.OtherRowsUnchanged,
                result.Summary,
                report = Table(key),
            };
        }
        catch (TableException error)
        {
            throw new SessionException("bad_row_add", error.Message);
        }
    }

    /// <summary>Where a table copy goes: beside the workspace, never in the game folder.</summary>
    private string TablePath(string key)
    {
        string? workspace = WorkspacePath;
        string folder = (workspace is null ? null : System.IO.Path.GetDirectoryName(workspace)) ?? System.IO.Path.GetTempPath();
        string name = key.Replace('/', '_').Replace('\\', '_');

        return System.IO.Path.Combine(folder, "tables", name + ".uasset");
    }
}
