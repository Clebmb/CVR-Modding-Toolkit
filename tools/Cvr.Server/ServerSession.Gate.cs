using Cvr.Core.Model;
using Cvr.Core.Validation;

namespace Cvr.Server;

/// <summary>
/// The install gate for the game folder that is connected: every phase 63 rule,
/// the layout rules, and a dry run of the pending layout write. It reads, and it
/// installs nothing.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Run the gate on the connected game folder and the open layout.</summary>
    public object Gate()
    {
        string game = RequireGame();
        Project? project;
        string? layoutPath;

        lock (_gate)
        {
            project = Project;
            layoutPath = LayoutPath;
        }

        IReadOnlyList<RoomSize> rooms = project is null
            ? Array.Empty<RoomSize>()
            : project.Rooms
                .Select(room => new RoomSize(room.Name.Text, room.Details?.Width ?? 1, room.Details?.Height ?? 1))
                .ToArray();

        string saveFile = System.IO.Path.Combine(game, "Saved", "SaveGames", "Data0.sav");
        GameFacts facts;

        try
        {
            facts = GameFactsLoader.Load(game, rooms, File.Exists(saveFile) ? saveFile : null, null);
        }
        catch (Cvr.Core.Tables.TableException error)
        {
            throw new SessionException("gate_tables_unreadable", error.Message);
        }
        catch (Cvr.Core.Saves.SaveFormatException error)
        {
            throw new SessionException("gate_save_unreadable", error.Message);
        }

        GateReport report = InstallGate.Check(game, layoutPath, project, facts, _registry, _pool);

        return new
        {
            game,
            layout = layoutPath,
            errors = report.ErrorCount,
            unproven = report.UnprovenCount,
            warnings = report.WarningCount,
            canInstall = report.CanInstall,
            summary = report.Summary,
            note = "Nothing installs while an error stands. The gate reads, writes a temporary copy and reads it back; it never writes in the game folder.",
            findings = report.Findings.Select(finding => new
            {
                code = finding.Code,
                level = finding.LevelName,
                file = finding.File,
                row = finding.Row,
                field = finding.Field,
                room = finding.RoomName,
                message = finding.Message,
            }),
            writes = report.Writes,
            staysUnproven = report.Unproven,
        };
    }
}
