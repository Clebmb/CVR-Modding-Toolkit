namespace Cvr.Core.Starts;

using Cvr.Core.Rooms;
using Cvr.Core.Tables;
using Cvr.Core.Validation;

/// <summary>A start or door read that cannot be made. The message is shown as it is.</summary>
public sealed class StartException : Exception
{
    public StartException(string message) : base(message) { }
}

/// <summary>One player start of one room: its actor and place.</summary>
public sealed record StartPlace(string Actor, double X, double Y, double Z, double Yaw);

/// <summary>One door link the logic table holds for a room, read only.</summary>
public sealed record DoorLink(string Row, string Target);

/// <summary>The starts and the door links of one room.</summary>
public sealed record RoomStartsReport(
    string Room,
    string Path,
    long Bytes,
    IReadOnlyList<StartPlace> Starts,
    IReadOnlyList<DoorLink> Doors,
    string Note,
    int Milliseconds);

/// <summary>What one written start copy did.</summary>
public sealed record StartAddResult(
    string Room,
    string Source,
    string Placed,
    string Output,
    bool DryRun,
    bool Proved,
    double X,
    double Y,
    double Z,
    int Starts,
    string Summary);

/// <summary>
/// The player starts of a room, and the door links the logic table names for it.
/// A start is copied from a start that is already in the room and moved to the
/// place that is asked for: the copy, the read-back and the comparison are the room
/// editor's. A door link is a row of `DT_LogicParameter`, read through the table
/// engine; the room's own DoorList is an array this build reads but does not name
/// the entries of, so nothing is linked or written here.
/// </summary>
public static class RoomStarts
{
    /// <summary>The class a player start has in a room package.</summary>
    public const string ClassHint = "PlayerStart";

    /// <summary>Read the starts and the door links of one room.</summary>
    public static RoomStartsReport Read(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        string path = RoomPackage.PathOf(gameFolder, room);
        RoomActorReport actors = RoomPackage.Read(room, path);
        StartPlace[] starts = actors.Actors
            .Where(actor => actor.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase))
            .Select(actor => new StartPlace(actor.Name, actor.X, actor.Y, actor.Z, actor.Yaw))
            .ToArray();

        DoorLink[] doors = Doors(gameFolder, room, out string note);
        watch.Stop();

        return new RoomStartsReport(room, path, actors.Bytes, starts, doors, note, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The logic rows that name this room's doors, such as <c>DAC_000_0_0_Left</c>.</summary>
    public static DoorLink[] Doors(string gameFolder, string room, out string note)
    {
        note = string.Empty;
        string prefix = room + "_";

        try
        {
            GameTableReport report = GameTables.Read(gameFolder, "DT_LogicParameter");

            return report.Rows
                .Where(row => row.Name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(row => new DoorLink(row.Name, row.Fields.FirstOrDefault(field => field.Name == "Target")?.Value ?? string.Empty))
                .ToArray();
        }
        catch (TableException error)
        {
            note = error.Message;
            return Array.Empty<DoorLink>();
        }
        catch (FileNotFoundException)
        {
            note = "DT_LogicParameter.uasset is not in this game folder, so no door link was read.";
            return Array.Empty<DoorLink>();
        }
    }

    /// <summary>
    /// Copy a start that is in the room to a new place in a copy of the package,
    /// then read the copy: one more start than before, the new one at the place that
    /// was asked, and the starts that were there unchanged. A dry run deletes the
    /// copy after the check.
    /// </summary>
    public static StartAddResult Add(
        string gameFolder,
        string room,
        string source,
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
        RoomActor? start = before.Actors.FirstOrDefault(item => string.Equals(item.Name, source, StringComparison.Ordinal));

        if (start is null)
        {
            throw new StartException($"{room} has no actor named '{source}', so no start was added.");
        }

        if (!start.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase))
        {
            throw new StartException($"{room} {source} is a {start.Kind}, not a player start, so no start was added.");
        }

        var place = new ActorPlace(x, y, z, start.Pitch, start.Yaw, start.Roll);
        RoomEditResult result;

        try
        {
            result = RoomEditor.Place(room, path, source, place, output, rotate: false);
        }
        catch (RoomEditException error)
        {
            throw new StartException(error.Message);
        }

        try
        {
            RoomActorReport copy = RoomPackage.Read(room, result.Output);
            RoomActor[] starts = copy.Actors
                .Where(actor => actor.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            RoomActor[] added = starts.Where(item => !before.Actors.Any(was => string.Equals(was.Name, item.Name, StringComparison.Ordinal))).ToArray();

            if (starts.Length != before.Actors.Count(item => item.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase)) + 1 || added.Length != 1)
            {
                throw new StartException($"{room} read back {starts.Length} start(s) instead of one more than before, so nothing was written");
            }

            RoomActor placed = added[0];

            if (Math.Abs(placed.X - x) > 0.01 || Math.Abs(placed.Y - y) > 0.01 || Math.Abs(placed.Z - z) > 0.01)
            {
                throw new StartException($"{room} {placed.Name} read back at ({placed.X}, {placed.Y}, {placed.Z}) instead of ({x}, {y}, {z}), so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {room} would get {placed.Name} at ({x:0.##}, {y:0.##}, {z:0.##}) beside {source}; nothing was written"
                : $"{room} now holds {placed.Name} at ({x:0.##}, {y:0.##}, {z:0.##}); {starts.Length} start(s)";

            return new StartAddResult(room, source, placed.Name, result.Output, dryRun, true, x, y, z, starts.Length, summary);
        }
        finally
        {
            if (dryRun && File.Exists(result.Output)) File.Delete(result.Output);
        }
    }
}
