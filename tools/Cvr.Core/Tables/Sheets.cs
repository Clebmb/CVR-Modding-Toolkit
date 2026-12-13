namespace Cvr.Core.Tables;

/// <summary>
/// The sheets this build knows: one table, its values grouped the way a person
/// thinks about them, and the names without the build suffix. A sheet is a view of
/// a table, not a second copy of it: the values come from the package every time.
/// </summary>
public static class Sheets
{
    /// <summary>Every sheet, in the order the page shows them.</summary>
    public static readonly IReadOnlyList<TableSheet> All = new[]
    {
        new TableSheet(
            "DT_RoomParameter",
            "Rooms",
            "One row per room: its size, where it sits on the castle map, the music, the time limit and its doors. A value a row does not set is not in the table, so a room can hold fewer values than this list.",
            new[]
            {
                new TableGroup("Its size on the castle map", new[] { "RoomWidth", "RoomHeight", "RoomOffsetX", "RoomOffsetZ", "OffsetX", "OffsetZ" }),
                new TableGroup("What plays here", new[] { "MusicId", "TimeLimit" }),
                new TableGroup("Its kind", new[] { "RoomType" }),
                new TableGroup("Its doors", new[] { "DoorList" }),
            }),
        new TableSheet(
            "DT_EnemyParameter",
            "Enemies",
            "One row per enemy: health, attack, defence, experience, weight and flags. A room holds placeholders, and each placeholder names one of these rows.",
            new[]
            {
                new TableGroup("Life", new[] { "MinHealth", "MaxHealth" }),
                new TableGroup("Attack", new[] { "MinPhysicalAttack", "MaxPhysicalAttack", "MinMagicalAttack", "MaxMagicalAttack" }),
                new TableGroup("Defence", new[] { "MinPhysicalDefense", "MaxPhysicalDefense", "MinMagicalDefense", "MaxMagicalDefense" }),
                new TableGroup("Experience and weight", new[] { "MinExperience", "MaxExperience", "Weight" }),
                new TableGroup("Kind", new[] { "SpawnClass", "IsRandom", "IsBoss", "IsAerial" }),
                new TableGroup("Resistance", new[] { "Stamina", "Tolerances", "Immunities" }),
            }),
    };

    /// <summary>The sheet for one table key, or null when the table has no sheet.</summary>
    public static TableSheet? Find(string key) =>
        All.FirstOrDefault(sheet => string.Equals(sheet.Key, key, StringComparison.OrdinalIgnoreCase));
}
