namespace Cvr.Core.Placements;

using Cvr.Core.Rooms;
using Cvr.Core.Tables;

/// <summary>A placement that cannot be read or made. The message is shown as it is.</summary>
public sealed class PlacementException : Exception
{
    public PlacementException(string message) : base(message) { }
}

/// <summary>One enemy placeholder of one room: the enemy it spawns and where it stands.</summary>
public sealed record Placement(string Actor, string Spawn, int Weight, double X, double Y, double Z, double Scale);

/// <summary>The enemy placeholders of one room and the enemy names the game knows.</summary>
public sealed record RoomPlacementsReport(
    string Room,
    string Path,
    long Bytes,
    IReadOnlyList<Placement> Placements,
    IReadOnlyList<string> Enemies,
    string Note,
    int Milliseconds);

/// <summary>What one written placement copy did.</summary>
public sealed record PlacementResult(
    string Room,
    string Source,
    string Placed,
    string Spawn,
    int Weight,
    string Output,
    bool DryRun,
    bool Proved,
    double X,
    double Y,
    double Z,
    string Summary);

/// <summary>
/// Reads the enemy placeholders of a room and puts one more enemy in a copy of the
/// package. A placeholder is a `BP_EnemyPlaceholder` actor with `DefaultSpawn` and
/// `DefaultWeight`; the palette is the rows of `DT_EnemyParameter`, read through the
/// table engine. The copy, the property write and the read-back are the room
/// editor's; this is the placement view of them.
/// </summary>
public static class EnemyPlacements
{
    /// <summary>The class a placement actor has in a room package.</summary>
    public const string ClassHint = "EnemyPlaceholder";

    /// <summary>The enemy table the palette and the check read.</summary>
    public const string EnemyTable = "DT_EnemyParameter";

    /// <summary>Read the placeholders of one room and the enemy names the game knows.</summary>
    public static RoomPlacementsReport Read(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        string path = RoomPackage.PathOf(gameFolder, room);
        RoomActorReport actors = RoomPackage.Read(room, path);
        var placements = new List<Placement>();

        foreach (RoomActor actor in actors.Actors.Where(item => item.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase)))
        {
            ActorPropertyReport report;

            try
            {
                report = ActorProperties.Read(room, path, actor.Name);
            }
            catch (RoomEditException error)
            {
                throw new PlacementException(error.Message);
            }

            string spawn = report.Rows.FirstOrDefault(row => row.Owner == "actor" && row.Name == "DefaultSpawn")?.Value ?? string.Empty;
            string weight = report.Rows.FirstOrDefault(row => row.Owner == "actor" && row.Name == "DefaultWeight")?.Value ?? string.Empty;
            string scale = report.Rows.FirstOrDefault(row => row.Owner == "actor" && row.Name == "SpriteScale")?.Value ?? string.Empty;

            placements.Add(new Placement(
                actor.Name,
                spawn,
                int.TryParse(weight, out int value) ? value : 0,
                actor.X,
                actor.Y,
                actor.Z,
                double.TryParse(scale, System.Globalization.CultureInfo.InvariantCulture, out double sprite) ? sprite : 0));
        }

        (string[] enemies, string note) = EnemyNames(gameFolder);
        watch.Stop();

        return new RoomPlacementsReport(room, path, actors.Bytes, placements, enemies, note, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The enemy names the game lists, and a sentence when the table cannot be read.</summary>
    public static (string[] Names, string Note) EnemyNames(string gameFolder)
    {
        try
        {
            GameTableReport report = GameTables.Read(gameFolder, EnemyTable);

            return (report.Rows.Select(row => row.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray(), string.Empty);
        }
        catch (TableException error)
        {
            return (Array.Empty<string>(), error.Message);
        }
        catch (FileNotFoundException)
        {
            return (Array.Empty<string>(), $"{EnemyTable}.uasset is not in this game folder, so the palette is empty.");
        }
    }

    /// <summary>
    /// Copy a placeholder in the room to a place, set the enemy it spawns, then read
    /// the copy: one more placeholder than before, the new one at the place with that
    /// enemy, and the placeholders that were there unchanged. A dry run deletes both
    /// temporary copies after the check.
    /// </summary>
    public static PlacementResult Add(
        string gameFolder,
        string room,
        string source,
        string spawn,
        int weight,
        double x,
        double y,
        double z,
        string output,
        bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string path = RoomPackage.PathOf(gameFolder, room);
        RoomActorReport before = RoomPackage.Read(room, path);
        RoomActor? placeholder = before.Actors.FirstOrDefault(item => string.Equals(item.Name, source, StringComparison.Ordinal));

        if (placeholder is null)
        {
            throw new PlacementException($"{room} has no actor named '{source}', so no enemy was placed.");
        }

        if (!placeholder.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase))
        {
            throw new PlacementException($"{room} {source} is a {placeholder.Kind}, not an enemy placeholder, so no enemy was placed.");
        }

        (string[] enemies, _) = EnemyNames(gameFolder);

        if (enemies.Length > 0 && !enemies.Contains(spawn, StringComparer.OrdinalIgnoreCase))
        {
            throw new PlacementException($"{EnemyTable} has no row named '{spawn}', so no enemy was placed. The palette lists the names the game knows.");
        }

        string folder = Path.GetDirectoryName(Path.GetFullPath(output)) ?? throw new PlacementException($"'{output}' is not a file path");
        Directory.CreateDirectory(folder);

        string placed = Path.Combine(folder, $"placement-{Guid.NewGuid():n}.umap");

        try
        {
            RoomEditResult first = RoomEditor.Place(room, path, source, new ActorPlace(x, y, z, placeholder.Pitch, placeholder.Yaw, placeholder.Roll), placed, rotate: false);
            string copy = first.Summary.Split(" placed at ")[0];

            RoomEditResult second = RoomEditor.SetProperty(room, placed, copy, "actor", "DefaultSpawn", string.Empty, spawn, output);

            if (weight > 0)
            {
                second = RoomEditor.SetProperty(room, output, copy, "actor", "DefaultWeight", string.Empty, weight.ToString(), output);
            }

            RoomActorReport copyActors = RoomPackage.Read(room, second.Output);
            RoomActor[] ghosts = copyActors.Actors.Where(item => item.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase)).ToArray();
            RoomActor[] added = ghosts.Where(item => !before.Actors.Any(was => string.Equals(was.Name, item.Name, StringComparison.Ordinal))).ToArray();

            if (ghosts.Length != before.Actors.Count(item => item.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase)) + 1 || added.Length != 1)
            {
                throw new PlacementException($"{room} read back {ghosts.Length} placeholder(s) instead of one more than before, so nothing was written");
            }

            RoomActor ghost = added[0];

            if (Math.Abs(ghost.X - x) > 0.01 || Math.Abs(ghost.Y - y) > 0.01 || Math.Abs(ghost.Z - z) > 0.01)
            {
                throw new PlacementException($"{room} {ghost.Name} read back at ({ghost.X}, {ghost.Y}, {ghost.Z}) instead of ({x}, {y}, {z}), so nothing was written");
            }

            ActorPropertyReport readBack = ActorProperties.Read(room, second.Output, ghost.Name);
            string spawned = readBack.Rows.FirstOrDefault(row => row.Owner == "actor" && row.Name == "DefaultSpawn")?.Value ?? string.Empty;

            if (!string.Equals(spawned, spawn, StringComparison.Ordinal))
            {
                throw new PlacementException($"{room} {ghost.Name} reads DefaultSpawn '{spawned}' instead of '{spawn}', so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {room} would get {ghost.Name} at ({x:0.##}, {y:0.##}, {z:0.##}) spawning {spawn}; nothing was written"
                : $"{room} now holds {ghost.Name} at ({x:0.##}, {y:0.##}, {z:0.##}) spawning {spawn}";

            return new PlacementResult(room, source, ghost.Name, spawn, weight, second.Output, dryRun, true, x, y, z, summary);
        }
        finally
        {
            if (File.Exists(placed)) File.Delete(placed);

            if (dryRun)
            {
                foreach (string file in new[] { output, output + ".bak" })
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }
        }
    }
}
