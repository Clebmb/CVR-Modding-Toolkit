using Cvr.Core.Saves;

namespace Cvr.Server;

/// <summary>
/// The game's save files, read only. This is phase 55 of the roadmap: the GVAS
/// reader lists what a save holds, and nothing on this page writes to a save.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The two save files this phase names, in the order the game writes them.</summary>
    private static readonly string[] KnownSaves = { "Data0.sav", "System.sav" };

    /// <summary>The plain sentence the panel shows over every save.</summary>
    public const string SaveReadOnlyNote =
        "Read only. This page reads the save and nothing else: there is no write, no copy and no .bak here, because a save is the one file where a mistake costs a run.";

    /// <summary>Every save file in the game's Saved/SaveGames folder, with what its header says.</summary>
    public object Saves()
    {
        string game = RequireGame();
        string folder = System.IO.Path.Combine(game, "Saved", "SaveGames");

        if (!Directory.Exists(folder))
        {
            throw new SessionException("saves_missing", $"the game folder has no Saved/SaveGames folder: {folder}", 404);
        }

        string[] names = Directory.GetFiles(folder, "*.sav")
            .Select(System.IO.Path.GetFileName)
            .Where(name => name is not null)
            .Select(name => name!)
            .OrderBy(name => Array.IndexOf(KnownSaves, name) is int at && at >= 0 ? at : KnownSaves.Length)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var files = names.Select(name => Summary(folder, name)).ToArray();

        return new
        {
            game,
            folder,
            count = files.Length,
            files,
            note = SaveReadOnlyNote,
            summary = files.Length == 0
                ? "No .sav file in Saved/SaveGames."
                : $"{files.Length} save file(s) in Saved/SaveGames, read only.",
        };
    }

    /// <summary>One save file, every property it holds, and whether it reads back to its own bytes.</summary>
    public object SaveFileReport(string? name)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(name) || System.IO.Path.GetFileName(name) != name || !name.EndsWith(".sav", StringComparison.OrdinalIgnoreCase))
        {
            throw new SessionException("save_name_missing", "name a save file in Saved/SaveGames, such as Data0.sav.", 400);
        }

        string folder = System.IO.Path.Combine(game, "Saved", "SaveGames");
        string path = System.IO.Path.Combine(folder, name);

        if (!File.Exists(path))
        {
            throw new SessionException("save_missing", $"no save file at {path}", 404);
        }

        SaveFile save;

        try
        {
            save = Gvas.Read(path);
        }
        catch (SaveFormatException error)
        {
            throw new SessionException("save_unreadable", error.Message);
        }

        bool same = Gvas.Write(save).AsSpan().SequenceEqual(File.ReadAllBytes(path));

        return new
        {
            name,
            path,
            bytes = save.Bytes,
            saveClass = save.Header.ClassName,
            engine = save.Header.Engine,
            branch = save.Header.Branch,
            packages = $"{save.Header.PackageUe4}/{save.Header.PackageUe5}",
            saveVersion = save.Header.SaveVersion,
            customVersions = save.Header.CustomVersions.Count,
            terminator = save.Terminator,
            properties = save.Properties.Select(property => new
            {
                property.Name,
                property.Type,
                property.Size,
                property.Detail,
                property.Value,
                property.Understood,
                property.Entries,
                property.Offset,
            }),
            notRead = save.NotRead.Select(property => new { property.Name, property.Type, property.Size }).ToArray(),
            roundTrips = same,
            readOnly = SaveReadOnlyNote,
        };
    }

    /// <summary>The short card in the rail: header facts, counts, and the one sentence when it cannot be read.</summary>
    private static object Summary(string folder, string name)
    {
        string path = System.IO.Path.Combine(folder, name);

        try
        {
            SaveFile save = Gvas.Read(path);
            bool same = Gvas.Write(save).AsSpan().SequenceEqual(File.ReadAllBytes(path));

            return new
            {
                name,
                path,
                bytes = save.Bytes,
                saveClass = save.Header.ClassName,
                engine = save.Header.Engine,
                properties = save.Properties.Count,
                notRead = save.NotRead.Count,
                roundTrips = same,
                message = (string?)null,
            };
        }
        catch (SaveFormatException error)
        {
            return new
            {
                name,
                path,
                bytes = new FileInfo(path).Length,
                saveClass = (string?)null,
                engine = (string?)null,
                properties = 0,
                notRead = 0,
                roundTrips = false,
                message = error.Message,
            };
        }
    }
}
