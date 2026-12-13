namespace Cvr.Core.Chests;

using Cvr.Core.Rooms;

/// <summary>A chest reader that is not there, or a chest value it cannot write. The message is shown as it is.</summary>
public sealed class ChestException : Exception
{
    public ChestException(string message) : base(message) { }
}

/// <summary>
/// One chest in one room: the actor, the flag it sets when it opens, which way it
/// faces, and the values this build reads but cannot write.
/// </summary>
/// <param name="Actor">The actor's export name, such as <c>BP_ItemChest_C_1</c>.</param>
/// <param name="EventFlag">The flag the chest sets, such as <c>DAC_000_Item_0</c>.</param>
/// <param name="FacingLeft">True when the chest faces left, when the package holds it.</param>
/// <param name="MimicChance">The raw mimic chance, when this build can read it; empty when not.</param>
/// <param name="MimicReadable">False when the mimic chance is a shape this build does not read.</param>
/// <param name="Sprite">The sprite the chest draws, as the package names it.</param>
public sealed record ChestRow(
    string Actor,
    string EventFlag,
    bool? FacingLeft,
    string MimicChance,
    bool MimicReadable,
    string Sprite);

/// <summary>Every chest of one room, as the package holds it.</summary>
public sealed record ChestReport(
    string Room,
    string Path,
    long Bytes,
    IReadOnlyList<ChestRow> Chests,
    int Milliseconds)
{
    /// <summary>Player starts in the room, counted in the same read so the gate needs one pass.</summary>
    public int PlayerStarts { get; init; }
}

/// <summary>What one written chest copy did.</summary>
public sealed record ChestWriteResult(
    string Room,
    string Actor,
    string Field,
    string Value,
    string Output,
    bool DryRun,
    bool Proved,
    string Summary);

/// <summary>
/// Reads the chests of one room package and sets one value on one chest in a copy.
/// The property writer and the copy-and-read-back check are the room editor's; this
/// is the chest view of them. It never writes in the game folder.
/// </summary>
public static class ChestSheet
{
    /// <summary>The class a chest actor has in a room package.</summary>
    public const string ClassHint = "ItemChest";

    /// <summary>The values this sheet writes. MimicChance is read but not written.</summary>
    public static readonly IReadOnlyList<string> Writable = new[] { "EventFlag", "IsFacingLeft" };

    /// <summary>Read the chests of one room.</summary>
    public static ChestReport Read(string gameFolder, string room)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        return ReadPackage(room, RoomPackage.PathOf(gameFolder, room));
    }

    /// <summary>Read the chests of one package that is already named.</summary>
    public static ChestReport ReadPackage(string room, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        RoomActorReport actors = RoomPackage.Read(room, path);
        var chests = new List<ChestRow>();

        foreach (RoomActor actor in actors.Actors.Where(item => item.Kind.Contains(ClassHint, StringComparison.OrdinalIgnoreCase)))
        {
            chests.Add(Row(room, path, actor.Name));
        }

        watch.Stop();

        return new ChestReport(room, path, actors.Bytes, chests, (int)watch.ElapsedMilliseconds)
        {
            PlayerStarts = actors.Actors.Count(item => item.Kind.Contains("PlayerStart", StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>Read one chest, or say it is not in the room.</summary>
    public static ChestRow Read(string gameFolder, string room, string actor)
    {
        string path = RoomPackage.PathOf(gameFolder, room);

        return Row(room, path, actor);
    }

    /// <summary>
    /// Set one value of one chest in a copy of the room package, read the copy back
    /// and compare it with what was asked. With a dry run the copy is deleted.
    /// </summary>
    public static ChestWriteResult Set(
        string gameFolder,
        string room,
        string actor,
        string field,
        string value,
        string output,
        bool dryRun = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        if (!Writable.Contains(field, StringComparer.Ordinal))
        {
            throw new ChestException(
                $"a chest {field} is not a value this build writes; this build writes {string.Join(" and ", Writable)}. MimicChance is a shape it reads but does not write.");
        }

        string path = RoomPackage.PathOf(gameFolder, room);
        _ = Read(gameFolder, room, actor);
        RoomEditResult result;

        try
        {
            result = RoomEditor.SetProperty(room, path, actor, "actor", field, string.Empty, value, output);
        }
        catch (RoomEditException error)
        {
            throw new ChestException(error.Message);
        }
        catch (FileNotFoundException error)
        {
            throw new ChestException(error.Message);
        }

        try
        {
            ActorPropertyReport copy = ActorProperties.Read(room, result.Output, actor);
            ActorPropertyRow? now = copy.Rows.FirstOrDefault(row => row.Owner == "actor" && string.Equals(row.Name, field, StringComparison.Ordinal));
            string expected = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)
                ? value.ToLowerInvariant()
                : value;

            if (now is null || !string.Equals(now.Value, expected, StringComparison.OrdinalIgnoreCase))
            {
                if (!dryRun) File.Delete(result.Output);
                throw new ChestException($"{room} {actor} {field} read back as '{now?.Value}' instead of '{expected}', so nothing was written");
            }

            string summary = dryRun
                ? $"dry run: {room} {actor} {field} would be {expected}; nothing was written"
                : $"{room} {actor} {field} set to {expected}";

            return new ChestWriteResult(room, actor, field, expected, result.Output, dryRun, true, summary);
        }
        finally
        {
            if (dryRun && File.Exists(result.Output)) File.Delete(result.Output);
        }
    }

    private static ChestRow Row(string room, string path, string actor)
    {
        ActorPropertyReport report;

        try
        {
            report = ActorProperties.Read(room, path, actor);
        }
        catch (RoomEditException error)
        {
            throw new ChestException(error.Message);
        }

        ActorPropertyRow? Find(string name) =>
            report.Rows.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.Ordinal) && row.Owner == "actor");

        string flag = Find("EventFlag")?.Value ?? string.Empty;
        string facing = Find("IsFacingLeft")?.Value ?? string.Empty;
        ActorPropertyRow? mimic = Find("MimicChance");
        string sprite = Find("Sprite")?.Value ?? string.Empty;
        bool mimicReadable = mimic is not null && mimic.Kind is "int" or "float" or "double" or "bool";

        return new ChestRow(
            report.Actor,
            flag,
            facing.Length == 0 ? null : bool.TryParse(facing, out bool left) ? left : null,
            mimic?.Value ?? string.Empty,
            mimicReadable,
            sprite);
    }
}
