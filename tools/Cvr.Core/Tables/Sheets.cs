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
            "DT_ItemParameter",
            "Items",
            "The catalogue: one row per item in the game, whatever kind it is. A weapon, an armour piece or a food row also has a row in its own kind table, and both must exist.",
            new[]
            {
                new TableGroup("Its icon", new[] { "IconIndex" }),
                new TableGroup("Kind", new[] { "ItemType", "ItemTier", "Exclusivity" }),
                new TableGroup("Inventory", new[] { "ItemLimit" }),
                new TableGroup("Colour", new[] { "ColorScheme" }),
            }),
        new TableSheet(
            "Item/DT_WeaponParameter",
            "Weapons",
            "One row per weapon: its attack value, the kind of weapon, and the attack it spawns. A weapon row and its catalogue row share the name.",
            new[]
            {
                new TableGroup("Its damage", new[] { "AttackValue" }),
                new TableGroup("Kind", new[] { "WeaponType" }),
                new TableGroup("What it spawns", new[] { "SpawnClass", "SpawnOffset" }),
                new TableGroup("Animation", new[] { "AnimFree", "AnimRate" }),
            }),
        new TableSheet(
            "Item/DT_ArmorParameter",
            "Armour",
            "One row per armour piece: defence, the stats it adds, its effect and what it resists.",
            new[]
            {
                new TableGroup("Defence", new[] { "PhysicalDefense", "MagicalDefense" }),
                new TableGroup("Stats", new[] { "Speed", "Intelligence", "Strength", "Luck" }),
                new TableGroup("Effect", new[] { "SpecialEffect", "EffectValue" }),
                new TableGroup("Resistance", new[] { "Tolerances" }),
            }),
        new TableSheet(
            "Item/DT_AccessoryParameter",
            "Accessories",
            "One row per accessory: the stats it adds, its effect, what it resists, and the equip slot it fills.",
            new[]
            {
                new TableGroup("Stats", new[] { "Luck", "Intelligence", "Constitution", "Mind", "Strength", "Speed" }),
                new TableGroup("Effect", new[] { "SpecialEffect", "EffectValue" }),
                new TableGroup("Resistance", new[] { "Tolerances" }),
                new TableGroup("Its slot", new[] { "EquipId" }),
            }),
        new TableSheet(
            "Item/DT_ConsumableParameter",
            "Consumables",
            "One row per potion and tonic: its effect, how strong it is, and how long it lasts.",
            new[]
            {
                new TableGroup("Effect", new[] { "SpecialEffect", "EffectValue" }),
                new TableGroup("Duration", new[] { "TimeLimit" }),
            }),
        new TableSheet(
            "Item/DT_FoodParameter",
            "Food",
            "One row per food item: the stat bonus and the stat it raises.",
            new[]
            {
                new TableGroup("Bonus", new[] { "StatBonusValue", "StatBonusType" }),
            }),
        new TableSheet(
            "Item/DT_ProgressionParameter",
            "Progression items",
            "One row per progression item, such as a double jump: its effect and the value it carries.",
            new[]
            {
                new TableGroup("Effect", new[] { "SpecialEffect", "EffectValue" }),
            }),
        new TableSheet(
            "Item/DT_SpecialParameter",
            "Special items",
            "One row per special item: what it spawns, what it costs, how long it takes, and how many can be out at once.",
            new[]
            {
                new TableGroup("What it spawns", new[] { "SpawnClass", "SpawnOffset" }),
                new TableGroup("Cost and time", new[] { "MagicCost", "ChargeTime", "CastTime" }),
                new TableGroup("Attack", new[] { "AttackMultiplier" }),
                new TableGroup("Limits", new[] { "MaxAtOnce", "MinDistance" }),
                new TableGroup("Animation", new[] { "SpecialAnim", "AnimDependent", "AutoAttach" }),
            }),
        new TableSheet(
            "Item/DT_UpgradeParameter",
            "Upgrades",
            "One row per upgrade: what it raises and by how much.",
            new[]
            {
                new TableGroup("Effect", new[] { "UpgradeType", "UpgradeValue" }),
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
        new TableSheet(
            "DT_CandleDropGroupParameter",
            "Containers",
            "One row per container group: the common drop, the rare drop and the weight between them. A candle or a crate names one of these groups, and each drop must be a row of the candle table.",
            new[]
            {
                new TableGroup("Its drops", new[] { "CommonDrop", "RareDrop" }),
                new TableGroup("Weight", new[] { "DropRatio" }),
            }),
        new TableSheet(
            "DT_MusicParameter",
            "Music",
            "One row per track: the wave it plays, the loop points in samples and the random group it shares. A room names one of these rows in MusicId, and the gate checks every room's name against this table.",
            new[]
            {
                new TableGroup("The track", new[] { "WaveAsset" }),
                new TableGroup("Loop points", new[] { "LoopStart", "LoopEnd" }),
                new TableGroup("Shared group", new[] { "RandomGroupId" }),
            }),
        new TableSheet(
            "DT_SpawnerParameter",
            "Spawners",
            "One row per enemy that spawns more of its kind: how far it spawns, how many, how long it waits and the safe zone. The row name is the enemy, and it must be a row of the enemy table.",
            new[]
            {
                new TableGroup("Where it spawns", new[] { "SpawnRadius", "SafeZoneRadius", "OffScreenSpawnV" }),
                new TableGroup("How many and how often", new[] { "MaxSpawnCount", "SpawnDelay" }),
            }),
    };

    /// <summary>The sheet for one table key, or null when the table has no sheet.</summary>
    public static TableSheet? Find(string key) =>
        All.FirstOrDefault(sheet => string.Equals(sheet.Key, key, StringComparison.OrdinalIgnoreCase));
}
