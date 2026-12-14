using System.ComponentModel;
using System.Text.Json;
using Cvr.Core.Saves;
using Cvr.Core.Tables;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// The game data panels as MCP tools: the tables and the saves. Every tool calls
/// the same core a CLI route calls, a set writes a copy and reads it back, and a
/// set with no <c>dryRun</c> asked for is a dry run.
/// </summary>
[McpServerToolType]
public static class GameDataTools
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerTool(Name = "table_list", ReadOnly = true, Idempotent = true)]
    [Description("List every DataTable in a game folder: its key, its title, the file and its size, and whether this build has a sheet for it.")]
    public static string TableList([Description("The game folder, the one with Content and Config.")] string game)
    {
        try
        {
            IReadOnlyList<TableCatalogEntry> catalog = GameTables.Catalog(game);

            ToolData.LastTables = new
            {
                game = System.IO.Path.GetFullPath(game),
                count = catalog.Count,
                tables = catalog,
            };

            return Text(new
            {
                game = System.IO.Path.GetFullPath(game),
                root = GameTables.Root(game),
                count = catalog.Count,
                sheets = catalog.Count(entry => entry.IsSheet),
                tables = catalog,
            });
        }
        catch (TableException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "table_show", ReadOnly = true, Idempotent = true)]
    [Description("Read one table: every row, every value, which values this build may write, and the sheet groups when the table has one.")]
    public static string TableShow(
        [Description("The game folder.")] string game,
        [Description("The table key, such as DT_RoomParameter or Item/DT_WeaponParameter.")] string table)
    {
        try
        {
            GameTableReport report = GameTables.Read(game, table);

            ToolData.LastTable = new
            {
                game = System.IO.Path.GetFullPath(game),
                key = report.Key,
                title = report.Title,
                path = report.Path,
                rows = report.Rows.Count,
                rowNames = report.Rows.Select(row => row.Name).Take(50).ToArray(),
            };

            return Text(new
            {
                report.Key,
                report.Title,
                report.Path,
                report.RowStruct,
                report.Editable,
                rows = report.Rows.Count,
                sheet = report.Sheet is null ? null : new { report.Sheet.Title, report.Sheet.Blurb },
                groups = report.Sheet?.Groups,
                values = report.Rows.Select(row => new
                {
                    row = row.Name,
                    fields = row.Fields.Select(field => new { field.Name, field.Kind, field.Value, field.Editable }),
                }),
            });
        }
        catch (TableException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "table_set", ReadOnly = false, Idempotent = false)]
    [Description("Set one value of one table row in a copy, then read the copy back and compare every other value. Default is a dry run: it checks the whole write and keeps nothing. The game's own table is never written.")]
    public static string TableSet(
        [Description("The game folder.")] string game,
        [Description("The table key, such as DT_RoomParameter.")] string table,
        [Description("The row, such as DAC_000.")] string row,
        [Description("The value name, without the build suffix, such as RoomWidth.")] string field,
        [Description("The new value as text.")] string value,
        [Description("Where to write the copy. Ignored on a dry run. It must not be in the game's table folder.")] string? output = null,
        [Description("Check the write and keep nothing. True by default; set false with an output to keep the copy.")] bool dryRun = true,
        [Description("Write the file. A dry run needs no confirm; a kept write needs confirm true.")] bool confirm = false)
    {
        if (!dryRun)
        {
            WriteGuard.Check(output ?? string.Empty, confirm, "table_set");
        }

        if (dryRun && string.IsNullOrWhiteSpace(output))
        {
            output = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-gate-table-" + Guid.NewGuid().ToString("n")[..8] + ".uasset");
        }

        if (!dryRun && string.IsNullOrWhiteSpace(output))
        {
            throw new McpException("a kept write needs an output path outside the game's table folder; call again with output set, or leave dryRun true.");
        }

        try
        {
            TableWriteResult result = GameTables.Set(game, table, row, field, value, output!, dryRun);

            if (!dryRun && File.Exists(result.Output))
            {
                byte[] written = File.ReadAllBytes(result.Output);
                WriteGuard.Record("table_set", result.Output, written.Length, Cvr.Core.Editing.FileBackup.HashBytes(written));
            }

            return Text(new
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
                written = !dryRun && File.Exists(result.Output),
            });
        }
        catch (TableException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "row_enemy_new", ReadOnly = false, Idempotent = false)]
    [Description("Add a row to the enemy table as a copy of one that is there, with values you give. The row keeps the template's class, so it names an enemy class the game already has. Nothing is written into the game's table folder, and the game needs a cook to load the row.")]
    public static string RowEnemyNew(
        [Description("The game folder.")] string game,
        [Description("The row to copy, such as Skeleton.")] string template,
        [Description("The name of the new row.")] string row,
        [Description("Values to change, as Field=Value, for example Health=40. Only a value this build writes is accepted.")] string[]? values = null,
        [Description("Where to write the copy. It must not be in the game's table folder.")] string? output = null,
        [Description("Check the write and keep nothing. True by default.")] bool dryRun = true,
        [Description("Write the file. A dry run needs no confirm; a kept write needs confirm true.")] bool confirm = false) =>
        NewRow("row_enemy_new", game, "DT_EnemyParameter", template, row, values, output, dryRun, confirm);

    [McpServerTool(Name = "row_weapon_new", ReadOnly = false, Idempotent = false)]
    [Description("Add a row to the weapon table as a copy of one that is there, with values you give. The row keeps the template's class and animation. Nothing is written into the game's table folder, and the game needs a cook to load the row.")]
    public static string RowWeaponNew(
        [Description("The game folder.")] string game,
        [Description("The row to copy.")] string template,
        [Description("The name of the new row.")] string row,
        [Description("Values to change, as Field=Value.")] string[]? values = null,
        [Description("Where to write the copy. It must not be in the game's table folder.")] string? output = null,
        [Description("Check the write and keep nothing. True by default.")] bool dryRun = true,
        [Description("Write the file. A dry run needs no confirm; a kept write needs confirm true.")] bool confirm = false) =>
        NewRow("row_weapon_new", game, "Item/DT_WeaponParameter", template, row, values, output, dryRun, confirm);

    [McpServerTool(Name = "row_ability_new", ReadOnly = false, Idempotent = false)]
    [Description("Add a row to the ability table as a copy of one that is there, with values you give. The row keeps the template's class. Nothing is written into the game's table folder, and the game needs a cook to load the row.")]
    public static string RowAbilityNew(
        [Description("The game folder.")] string game,
        [Description("The row to copy.")] string template,
        [Description("The name of the new row.")] string row,
        [Description("Values to change, as Field=Value.")] string[]? values = null,
        [Description("Where to write the copy. It must not be in the game's table folder.")] string? output = null,
        [Description("Check the write and keep nothing. True by default.")] bool dryRun = true,
        [Description("Write the file. A dry run needs no confirm; a kept write needs confirm true.")] bool confirm = false) =>
        NewRow("row_ability_new", game, "Item/DT_SpecialParameter", template, row, values, output, dryRun, confirm);

    /// <summary>One new row, from one of the three row tools, through the one core call.</summary>
    private static string NewRow(
        string tool,
        string game,
        string table,
        string template,
        string row,
        string[]? values,
        string? output,
        bool dryRun,
        bool confirm)
    {
        var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string pair in values ?? Array.Empty<string>())
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);

            if (equals <= 0)
            {
                throw new McpException($"'{pair}' is not a value: write it as Field=Value, for example Health=40.");
            }

            pairs[pair[..equals]] = pair[(equals + 1)..];
        }

        if (dryRun && string.IsNullOrWhiteSpace(output))
        {
            output = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-row-" + Guid.NewGuid().ToString("n")[..8] + ".uasset");
        }

        if (!dryRun)
        {
            WriteGuard.Check(output ?? string.Empty, confirm, tool);
        }

        if (!dryRun && string.IsNullOrWhiteSpace(output))
        {
            throw new McpException("a kept write needs an output path outside the game's table folder; call again with output set, or leave dryRun true.");
        }

        try
        {
            TableAddResult result = GameTables.AddRow(game, table, template, row, pairs, output!, dryRun);

            if (!dryRun && File.Exists(result.Output))
            {
                byte[] written = File.ReadAllBytes(result.Output);
                WriteGuard.Record(tool, result.Output, written.Length, Cvr.Core.Editing.FileBackup.HashBytes(written));
            }

            return Text(new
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
                written = !dryRun && File.Exists(result.Output),
            });
        }
        catch (TableException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "music_track_check", ReadOnly = true, Idempotent = true)]
    [Description("Measure one music package: the WAV header inside it, the bytes it declares, the bytes it stores, and whether this build can replace the audio. It cannot for this game, and the answer says why with the numbers.")]
    public static string MusicTrackCheck(
        [Description("The game folder.")] string game,
        [Description("The track name, for example DOS_DarkChapel.")] string track)
    {
        try
        {
            Cvr.Core.Audio.MusicTrack measured = Cvr.Core.Audio.MusicTracks.Read(game, track);

            return Text(new
            {
                measured.Name,
                measured.Path,
                measured.Bytes,
                measured.RiffOffset,
                measured.SampleRate,
                measured.Channels,
                measured.Bits,
                measured.Duration,
                measured.DeclaredPcmBytes,
                measured.StoredBytes,
                measured.Entropy,
                measured.ZeroShare,
                measured.HasOgg,
                measured.CanReplace,
                measured.Why,
            });
        }
        catch (Cvr.Core.Audio.MusicTrackException error)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "save_read", ReadOnly = true, Idempotent = true)]
    [Description("Read a GVAS save without Unreal: the class, the engine, every property it holds, the flags and item entries, what was not read, and whether reading then writing gives the same bytes. It never writes.")]
    public static string SaveRead([Description("The save file, such as Saved/SaveGames/Data0.sav.")] string file)
    {
        try
        {
            SaveFile save = Gvas.Read(file);
            bool same = Gvas.Write(save).AsSpan().SequenceEqual(File.ReadAllBytes(file));

            ToolData.LastSave = new
            {
                path = System.IO.Path.GetFullPath(file),
                saveClass = save.Header.ClassName,
                engine = save.Header.Engine,
                bytes = save.Bytes,
                properties = save.Properties.Count,
                roundTrips = same,
            };

            return Text(new
            {
                path = System.IO.Path.GetFullPath(file),
                bytes = save.Bytes,
                saveClass = save.Header.ClassName,
                engine = save.Header.Engine,
                packages = $"{save.Header.PackageUe4}/{save.Header.PackageUe5}",
                saveVersion = save.Header.SaveVersion,
                customVersions = save.Header.CustomVersions.Count,
                properties = save.Properties.Select(property => new
                {
                    property.Name,
                    property.Type,
                    property.Size,
                    property.Value,
                    property.Understood,
                    items = property.Entries.Count,
                    property.Entries,
                }),
                notRead = save.NotRead.Select(property => new { property.Name, property.Type, property.Size }),
                roundTrips = same,
                readOnly = ServerSessionReadOnly,
            });
        }
        catch (SaveFormatException error)
        {
            throw new McpException(error.Message);
        }
    }

    private const string ServerSessionReadOnly =
        "Read only. This tool reads the save and nothing else: there is no write, no copy and no .bak here.";

    private static string Text(object value) => JsonSerializer.Serialize(value, Json);
}
