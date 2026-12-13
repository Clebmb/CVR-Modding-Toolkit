namespace Cvr.Core.Validation;

/// <summary>How bad a finding is.</summary>
public enum FindingLevel
{
    /// <summary>The game would break or lose a room.</summary>
    Error,

    /// <summary>Odd, but the layout still loads.</summary>
    Warning,

    /// <summary>
    /// The rule could not tell: the data it needs is not read, or the value it
    /// would check was skipped. This is not a pass, and it blocks a claim of clean.
    /// </summary>
    Unproven,
}

/// <summary>Stable finding codes. Scripts and tests match on these, not on message text.</summary>
public static class FindingCodes
{
    public const string NameInvalid = "NAME_INVALID";
    public const string DuplicateName = "DUPLICATE_NAME";
    public const string DuplicateCell = "DUPLICATE_CELL";
    public const string RoomOverlap = "ROOM_OVERLAP";
    public const string DoorNoRoom = "DOOR_NO_ROOM";
    public const string TooManyDoors = "TOO_MANY_DOORS";
    public const string StartRoomMissing = "START_ROOM_MISSING";

    public const string AreaReserved = "AREA_RESERVED";
    public const string AreaRoomCount = "AREA_ROOM_COUNT";
    public const string NoBaseData = "NO_BASE_DATA";
    public const string DoorUnmatched = "DOOR_UNMATCHED";
    public const string DoorOutsideRoom = "DOOR_OUTSIDE_ROOM";
    public const string TransitionNeighbours = "TRANSITION_NEIGHBOURS";
    public const string RoomPackageMissing = "ROOM_PACKAGE_MISSING";
    public const string SaveRoomNotNormal = "SAVE_ROOM_NOT_NORMAL";
    public const string EmptyLayout = "EMPTY_LAYOUT";

    // The game's own tables, saves and art: phase 63.
    public const string MusicMissing = "MUSIC_MISSING";
    public const string EnemyClassUnknown = "ENEMY_CLASS_UNKNOWN";
    public const string ItemRowMissing = "ITEM_ROW_MISSING";
    public const string ChestFlagNoLogic = "CHEST_FLAG_NO_LOGIC";
    public const string RoomSizeMismatch = "ROOM_SIZE_MISMATCH";
    public const string RequirementDangling = "REQUIREMENT_DANGLING";
    public const string StringKeyMissing = "STRING_KEY_MISSING";
    public const string LocresDiffers = "LOCRES_DIFFERS";
    public const string TextureNotPowerOfTwo = "TEXTURE_NOT_POWER_OF_TWO";

    /// <summary>A row of one item kind table has no catalogue row (phase 38).</summary>
    public const string ItemKindRowMissing = "ITEM_KIND_ROW_MISSING";

    /// <summary>A chest actor with no event flag (phase 41).</summary>
    public const string MusicLoopInvalid = "MUSIC_LOOP_INVALID";

    public const string SpawnerEnemyUnknown = "SPAWNER_ENEMY_UNKNOWN";

    public const string RoomStartMissing = "ROOM_START_MISSING";

    public const string ChestFlagEmpty = "CHEST_FLAG_EMPTY";

    /// <summary>A container group names a drop that is not in the candle table (phase 42).</summary>
    public const string ContainerDropMissing = "CONTAINER_DROP_MISSING";
}

/// <summary>One thing the validator found.</summary>
/// <param name="Code">Stable code, see <see cref="FindingCodes"/>.</param>
/// <param name="Level">Error or warning.</param>
/// <param name="RoomName">The room the finding is about, as the file spells it. Empty for a whole-layout finding.</param>
/// <param name="Offset">Byte offset of the room record when the layout came from a file, otherwise null.</param>
/// <param name="Message">What is wrong, in words, with the other room named where there is one.</param>
public sealed record Finding(string Code, FindingLevel Level, string RoomName, int? Offset, string Message)
{
    public bool IsError => Level == FindingLevel.Error;

    public bool IsUnproven => Level == FindingLevel.Unproven;

    /// <summary>The level as one word, for a page or a line of text.</summary>
    public string LevelName => Level switch
    {
        FindingLevel.Error => "error",
        FindingLevel.Unproven => "unproven",
        _ => "warning",
    };

    /// <summary>The file the finding is about, when the rule read one.</summary>
    public string File { get; init; } = string.Empty;

    /// <summary>The row of the table the finding is about, when there is one.</summary>
    public string Row { get; init; } = string.Empty;

    /// <summary>The field of the row the finding is about, when there is one.</summary>
    public string Field { get; init; } = string.Empty;

    /// <summary>Where the finding points, for people: <c>offset 1234</c> or nothing.</summary>
    public string Location => Offset is { } offset ? $"offset {offset}" : string.Empty;
}

/// <summary>Everything one validation run found. Nothing here changes a file.</summary>
public sealed class ValidationReport
{
    public ValidationReport(IReadOnlyList<Finding> Findings_)
    {
        Findings = Findings_;
    }

    public IReadOnlyList<Finding> Findings { get; }

    public int ErrorCount => Findings.Count(finding => finding.IsError);

    public int UnprovenCount => Findings.Count(finding => finding.IsUnproven);

    public int WarningCount => Findings.Count - ErrorCount - UnprovenCount;

    /// <summary>Exit code 1 territory: the game would break.</summary>
    public bool HasErrors => ErrorCount > 0;

    public bool IsClean => Findings.Count == 0;

    /// <summary>Findings with one code.</summary>
    public IEnumerable<Finding> WithCode(string code) => Findings.Where(finding => string.Equals(finding.Code, code, StringComparison.Ordinal));
}
