using System.ComponentModel;
using System.Text.Json;
using Cvr.Core.Deploy;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// The pak tools: one lists the packs this build wrote, one installs a pack into the game's
/// Paks folder, and one removes it again. The install and the remove need a game folder and
/// <c>confirm true</c>, and both write an audit line; the list only reads.
/// </summary>
[McpServerToolType]
public static class PakTools
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerTool(Name = "pak_list", ReadOnly = true, Idempotent = true)]
    [Description("List the packs this toolkit wrote into the game's Content/Paks folder, with size, date and hash, and the one command that puts a removed pack back. It names only its own files.")]
    public static string PakListTool(
        [Description("The game folder that holds Content/Paks. Default: CVR_GAME.")] string? game = null)
    {
        string folder = Game(game);

        InstalledPaksReport report;

        try
        {
            report = InstalledPaks.List(folder);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            throw new McpException($"the list did not complete: {error.Message}");
        }

        return Text(new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            files = report.Files,
            count = report.Packs.Count,
            bytes = report.Bytes,
            undo = InstalledPaks.Undo(report.GameFolder),
            summary = report.Summary(),
            packs = report.Packs.Select(pack => new
            {
                name = pack.Name,
                path = pack.Path,
                bytes = pack.Bytes,
                modified = pack.ModifiedUtc,
                sha256 = pack.Sha256,
                readable = pack.Readable,
                version = pack.Version,
                entries = pack.Entries,
                mount = pack.MountPoint,
                summary = pack.Summary(),
            }),
        });
    }

    [McpServerTool(Name = "pak_install", ReadOnly = false, Idempotent = true)]
    [Description("Install a .pak into the game's Content/Paks folder under a name that mounts after the game's own, then read it back. It never writes over a file of the game's own, and it needs confirm true.")]
    public static string PakInstallTool(
        [Description("The .pak to install.")] string path,
        [Description("The game folder that holds Content/Paks. Default: CVR_GAME.")] string? game = null,
        [Description("Write into the game folder. False changes nothing and names the file it would write.")] bool confirm = false)
    {
        string folder = Game(game);
        string pak = System.IO.Path.GetFullPath(path);
        string target = System.IO.Path.Combine(folder, "Content", "Paks", PakInstall.TargetName(pak));

        if (!confirm)
        {
            throw new McpException(
                $"pak_install would write '{target}' and read it back, and nothing was written. Call it again with confirm true when the change is the one you want.");
        }

        PakInstallReport report;

        try
        {
            report = PakInstall.Install(pak, folder);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            throw new McpException($"the install did not complete: {error.Message}");
        }

        WriteGuard.Record("pak_install", report.Path, report.Bytes, report.Sha256);

        return Text(new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            file = report.Name,
            path = report.Path,
            version = report.Version,
            mount = report.MountPoint,
            bytes = report.Bytes,
            sha256 = report.Sha256,
            entries = report.Entries.Select(entry => new { path = entry.Path, bytes = entry.Bytes }),
            summary = report.Summary(),
        });
    }

    [McpServerTool(Name = "pak_remove", ReadOnly = false, Idempotent = true)]
    [Description("Remove one pack this toolkit wrote from the game's Content/Paks folder, by file name. It refuses a name it did not write, so a file of the game's own is never touched.")]
    public static string PakRemoveTool(
        [Description("The pack's file name in Content/Paks, for example ZZZ_toolkit_cvr_text_P.pak.")] string name,
        [Description("The game folder that holds Content/Paks. Default: CVR_GAME.")] string? game = null,
        [Description("Remove the file. False changes nothing and names the file.")] bool confirm = false)
    {
        string folder = Game(game);

        if (!confirm)
        {
            throw new McpException($"pak_remove would remove '{name}' from '{folder}', and nothing was removed. Call it again with confirm true when it should go.");
        }

        PakUndoReport report;

        try
        {
            report = PakInstall.Undo(folder, name);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            throw new McpException($"the remove did not complete: {error.Message}");
        }

        WriteGuard.Record("pak_remove", report.Path, 0, string.Empty);

        return Text(new
        {
            game = report.GameFolder,
            paks = report.PaksFolder,
            file = report.Name,
            path = report.Path,
            bytes = report.Bytes,
            filesBefore = report.FilesBefore,
            filesAfter = report.FilesAfter,
            summary = report.Summary(),
        });
    }

    private static string Game(string? game)
    {
        string? folder = game ?? Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new McpException("this tool needs a game folder: pass game, or set CVR_GAME to the folder that holds Content/Paks.");
        }

        return System.IO.Path.GetFullPath(folder);
    }

    private static string Text(object value) => JsonSerializer.Serialize(value, Json);
}
