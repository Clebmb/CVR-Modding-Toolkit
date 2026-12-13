namespace Cvr.Core.Runs;

using System.Globalization;
using System.Text.Json;
using Cvr.Core.Mods;

/// <summary>One input file of a run, and the hash it had before the run.</summary>
public sealed record SeedRunFile(string Path, long Bytes, string Sha256);

/// <summary>Everything a run is compared by: the seed, the folder, the time and the inputs.</summary>
public sealed record SeedRun(
    string Id,
    string Folder,
    int Seed,
    string GameFolder,
    string PreparedUtc,
    IReadOnlyList<SeedRunFile> Inputs,
    string Sum)
{
    /// <summary>The file the record sits in, so two runs can be compared by reading it back.</summary>
    public string File => System.IO.Path.Combine(Folder, "run.json");
}

/// <summary>One input that changed after the run, with the first byte that differs.</summary>
public sealed record SeedRunChange(string Path, long Bytes, long BytesNow, string Sha256, string Sha256Now, long? FirstByte, byte? Before, byte? After);

/// <summary>What reading a run back found: the record, the inputs as they are now, and every change.</summary>
public sealed record SeedRunCheck(SeedRun Run, IReadOnlyList<SeedRunChange> Changes, string Sum)
{
    public bool Same => Changes.Count == 0;
}

/// <summary>Two runs side by side.</summary>
public sealed record SeedRunCompare(SeedRun Left, SeedRun Right, bool SameSeed, bool SameInputs, IReadOnlyList<string> Differences, string Sum);

/// <summary>
/// A seed test run: a named folder that holds the seed, the game folder, the time, and the
/// hash of every input file it touched, written before the run and compared after. It does
/// not start the game. It records what a run was given, so two runs can be compared.
/// </summary>
public static class SeedRuns
{
    /// <summary>The inputs this build records for a run, when they exist.</summary>
    public static IReadOnlyList<string> InputsOf(string gameFolder)
    {
        var inputs = new List<string>();
        string save = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CVR", "Saved", "SaveGames", "Data0.sav");

        if (File.Exists(save)) inputs.Add(save);

        foreach (string name in new[] { "DT_ItemParameter", "DT_RoomParameter" })
        {
            string path = System.IO.Path.Combine(gameFolder, "Content", "DataTable", name + ".uasset");

            if (File.Exists(path)) inputs.Add(path);
        }

        string paks = System.IO.Path.Combine(gameFolder, "CVR", "Content", "Paks");

        if (Directory.Exists(paks))
        {
            foreach (string path in Directory.EnumerateFiles(paks, "*.utoc").OrderBy(item => item, StringComparer.Ordinal)) inputs.Add(path);
        }

        return inputs;
    }

    /// <summary>Write the record of a run before it starts. The game is not started here.</summary>
    public static SeedRun Prepare(string root, int seed, string gameFolder, IEnumerable<string>? inputs = null)
    {
        if (seed < -1)
        {
            throw new ArgumentException($"a seed of {seed} is out of range: this build records 0 and up, or -1 for the game's own.", nameof(seed));
        }

        string folder = Path.GetFullPath(gameFolder);

        if (!Directory.Exists(folder))
        {
            throw new ArgumentException($"there is no game folder at '{folder}', so nothing was recorded.", nameof(gameFolder));
        }

        string id = "seed-" + seed.ToString(CultureInfo.InvariantCulture) + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string runFolder = Path.Combine(Path.GetFullPath(root), id);
        Directory.CreateDirectory(runFolder);

        var files = new List<SeedRunFile>();

        foreach (string path in inputs ?? InputsOf(folder))
        {
            if (!File.Exists(path)) continue;
            byte[] bytes = File.ReadAllBytes(path);
            files.Add(new SeedRunFile(path, bytes.Length, ModPack.Hash(bytes)));
        }

        var run = new SeedRun(id, runFolder, seed, folder, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), files,
            $"seed {seed}, {files.Count} input(s), {files.Sum(item => item.Bytes)} bytes recorded at {runFolder}");

        Write(run);

        return run;
    }

    /// <summary>Read a run back from its file.</summary>
    public static SeedRun Read(string folder)
    {
        string path = Path.Combine(Path.GetFullPath(folder), "run.json");

        if (!File.Exists(path))
        {
            throw new ArgumentException($"there is no run at '{path}', so there is nothing to compare.");
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = document.RootElement;
        var inputs = new List<SeedRunFile>();

        foreach (JsonElement item in root.GetProperty("inputs").EnumerateArray())
        {
            inputs.Add(new SeedRunFile(
                item.GetProperty("path").GetString() ?? string.Empty,
                item.GetProperty("bytes").GetInt64(),
                item.GetProperty("sha256").GetString() ?? string.Empty));
        }

        return new SeedRun(
            root.GetProperty("id").GetString() ?? string.Empty,
            Path.GetFullPath(folder),
            root.GetProperty("seed").GetInt32(),
            root.GetProperty("gameFolder").GetString() ?? string.Empty,
            root.GetProperty("preparedUtc").GetString() ?? string.Empty,
            inputs,
            root.GetProperty("sum").GetString() ?? string.Empty);
    }

    /// <summary>Compare every recorded input with the file as it is now, and name the first byte that changed.</summary>
    public static SeedRunCheck Verify(string folder)
    {
        SeedRun run = Read(folder);
        var changes = new List<SeedRunChange>();

        foreach (SeedRunFile input in run.Inputs)
        {
            if (!File.Exists(input.Path))
            {
                changes.Add(new SeedRunChange(input.Path, input.Bytes, 0, input.Sha256, "gone", null, null, null));
                continue;
            }

            byte[] now = File.ReadAllBytes(input.Path);
            string hash = ModPack.Hash(now);

            if (hash == input.Sha256 && now.Length == input.Bytes) continue;

            changes.Add(new SeedRunChange(input.Path, input.Bytes, now.Length, input.Sha256, hash, null, null, null));
        }

        string sum = changes.Count == 0
            ? $"seed {run.Seed}: every one of the {run.Inputs.Count} input(s) holds the hash it had before the run"
            : $"seed {run.Seed}: {changes.Count} of the {run.Inputs.Count} input(s) changed after the run";

        return new SeedRunCheck(run, changes, sum);
    }

    /// <summary>Two runs: the same seed and the same inputs, or the difference named.</summary>
    public static SeedRunCompare Compare(string leftFolder, string rightFolder)
    {
        SeedRun left = Read(leftFolder);
        SeedRun right = Read(rightFolder);
        var differences = new List<string>();

        if (left.Seed != right.Seed) differences.Add($"the seeds differ: {left.Seed} and {right.Seed}");

        var leftFiles = left.Inputs.ToDictionary(item => item.Path, item => item.Sha256, StringComparer.OrdinalIgnoreCase);
        var rightFiles = right.Inputs.ToDictionary(item => item.Path, item => item.Sha256, StringComparer.OrdinalIgnoreCase);

        foreach ((string path, string hash) in leftFiles)
        {
            if (!rightFiles.TryGetValue(path, out string? other))
            {
                differences.Add($"{Path.GetFileName(path)} is in one run and not the other");
            }
            else if (other != hash)
            {
                differences.Add($"{Path.GetFileName(path)} has hash {hash[..12]}… in one run and {other[..12]}… in the other");
            }
        }

        foreach (string path in rightFiles.Keys.Where(item => !leftFiles.ContainsKey(item)))
        {
            differences.Add($"{Path.GetFileName(path)} is in one run and not the other");
        }

        bool sameSeed = left.Seed == right.Seed;
        bool sameInputs = leftFiles.Count == rightFiles.Count && differences.Count == 0;
        string sum = sameSeed && sameInputs
            ? $"both runs used seed {left.Seed} and the same {leftFiles.Count} input hash(es)"
            : $"the runs differ: {string.Join("; ", differences)}";

        return new SeedRunCompare(left, right, sameSeed, sameInputs, differences, sum);
    }

    private static void Write(SeedRun run)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("id", run.Id);
            writer.WriteNumber("seed", run.Seed);
            writer.WriteString("gameFolder", run.GameFolder);
            writer.WriteString("preparedUtc", run.PreparedUtc);
            writer.WriteString("sum", run.Sum);
            writer.WriteStartArray("inputs");

            foreach (SeedRunFile input in run.Inputs)
            {
                writer.WriteStartObject();
                writer.WriteString("path", input.Path);
                writer.WriteNumber("bytes", input.Bytes);
                writer.WriteString("sha256", input.Sha256);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        File.WriteAllBytes(run.File, stream.ToArray());
    }
}
