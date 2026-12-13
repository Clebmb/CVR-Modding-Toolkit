namespace Cvr.Core.Flags;

using Cvr.Core.Saves;
using Cvr.Core.Tables;

/// <summary>A flag that cannot be read. The message is shown as it is.</summary>
public sealed class FlagException : Exception
{
    public FlagException(string message) : base(message) { }
}

/// <summary>One flag, with the save's word on it and the assets that name it.</summary>
public sealed record FlagPair(string Name, bool InSave, IReadOnlyList<string> Assets, string Note);

/// <summary>The save's flags beside the room events, the logic table and the counts.</summary>
public sealed record FlagReport(
    string SavePath,
    long SaveBytes,
    int SaveFlags,
    int EventAssets,
    int LogicRows,
    int LogicFlagFields,
    IReadOnlyList<FlagPair> Pairs,
    string Sum,
    IReadOnlyList<string> Notes,
    int Milliseconds);

/// <summary>
/// Pairs the event flags of a save with the room event assets and the logic table. An
/// event asset is <c>BP_&lt;flag&gt;.uasset</c> under <c>Object/RoomEvent</c>, so its
/// name is the flag it names. The logic table is read too: its rows are rooms and
/// doors, and this build says so rather than pair a flag with a row that cannot hold one.
/// </summary>
public static class FlagPairs
{
    /// <summary>The record of a save, as the game names it.</summary>
    public const string SaveName = "Data0.sav";

    /// <summary>The folder that holds the room events.</summary>
    public static readonly string EventFolder = System.IO.Path.Combine("Content", "Object", "RoomEvent");

    /// <summary>The folder that holds the game modes.</summary>
    public static readonly string ModeFolder = System.IO.Path.Combine("Content", "System", "GameMode");

    /// <summary>The field names a logic row would need to hold a flag.</summary>
    private static readonly string[] FlagFields = { "Flag", "SaveFlag", "EventFlag", "EventFlags", "SaveFlags" };

    /// <summary>Every flag, with the save's word on it and the assets that name it.</summary>
    public static FlagReport Read(string gameFolder, string? savePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        string save = savePath ?? FindSave(gameFolder);

        if (!File.Exists(save))
        {
            throw new FlagException($"there is no save at '{save}', so the flags were not read. A save of this game is Saved/SaveGames/{SaveName}.");
        }

        SaveFile file;

        try
        {
            file = Gvas.Read(save);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            throw new FlagException($"'{Path.GetFileName(save)}' could not be read: {error.Message}");
        }

        SaveProperty? flags = file.Properties.FirstOrDefault(property => property.Name == "EventFlags");
        var inSave = new List<string>();

        if (flags is null)
        {
            throw new FlagException($"'{Path.GetFileName(save)}' holds no EventFlags property, so there is no flag to pair.");
        }

        foreach (SaveEntry entry in flags.Entries)
        {
            string name = entry.Value.Trim();

            if (name.Length > 0 && !inSave.Contains(name, StringComparer.Ordinal)) inSave.Add(name);
        }

        var notes = new List<string>();
        (string[] events, byte[][] eventBytes) = EventAssets(gameFolder, notes);
        (int rows, int flagFields) = Logic(gameFolder, notes);
        var modeBytes = Bytes(Path.Combine(gameFolder, ModeFolder), "*", notes);

        var names = inSave.Concat(events).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var pairs = new List<FlagPair>();

        foreach (string name in names)
        {
            var assets = new List<string>();

            if (events.Contains(name, StringComparer.Ordinal)) assets.Add("BP_" + name);

            for (int index = 0; index < eventBytes.Length; index++)
            {
                if (events[index] == name) continue;

                if (Holds(eventBytes[index], name)) assets.Add("BP_" + events[index]);
            }

            foreach ((string mode, byte[] bytes) in modeBytes)
            {
                if (Holds(bytes, name)) assets.Add(Path.GetFileNameWithoutExtension(mode));
            }

            bool held = inSave.Contains(name, StringComparer.Ordinal);
            string note = held && assets.Count == 0
                ? "the save holds this flag, and no event asset or game mode names it"
                : !held && assets.Count > 0
                    ? "an event asset names this flag, and the save does not hold it"
                    : string.Empty;

            pairs.Add(new FlagPair(name, held, assets.Distinct(StringComparer.Ordinal).ToArray(), note));
        }

        int orphans = pairs.Count(pair => pair.InSave && pair.Assets.Count == 0);
        int unset = pairs.Count(pair => !pair.InSave);
        string sum = $"The save holds {inSave.Count} flag(s); {events.Length} event asset(s) name one; {orphans} flag(s) are in the save with no asset naming them, and {unset} event flag(s) are named by an asset and not set in the save.";
        watch.Stop();

        return new FlagReport(
            save,
            new FileInfo(save).Length,
            inSave.Count,
            events.Length,
            rows,
            flagFields,
            pairs,
            sum,
            notes,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Whether a package holds this name as a whole name. A name inside a longer one,
    /// like DraculaStone inside DraculaThreeStones, does not count.
    /// </summary>
    private static bool Holds(byte[] file, string name)
    {
        byte[] needle = System.Text.Encoding.UTF8.GetBytes(name);
        ReadOnlySpan<byte> body = file;
        int at = body.IndexOf(needle);

        while (at >= 0)
        {
            bool before = at == 0 || !IsNameByte(body[at - 1]);
            bool after = at + needle.Length >= body.Length || !IsNameByte(body[at + needle.Length]);

            if (before && after) return true;

            body = body[(at + 1)..];
            at = body.IndexOf(needle);
        }

        return false;
    }

    private static bool IsNameByte(byte value) =>
        value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9' or (byte)'_';

    /// <summary>The save the game writes first, under Saved/SaveGames.</summary>
    public static string FindSave(string gameFolder) =>
        Path.Combine(gameFolder, "Saved", "SaveGames", SaveName);

    /// <summary>The room event assets, and their bytes.</summary>
    private static (string[] Names, byte[][] Bytes) EventAssets(string gameFolder, List<string> notes)
    {
        string folder = Path.Combine(gameFolder, EventFolder);

        if (!Directory.Exists(folder))
        {
            notes.Add($"this game has no folder at '{folder}', so no event asset was read.");
            return (Array.Empty<string>(), Array.Empty<byte[]>());
        }

        // BP_RoomEvent is the base class of the events, not an event of its own.
        string[] files = Directory.EnumerateFiles(folder, "*.uasset")
            .Where(file => !string.Equals(Path.GetFileNameWithoutExtension(file), "BP_RoomEvent", StringComparison.Ordinal))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();

        return (
            files.Select(file => Path.GetFileNameWithoutExtension(file)["BP_".Length..]).ToArray(),
            files.Select(System.IO.File.ReadAllBytes).ToArray());
    }

    /// <summary>The bytes of every package in one folder, by path.</summary>
    private static (string Path, byte[] Bytes)[] Bytes(string folder, string pattern, List<string> notes)
    {
        if (!Directory.Exists(folder)) return Array.Empty<(string, byte[])>();

        try
        {
            return Directory.EnumerateFiles(folder, pattern + ".uasset")
                .Select(file => (file, System.IO.File.ReadAllBytes(file)))
                .ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            notes.Add($"'{folder}' could not be read: {error.Message}");
            return Array.Empty<(string, byte[])>();
        }
    }

    /// <summary>The logic table's rows, and how many of them hold a flag field.</summary>
    private static (int Rows, int FlagFields) Logic(string gameFolder, List<string> notes)
    {
        try
        {
            GameTableReport report = GameTables.Read(gameFolder, "DT_LogicParameter");
            int fields = report.Rows.Count(row => row.Fields.Any(field => FlagFields.Contains(field.Name, StringComparer.Ordinal)));

            return (report.Rows.Count, fields);
        }
        catch (Exception error) when (error is TableException or IOException or UnauthorizedAccessException)
        {
            notes.Add($"DT_LogicParameter was not read: {error.Message}");
            return (0, 0);
        }
    }
}
