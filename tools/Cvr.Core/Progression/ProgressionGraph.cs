namespace Cvr.Core.Progression;

using Cvr.Core.Saves;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

/// <summary>A progression table that cannot be read. The message is shown as it is.</summary>
public sealed class ProgressionException : Exception
{
    public ProgressionException(string message) : base(message) { }
}

/// <summary>One gate that a card opens, with what the rest of that alternative needs.</summary>
public sealed record UnlockGate(string Name, string State, IReadOnlyList<string> Also, string Note);

/// <summary>One unlock, in the order the save keeps it.</summary>
public sealed record ProgressionUnlock(
    string Name,
    int Place,
    bool InSave,
    bool HasRow,
    IReadOnlyList<UnlockGate> Opens);

/// <summary>
/// One requirement row: the alternatives it accepts. Each alternative is the set of
/// unlocks it needs together, so the gate opens when one alternative is complete.
/// </summary>
public sealed record ProgressionGate(
    string Name,
    IReadOnlyList<IReadOnlyList<string>> Alternatives,
    string State,
    IReadOnlyList<string> Missing);

/// <summary>The unlocks, the gates they open, and the save's word on each.</summary>
public sealed record ProgressionReport(
    string SavePath,
    string ProgressionTable,
    string RequirementTable,
    int Unlocks,
    int Gates,
    int InSave,
    int Open,
    int Closed,
    int Unproven,
    string Sum,
    IReadOnlyList<ProgressionUnlock> Order,
    IReadOnlyList<ProgressionGate> GateList,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>
/// The progression graph. A requirement row is a list of alternatives, and one
/// alternative is a list of unlock names joined by a comma: every name in it is
/// needed. A row with one alternative per array item accepts any of them. The save's
/// <c>ProgressionList</c> says which unlocks it holds, so a gate is open when the
/// save holds every name of one alternative. A gate that names an unlock with no row,
/// or a save with no <c>ProgressionList</c>, is unproven rather than met.
/// </summary>
public static class ProgressionGraph
{
    /// <summary>The two tables, by name, in the folders the game keeps them.</summary>
    public static readonly IReadOnlyList<string> TableNames = new[] { "DT_ProgressionParameter", "DT_RequirementParameter" };

    /// <summary>The unlock the requirements ask for, and the save, in one graph.</summary>
    public static ProgressionReport Read(string gameFolder, string? savePath = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string content = Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new ProgressionException($"the game has no Content folder at '{content}', so no requirement was read.");
        }

        string progression = Find(content, "DT_ProgressionParameter");
        string requirement = Find(content, "DT_RequirementParameter");
        var notes = new List<string>();

        List<string> rows = RowNames(progression);

        var gates = new List<ProgressionGate>();
        var names = rows.ToHashSet(StringComparer.Ordinal);

        foreach (var (name, parts) in Gates(requirement))
        {
            var missing = parts.SelectMany(part => part).Where(part => !names.Contains(part)).Distinct(StringComparer.Ordinal).ToArray();
            gates.Add(new ProgressionGate(name, parts, "unproven", missing));
        }

        string? save = savePath ?? FindSave(gameFolder, notes);
        IReadOnlyList<string> held = Array.Empty<string>();
        bool hasList = false;

        if (save is not null)
        {
            SaveFile file = Gvas.Read(save);
            SaveProperty? list = file.Properties.FirstOrDefault(property => property.Name == "ProgressionList");
            hasList = list is not null;
            held = list?.Entries.Select(entry => entry.Value).Where(value => value.Length > 0).ToArray() ?? Array.Empty<string>();

            if (!hasList) notes.Add("the save holds no ProgressionList property, so no unlock is proved and every gate stays unproven.");
        }
        else
        {
            notes.Add("there is no save to read, so no gate can be answered and every gate stays unproven.");
        }

        var heldSet = held.ToHashSet(StringComparer.Ordinal);
        var answered = new List<ProgressionGate>();

        foreach (ProgressionGate gate in gates)
        {
            string state = gate.Missing.Count > 0 ? "unproven"
                : !hasList ? "unproven"
                : gate.Alternatives.Any(alternative => alternative.All(heldSet.Contains)) ? "open"
                : "closed";

            answered.Add(gate with { State = state });
        }

        // The save's own order first, then the rows it never gained, so a card shows
        // even when the unlock is not there.
        var sequence = held.Concat(rows.Where(name => !heldSet.Contains(name))).ToList();
        var order = new List<ProgressionUnlock>();

        foreach (string name in sequence)
        {
            int place = order.Count + 1;
            bool inSave = heldSet.Contains(name);
            var opens = new List<UnlockGate>();

            foreach (ProgressionGate gate in answered)
            {
                if (!gate.Alternatives.Any(alternative => alternative.Contains(name, StringComparer.Ordinal))) continue;

                IReadOnlyList<string>? chosen = gate.Alternatives
                    .Where(alternative => alternative.Contains(name, StringComparer.Ordinal))
                    .OrderBy(alternative => alternative.Count)
                    .FirstOrDefault();

                var also = chosen?.Where(item => !string.Equals(item, name, StringComparison.Ordinal)).ToArray() ?? Array.Empty<string>();

                // A gate with several alternatives is passed by one of them, so its note
                // says so rather than calling one unlock enough.
                string note = chosen is null
                    ? "no alternative names it"
                    : gate.Alternatives.Count > 1 ? $"one of {gate.Alternatives.Count} ways"
                    : also.Length == 0 ? "on its own"
                    : "with " + string.Join(" and ", also);

                opens.Add(new UnlockGate(gate.Name, gate.State, also, note));
            }

            order.Add(new ProgressionUnlock(name, place, inSave, names.Contains(name), opens));
        }

        var ordered = order.ToArray();
        int open = answered.Count(gate => gate.State == "open");
        int closed = answered.Count(gate => gate.State == "closed");
        int unproven = answered.Count(gate => gate.State == "unproven");

        string sum = hasList
            ? $"The save holds {held.Count} of {rows.Count} unlock(s) in ProgressionList, so {open} of {answered.Count} requirement gate(s) are open here, {closed} are closed and {unproven} are unproven."
            : $"No ProgressionList was read, so the unlock the save holds is unknown: {unproven} of {answered.Count} requirement gate(s) are unproven.";

        watch.Stop();

        return new ProgressionReport(
            save ?? "",
            Path.GetFileName(progression),
            Path.GetFileName(requirement),
            rows.Count,
            answered.Count,
            held.Count,
            open,
            closed,
            unproven,
            sum.Trim(),
            ordered,
            answered,
            notes.Distinct(StringComparer.Ordinal).ToArray(),
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The table's path under Content, wherever the game keeps it.</summary>
    private static string Find(string content, string name)
    {
        string? path = Directory.EnumerateFiles(content, name + ".uasset", SearchOption.AllDirectories).FirstOrDefault();

        if (path is null)
        {
            throw new ProgressionException($"the game holds no {name}.uasset under 'Content', so the progression was not read.");
        }

        return path;
    }

    /// <summary>The save the game writes first, under Saved/SaveGames.</summary>
    private static string? FindSave(string gameFolder, List<string> notes)
    {
        string folder = Path.Combine(gameFolder, "Saved", "SaveGames");

        if (!Directory.Exists(folder))
        {
            notes.Add($"there is no save folder at '{folder}'.");
            return null;
        }

        string? save = Directory.EnumerateFiles(folder, "*.sav", SearchOption.TopDirectoryOnly)
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (save is null) notes.Add($"there is no .sav file in '{folder}'.");

        return save;
    }

    /// <summary>Every row name of a table, in its own order.</summary>
    private static List<string> RowNames(string path)
    {
        try
        {
            var package = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
            DataTableExport? data = package.Exports.OfType<DataTableExport>().FirstOrDefault();

            if (data?.Table?.Data is null)
            {
                throw new ProgressionException($"'{Path.GetFileName(path)}' holds no data table, so its rows were not read.");
            }

            return data.Table.Data.Select(row => row.Name.ToString()).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException)
        {
            throw new ProgressionException($"'{Path.GetFileName(path)}' could not be read: {error.Message}");
        }
    }

    /// <summary>
    /// Every gate of the requirement table: its name, and the alternatives it accepts.
    /// One array item is one alternative, and the names inside it are joined by a comma.
    /// </summary>
    private static List<(string Name, IReadOnlyList<IReadOnlyList<string>> Parts)> Gates(string path)
    {
        try
        {
            var package = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
            DataTableExport? data = package.Exports.OfType<DataTableExport>().FirstOrDefault();

            if (data?.Table?.Data is null)
            {
                throw new ProgressionException($"'{Path.GetFileName(path)}' holds no data table, so its gates were not read.");
            }

            var gates = new List<(string, IReadOnlyList<IReadOnlyList<string>>)>();

            foreach (var row in data.Table.Data)
            {
                var parts = new List<IReadOnlyList<string>>();

                foreach (var value in row.Value ?? new List<PropertyData>())
                {
                    if (value is not ArrayPropertyData array) continue;

                    foreach (StrPropertyData item in array.Value.OfType<StrPropertyData>())
                    {
                        string[] names = item.Value.ToString()
                            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                        if (names.Length > 0) parts.Add(names);
                    }
                }

                // A row with no field names nothing, so it accepts nothing and shows as such.
                if (parts.Count == 0) parts.Add(Array.Empty<string>());

                gates.Add((row.Name.ToString(), parts));
            }

            return gates;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException)
        {
            throw new ProgressionException($"'{Path.GetFileName(path)}' could not be read: {error.Message}");
        }
    }
}
