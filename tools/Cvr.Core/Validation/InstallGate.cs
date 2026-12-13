using Cvr.Core.Authoring;
using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;

namespace Cvr.Core.Validation;

/// <summary>One write the gate dry-ran, and whether reading it back proved it.</summary>
/// <param name="Kind">What would be written, such as <c>layout</c>.</param>
/// <param name="Target">The file the write would replace.</param>
/// <param name="What">What the write would do, in words.</param>
/// <param name="Proven">True when the copy was written, read back and checked.</param>
/// <param name="Note">What the read-back showed, or why the write stayed unproven.</param>
public sealed record GateWrite(string Kind, string Target, string What, bool Proven, string Note);

/// <summary>The gate's answer for one game folder.</summary>
/// <param name="Findings">Every rule finding: errors, unproven and warnings.</param>
/// <param name="Writes">Every pending write the gate dry-ran.</param>
/// <param name="Unproven">The sentences for what stayed unproven, rules and writes together.</param>
/// <param name="CanInstall">True only when no error stands and every pending write was proven.</param>
public sealed record GateReport(
    string Game,
    string? Layout,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<GateWrite> Writes,
    IReadOnlyList<string> Unproven,
    bool CanInstall,
    string Summary)
{
    public int ErrorCount => Findings.Count(finding => finding.IsError);

    public int WarningCount => Findings.Count(finding => finding.Level == FindingLevel.Warning);

    public int UnprovenCount => Findings.Count(finding => finding.IsUnproven);

    public bool RoundTrips => Writes.All(write => write.Proven);
}

/// <summary>
/// The install gate: nothing installs while an error stands. It reads the game's
/// own tables, the save and the PNGs a mod adds, checks a layout's rooms against the
/// room sheet, and dry-runs every pending write to a temporary file. Nothing is
/// installed and nothing in the game folder is opened for writing.
/// </summary>
public static class InstallGate
{
    /// <summary>Run every rule and every dry run for one game folder.</summary>
    /// <param name="game">The game folder, read only.</param>
    /// <param name="layoutPath">The layout the pending edit came from, or null.</param>
    /// <param name="project">The edited project, or null when nothing is pending.</param>
    /// <param name="facts">What the rules read.</param>
    /// <param name="registry">Area codes, for the room name grammar.</param>
    /// <param name="pool">Base map, for room sizes and doors.</param>
    public static GateReport Check(
        string game,
        string? layoutPath,
        Project? project,
        GameFacts facts,
        AreaRegistry registry,
        RoomPool pool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(game);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(pool);

        var findings = new List<Finding>(GameValidator.Validate(facts).Findings);
        var writes = new List<GateWrite>();

        if (project is not null)
        {
            findings.AddRange(LayoutValidator.Validate(ValidationInput.FromProject(project), registry, pool).Findings);

            if (!string.IsNullOrWhiteSpace(layoutPath))
            {
                Project? before = ReadAgainst(layoutPath!, registry, pool);

                if (before is null)
                {
                    writes.Add(new GateWrite("layout", System.IO.Path.GetFullPath(layoutPath!), $"{project.RoomCount} room(s)", false,
                        "the layout the edit came from could not be read, so the pending write is unproven."));
                }
                else if (LayoutDiff.Compare(before, project).Total > 0)
                {
                    writes.Add(DryRunLayout(layoutPath!, project, registry, findings));
                }
            }
        }

        var unproven = findings
            .Where(finding => finding.IsUnproven)
            .Select(finding => finding.Message)
            .Concat(writes.Where(write => !write.Proven).Select(write => write.Note))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        int errors = findings.Count(finding => finding.IsError);
        bool proven = writes.All(write => write.Proven);
        bool canInstall = errors == 0 && proven;

        string summary = canInstall
            ? errors == 0 && unproven.Length == 0
                ? $"nothing to report: every rule passed and no write is pending."
                : $"no error stands; {unproven.Length} thing(s) stay unproven, so this build does not call the result clean."
            : errors > 0
                ? $"{errors} error(s) stand; nothing may install."
                : "a pending write could not be proved, so nothing may install.";

        return new GateReport(game, layoutPath, findings, writes, unproven, canInstall, summary);
    }

    /// <summary>The project a layout file holds, or null when it cannot be read.</summary>
    private static Project? ReadAgainst(string path, AreaRegistry registry, RoomPool pool)
    {
        try
        {
            if (string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            {
                return ProjectJson.Read(path, registry);
            }

            return ProjectConverter.FromLayout(CvrLayoutReader.Read(path), registry, pool).Project;
        }
        catch (Exception error) when (error is LayoutFormatException or ProjectFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Write the edited project to a temporary file, read it back and validate that copy.</summary>
    private static GateWrite DryRunLayout(string layoutPath, Project project, AreaRegistry registry, List<Finding> findings)
    {
        string target = System.IO.Path.GetFullPath(layoutPath);
        string folder = System.IO.Path.GetTempPath();
        string temp = System.IO.Path.Combine(folder, "." + System.IO.Path.GetFileName(target) + ".gate-" + Guid.NewGuid().ToString("n")[..8] + ".cvr");

        try
        {
            CvrLayoutWriter.Write(ProjectConverter.ToLayout(project), temp);

            Layout written = CvrLayoutReader.Read(temp);
            string sha = FileBackup.HashBytes(File.ReadAllBytes(temp));
            bool roomsMatch = written.RoomCount == project.RoomCount;
            bool places = roomsMatch && project.Rooms.All(room =>
                written.Rooms.Any(read =>
                    string.Equals(read.Name, room.Name.Text, StringComparison.Ordinal)
                    && read.X == room.X
                    && read.Z == room.Z));

            findings.AddRange(LayoutValidator.Validate(ValidationInput.FromLayout(written, null), registry).Findings);

            if (!roomsMatch || !places)
            {
                return new GateWrite("layout", target, $"{project.RoomCount} room(s)",
                    false,
                    $"the dry run wrote {written.RoomCount} room(s) and read them back, but they are not the {project.RoomCount} room(s) asked for.");
            }

            return new GateWrite("layout", target, $"{project.RoomCount} room(s), {written.ByteLength} bytes",
                true,
                $"a copy was written to a temporary file and read back: {written.RoomCount} rooms, sha256 {sha[..12]}, every place the same.");
        }
        catch (Exception error) when (error is LayoutWriteException or LayoutFormatException or IOException or UnauthorizedAccessException)
        {
            return new GateWrite("layout", target, $"{project.RoomCount} room(s)", false, $"the dry run could not write or read a copy: {error.Message}");
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
