using Cvr.Core.Saves;
using Cvr.Core.Tables;

namespace Cvr.Server;

/// <summary>What the save panel shows, and the four writes it can ask for.</summary>
public static class SaveEditorApi
{
    /// <summary>The save this build opens when the panel starts: his file, read only.</summary>
    public static string DefaultSave => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CVR", "Saved", "SaveGames", "Data0.sav");

    /// <summary>The copy every write goes to. It is beside the save, and it is not the save.</summary>
    public static string OutputOf(string source) =>
        Path.Combine(Path.GetDirectoryName(source) ?? ".", Path.GetFileNameWithoutExtension(source) + ".edited.sav");

    public static object State(string? gameFolder, string? save)
    {
        string source = Path.GetFullPath(string.IsNullOrWhiteSpace(save) ? DefaultSave : save);

        if (!File.Exists(source))
        {
            throw new SessionException("no_save", $"there is no save at '{source}', so the panel has nothing to show.");
        }

        SaveFile file = Gvas.Read(source);
        string[] flagNames = file.Properties.Where(item => item.Name == "EventFlags")
            .SelectMany(item => item.Entries.Select(entry => entry.Value)).ToArray();
        string[] items = file.Properties.Where(item => item.Name == "ConsumableList")
            .SelectMany(item => item.Entries.Select(entry => entry.Value)).ToArray();
        string[] progression = file.Properties.Where(item => item.Name == "ProgressionList")
            .SelectMany(item => item.Entries.Select(entry => entry.Value)).ToArray();
        string[] rows = Array.Empty<string>();
        string? tableNote = null;

        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
        {
            tableNote = "No game folder is open, so the item picker offers only the names the save holds.";
        }
        else
        {
            try
            {
                // One read, in ItemGraph, the same code the status bar's count comes from.
                rows = Cvr.Core.Items.ItemGraph.RowNames(gameFolder).ToArray();

                if (rows.Length == 0)
                {
                    tableNote = $"The item table read 0 rows from '{gameFolder}', so the picker offers the {items.Length} names the save holds. The status bar reads its count from the same function, and this read found no row.";
                }
            }
            catch (Exception problem)
            {
                // A folder the server opened but this build cannot read a table from is a
                // sentence on the page, not a blank panel.
                tableNote = $"The item table could not be read from '{gameFolder}', so the picker offers the {items.Length} names the save holds: {problem.Message}";
            }
        }

        return new
        {
            source,
            output = OutputOf(source),
            bytes = file.Bytes,
            deaths = file.Properties.FirstOrDefault(item => item.Name == "DeathCount")?.Value,
            flags = flagNames,
            items,
            progression,
            rows,
            tableNote,
            note = "This panel writes a copy of the save. The game reads its own file, so this copy is not in a run until the run is tested (phase 57)."
        };
    }

    public static object Apply(string? gameFolder, SaveEditRequest body)
    {
        string source = Path.GetFullPath(string.IsNullOrWhiteSpace(body.Save) ? DefaultSave : body.Save);
        string output = OutputOf(source);
        SaveEditReport report;

        try
        {
            report = body.What switch
            {
                "deaths" => SaveEdit.SetDeaths(source, output, body.Deaths ?? throw new SessionException("no_value", "name a death count.")),
                "flag" => SaveSplice.SetFlag(source, output, body.Name ?? string.Empty, body.On ?? throw new SessionException("no_value", "say whether to set or clear the flag.")),
                "item" => SaveSplice.SetListItem(source, output, "ConsumableList", body.Name ?? string.Empty, body.On ?? true, gameFolder),
                "progression" => SaveSplice.SetListItem(source, output, "ProgressionList", body.Name ?? string.Empty, body.On ?? true, gameFolder),
                "same" => SaveSplice.SameValue(source, output, body.Name ?? "EventFlags"),
                _ => throw new SessionException("no_what", $"'{body.What}' is not a change this panel writes; it writes deaths, flag, item and progression.")
            };
        }
        catch (SaveEditException problem)
        {
            throw new SessionException("refused", problem.Message);
        }

        return new
        {
            sum = report.Sum,
            report.BytesBefore,
            report.BytesAfter,
            report.Sha256After,
            changes = report.Changes.Select(change => new { property = change.Property, before = change.Before, after = change.After }),
            output
        };
    }
}

public sealed record SaveEditRequest(string? What, string? Save, string? Name, bool? On, int? Deaths);

/// <summary>A seed test run: what it recorded, and what the inputs read as now.</summary>
public sealed record SeedRunRequest(int? Seed);

public static class SeedRunApi
{
    /// <summary>Where the runs live. Nothing here starts the game.</summary>
    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CvrToolkit", "runs");

    public static object State(string? gameFolder)
    {
        string folder = gameFolder ?? string.Empty;
        var runs = new List<object>();

        if (Directory.Exists(Root))
        {
            foreach (string path in Directory.EnumerateDirectories(Root).OrderByDescending(item => item, StringComparer.Ordinal).Take(8))
            {
                try
                {
                    Cvr.Core.Runs.SeedRun run = Cvr.Core.Runs.SeedRuns.Read(path);
                    Cvr.Core.Runs.SeedRunCheck check = Cvr.Core.Runs.SeedRuns.Verify(path);
                    runs.Add(new { run.Seed, run.Id, run.PreparedUtc, check.Sum, same = check.Same, changes = check.Changes.Select(change => change.Path) });
                }
                catch (ArgumentException)
                {
                    // A folder that is not a run is not shown.
                }
            }
        }

        return new
        {
            game = folder,
            runs,
            inputs = folder.Length > 0 && Directory.Exists(folder) ? Cvr.Core.Runs.SeedRuns.InputsOf(folder).Count : 0,
            sentence = "This panel does not start the game. Choose a seed and record a run; then start the game once yourself with that seed. The toolkit reads the recorded inputs again and tells you which of them changed after the run, and two runs with the same seed can be compared."
        };
    }

    public static object Prepare(string? gameFolder, SeedRunRequest body)
    {
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
        {
            throw new SessionException("no_game", "connect a game folder first, so the run can record what it read.");
        }

        Cvr.Core.Runs.SeedRun run = Cvr.Core.Runs.SeedRuns.Prepare(Root, body.Seed ?? 0, gameFolder);

        return new { run.Seed, run.Id, run.Sum, inputs = run.Inputs.Select(item => new { path = item.Path, bytes = item.Bytes, sha256 = item.Sha256 }) };
    }
}
