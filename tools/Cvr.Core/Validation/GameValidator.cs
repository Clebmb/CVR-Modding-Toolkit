namespace Cvr.Core.Validation;

/// <summary>
/// The phase 63 rules: names that one part of the game uses must exist in the part
/// that defines them. A rule reads only <see cref="GameFacts"/>, never a file, so a
/// test can hand it a few rows and ask one question.
/// </summary>
/// <remarks>
/// A rule that needs a value the loader did not read says <see cref="FindingLevel.Unproven"/>
/// with the reason. That is not a pass: the gate lists it and never calls the game
/// clean while it stands.
/// </remarks>
public static class GameValidator
{
    private const string RoomTable = "DT_RoomParameter";
    private const string MusicTable = "DT_MusicParameter";
    private const string EnemyTable = "DT_EnemyParameter";
    private const string ItemTable = "DT_ItemParameter";
    private const string LogicTable = "DT_LogicParameter";
    private const string RequirementTable = "DT_RequirementParameter";
    private const string CandleGroupTable = "DT_CandleDropGroupParameter";
    private const string CandleTable = "DT_CandleDropParameter";

    /// <summary>The eight item kind tables, each keyed by the catalogue row of the same name.</summary>
    private static readonly string[] ItemKindTables =
    {
        "Item/DT_AccessoryParameter",
        "Item/DT_ArmorParameter",
        "Item/DT_ConsumableParameter",
        "Item/DT_FoodParameter",
        "Item/DT_ProgressionParameter",
        "Item/DT_SpecialParameter",
        "Item/DT_UpgradeParameter",
        "Item/DT_WeaponParameter",
    };

    public static ValidationReport Validate(GameFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var findings = new List<Finding>();

        CheckMusic(facts, findings);
        CheckMusicLoops(facts, findings);
        CheckEnemyClasses(facts, findings);
        CheckItems(facts, findings);
        CheckStarts(facts, findings);
        CheckSpawners(facts, findings);
        CheckItemKinds(facts, findings);
        CheckContainers(facts, findings);
        CheckChestFlags(facts, findings);
        CheckChestActors(facts, findings);
        CheckRoomSizes(facts, findings);
        CheckRequirements(facts, findings);
        CheckStringKeys(facts, findings);
        CheckLocres(facts, findings);
        CheckTextures(facts, findings);

        findings.Sort(Compare);
        return new ValidationReport(findings);
    }

    /// <summary>Every room that plays music names a row of the music table.</summary>
    private static void CheckMusic(GameFacts facts, List<Finding> findings)
    {
        IReadOnlyList<GameRow> rooms = facts.Table(RoomTable).ToArray();

        if (rooms.Count == 0)
        {
            findings.Add(Unproven("NO_ROOM_TABLE", RoomTable + ".uasset", string.Empty, string.Empty,
                $"{RoomTable}.uasset was not read, so a music id could not be checked."));
            return;
        }

        var music = facts.Table(MusicTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (music.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.MusicMissing, MusicTable + ".uasset", string.Empty, "MusicId",
                $"{MusicTable}.uasset was not read, so the music id of {rooms.Count} room row(s) could not be checked."));
            return;
        }

        foreach (GameRow room in rooms)
        {
            string id = room["MusicId"];

            if (id.Length == 0 || string.Equals(id, "None", StringComparison.OrdinalIgnoreCase)) continue;
            if (music.Contains(id)) continue;

            findings.Add(new Finding(FindingCodes.MusicMissing, FindingLevel.Error, room.Name, null,
                $"{RoomTable}.uasset row {room.Name} field MusicId names {id}, but {MusicTable}.uasset has no row named {id}.")
            {
                File = RoomTable + ".uasset",
                Row = room.Name,
                Field = "MusicId",
            });
        }
    }

    /// <summary>Every enemy row points at a class package that is in the game folder.</summary>
    private static void CheckEnemyClasses(GameFacts facts, List<Finding> findings)
    {
        IReadOnlyList<GameRow> enemies = facts.Table(EnemyTable).ToArray();

        if (enemies.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.EnemyClassUnknown, EnemyTable + ".uasset", string.Empty, "SpawnClass",
                $"{EnemyTable}.uasset was not read, so an enemy class could not be checked."));
            return;
        }

        var assets = facts.Assets
            .Where(asset => string.Equals(asset.Table, EnemyTable, StringComparison.OrdinalIgnoreCase)
                && string.Equals(asset.Field, "SpawnClass", StringComparison.OrdinalIgnoreCase))
            .GroupBy(asset => asset.Row, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First().Path, StringComparer.OrdinalIgnoreCase);

        foreach (GameRow enemy in enemies)
        {
            if (!assets.TryGetValue(enemy.Name, out string? path) || path.Length == 0)
            {
                findings.Add(Unproven(FindingCodes.EnemyClassUnknown, EnemyTable + ".uasset", enemy.Name, "SpawnClass",
                    $"{EnemyTable}.uasset row {enemy.Name} field SpawnClass holds no path this build can read, so the class is unproven."));
                continue;
            }

            string package = PackageOf(path);

            if (package.Length == 0 || facts.Packages.Contains(package)) continue;

            findings.Add(new Finding(FindingCodes.EnemyClassUnknown, FindingLevel.Error, enemy.Name, null,
                $"{EnemyTable}.uasset row {enemy.Name} field SpawnClass points at {path}, but the game folder has no package named {package}.")
            {
                File = EnemyTable + ".uasset",
                Row = enemy.Name,
                Field = "SpawnClass",
            });
        }
    }

    /// <summary>Every item the drop tables and the save name is a row of the item table.</summary>
    private static void CheckItems(GameFacts facts, List<Finding> findings)
    {
        var items = facts.Table(ItemTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (facts.Drops.Count + facts.SaveItems.Count == 0) return;

        if (items.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.ItemRowMissing, ItemTable + ".uasset", string.Empty, string.Empty,
                $"{ItemTable}.uasset was not read, so {facts.Drops.Count + facts.SaveItems.Count} item name(s) could not be checked."));
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (DropReference drop in facts.Drops)
        {
            if (items.Contains(drop.Item) || !seen.Add($"drop:{drop.Item}")) continue;

            findings.Add(new Finding(FindingCodes.ItemRowMissing, FindingLevel.Error, string.Empty, null,
                $"{drop.Table}.uasset row {drop.Row} names the item {drop.Item}, but {ItemTable}.uasset has no row named {drop.Item}.")
            {
                File = drop.Table + ".uasset",
                Row = drop.Row,
                Field = "Item",
            });
        }

        foreach (SaveItemReference item in facts.SaveItems)
        {
            if (items.Contains(item.Item) || !seen.Add($"save:{item.Item}")) continue;

            findings.Add(new Finding(FindingCodes.ItemRowMissing, FindingLevel.Error, string.Empty, null,
                $"{item.File} list {item.List} holds the item {item.Item}, but {ItemTable}.uasset has no row named {item.Item}.")
            {
                File = item.File,
                Row = item.List,
                Field = "ItemName",
            });
        }
    }

    /// <summary>Every row of an item kind table is a row of the catalogue, and the other way round for the names the game uses.</summary>
    private static void CheckItemKinds(GameFacts facts, List<Finding> findings)
    {
        var items = facts.Table(ItemTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (string table in ItemKindTables)
        {
            GameRow[] rows = facts.Table(table).ToArray();
            string file = System.IO.Path.GetFileName(table) + ".uasset";

            if (rows.Length == 0)
            {
                findings.Add(Unproven(FindingCodes.ItemKindRowMissing, file, string.Empty, string.Empty,
                    $"{file} was not read, so its rows could not be checked against {ItemTable}.uasset."));
                continue;
            }

            if (items.Count == 0)
            {
                findings.Add(Unproven(FindingCodes.ItemKindRowMissing, ItemTable + ".uasset", string.Empty, string.Empty,
                    $"{ItemTable}.uasset was not read, so the {rows.Length} row(s) of {file} could not be checked."));
                continue;
            }

            foreach (GameRow row in rows)
            {
                if (items.Contains(row.Name)) continue;

                findings.Add(new Finding(FindingCodes.ItemKindRowMissing, FindingLevel.Error, row.Name, null,
                    $"{file} row {row.Name} has no row of the same name in {ItemTable}.uasset; the catalogue is what the game lists an item from.")
                {
                    File = file,
                    Row = row.Name,
                    Field = "RowName",
                });
            }
        }
    }

    /// <summary>
    /// A chest flag needs a logic row of its name to say what opening the chest does.
    /// The game's own save holds a chest flag with no logic row, so a missing row is
    /// reported as unproven, never as an error: this build cannot tell whether the
    /// game needs one.
    /// </summary>
    private static void CheckChestFlags(GameFacts facts, List<Finding> findings)
    {
        if (facts.ChestFlags.Count == 0) return;

        var logic = facts.Table(LogicTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (logic.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.ChestFlagNoLogic, LogicTable + ".uasset", string.Empty, string.Empty,
                $"{LogicTable}.uasset was not read, so the chest flag of {facts.ChestFlags.Count} chest(s) could not be checked."));
            return;
        }

        foreach (ChestFlagReference flag in facts.ChestFlags)
        {
            if (logic.Contains(flag.Flag)) continue;

            findings.Add(Unproven(FindingCodes.ChestFlagNoLogic, flag.File, flag.Flag, "EventFlag",
                $"{flag.File} event flag {flag.Flag} has no row in {LogicTable}.uasset. The game's own chest flags have no logic row either, so this build cannot tell whether one is needed."));
        }
    }

    /// <summary>A container group names a common and a rare drop, and both are rows of the candle table.</summary>
    private static void CheckContainers(GameFacts facts, List<Finding> findings)
    {
        GameRow[] groups = facts.Table(CandleGroupTable).ToArray();

        if (groups.Length == 0)
        {
            findings.Add(Unproven(FindingCodes.ContainerDropMissing, CandleGroupTable + ".uasset", string.Empty, "CommonDrop",
                $"{CandleGroupTable}.uasset was not read, so a container group could not be checked."));
            return;
        }

        var drops = facts.Table(CandleTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (drops.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.ContainerDropMissing, CandleTable + ".uasset", string.Empty, string.Empty,
                $"{CandleTable}.uasset was not read, so the {groups.Length} container group(s) could not be checked."));
            return;
        }

        foreach (GameRow group in groups)
        {
            foreach (string field in new[] { "CommonDrop", "RareDrop" })
            {
                string name = group[field];

                if (name.Length == 0 || drops.Contains(name)) continue;

                findings.Add(new Finding(FindingCodes.ContainerDropMissing, FindingLevel.Error, group.Name, null,
                    $"{CandleGroupTable}.uasset row {group.Name} field {field} names {name}, but {CandleTable}.uasset has no row named {name}.")
                {
                    File = CandleGroupTable + ".uasset",
                    Row = group.Name,
                    Field = field,
                });
            }
        }
    }

    /// <summary>
    /// The game puts the player at a player start when a room opens, so a room of the
    /// layout that holds no start has nowhere to put them. The gate reads the same
    /// package pass as the chest rule, and says so when it could not read one.
    /// </summary>
    private static void CheckStarts(GameFacts facts, List<Finding> findings)
    {
        if (facts.ChestPackagesRead == 0)
        {
            return;
        }

        if (facts.ChestRoomsUnread.Count > 0)
        {
            findings.Add(Unproven(FindingCodes.RoomStartMissing, string.Empty, string.Empty, string.Empty,
                $"{facts.ChestRoomsUnread.Count} room package(s) of the layout could not be read ({string.Join(", ", facts.ChestRoomsUnread.Take(5))}), so a room with no start there is unproven."));
            return;
        }

        foreach (string room in facts.RoomsWithoutStart)
        {
            findings.Add(new Finding(FindingCodes.RoomStartMissing, FindingLevel.Error, room, null,
                $"{room} holds no BP_PlayerStart, so the game has no place to put the player in this room.")
            {
                File = RoomFile(room),
                Row = room,
            });
        }
    }

    /// <summary>
    /// A track loops between two sample positions, so its end must come after its
    /// start. A row that sets neither, or only one, is left to the game.
    /// </summary>
    private static void CheckMusicLoops(GameFacts facts, List<Finding> findings)
    {
        var music = facts.Table(MusicTable).ToArray();

        if (music.Length == 0)
        {
            return;
        }

        foreach (GameRow row in music)
        {
            string start = row["LoopStart"];
            string end = row["LoopEnd"];

            if (!long.TryParse(start, out long from) || !long.TryParse(end, out long to)) continue;
            if (to > from) continue;

            findings.Add(new Finding(FindingCodes.MusicLoopInvalid, FindingLevel.Error, row.Name, null,
                $"{MusicTable}.uasset row {row.Name} loops from {from} to {to}, so the end is not after the start and the track would not play.")
            {
                File = MusicTable + ".uasset",
                Row = row.Name,
                Field = "LoopEnd",
            });
        }
    }

    /// <summary>
    /// A spawner row is an enemy: the game spawns the enemy the row is named for.
    /// A row whose name the enemy table does not hold cannot spawn anything.
    /// </summary>
    private static void CheckSpawners(GameFacts facts, List<Finding> findings)
    {
        var spawners = facts.Table("DT_SpawnerParameter").ToList();

        if (spawners.Count == 0)
        {
            return;
        }

        var enemies = facts.Table(EnemyTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (enemies.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.SpawnerEnemyUnknown, "DT_SpawnerParameter.uasset", string.Empty, string.Empty,
                $"{EnemyTable}.uasset was not read, so the {spawners.Count} spawner row(s) could not be checked against the enemies."));
            return;
        }

        foreach (GameRow row in spawners.Where(row => !enemies.Contains(row.Name)))
        {
            findings.Add(new Finding(FindingCodes.SpawnerEnemyUnknown, FindingLevel.Error, row.Name, null,
                $"DT_SpawnerParameter.uasset row {row.Name} names an enemy, but {EnemyTable}.uasset has no row named {row.Name}.")
            {
                File = "DT_SpawnerParameter.uasset",
                Row = row.Name,
            });
        }
    }

    private static string RoomFile(string room) => room.StartsWith("Transition", StringComparison.Ordinal) ? "Transition.umap" : room + ".umap";

    /// <summary>
    /// A chest actor sets a flag when it opens; a chest with no flag gives nothing.
    /// The rule is proved when every room of the layout was read, and says so when
    /// a package is missing or no layout was named.
    /// </summary>
    private static void CheckChestActors(GameFacts facts, List<Finding> findings)
    {
        if (facts.ChestPackagesRead == 0)
        {
            findings.Add(Unproven(FindingCodes.ChestFlagEmpty, string.Empty, string.Empty, "EventFlag",
                facts.Rooms.Count == 0
                    ? "no layout was named, so the gate read no room package and no chest could be checked."
                    : "no room package of the layout was read, so no chest could be checked."));
            return;
        }

        if (facts.ChestRoomsUnread.Count > 0)
        {
            findings.Add(Unproven(FindingCodes.ChestFlagEmpty, string.Empty, string.Empty, "EventFlag",
                $"{facts.ChestRoomsUnread.Count} room package(s) of the layout could not be read ({string.Join(", ", facts.ChestRoomsUnread.Take(5))}), so a chest flag in those rooms is unproven."));
            return;
        }

        foreach (ChestFact chest in facts.Chests)
        {
            if (chest.EventFlag.Trim().Length > 0) continue;

            findings.Add(new Finding(FindingCodes.ChestFlagEmpty, FindingLevel.Error, chest.Actor, null,
                $"room {chest.Room} chest {chest.Actor} has no EventFlag, so nothing says what opening it gives.")
            {
                File = chest.Room + ".umap",
                Row = chest.Actor,
                Field = "EventFlag",
            });
        }
    }

    /// <summary>The size on the map agrees with the size in the room sheet.</summary>
    private static void CheckRoomSizes(GameFacts facts, List<Finding> findings)
    {
        if (facts.Rooms.Count == 0) return;

        var rooms = facts.Table(RoomTable).GroupBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        if (rooms.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.RoomSizeMismatch, RoomTable + ".uasset", string.Empty, "RoomWidth",
                $"{RoomTable}.uasset was not read, so the size of {facts.Rooms.Count} room(s) could not be checked."));
            return;
        }

        foreach (RoomSize room in facts.Rooms)
        {
            if (!rooms.TryGetValue(room.Name, out GameRow? row))
            {
                findings.Add(Unproven(FindingCodes.RoomSizeMismatch, RoomTable + ".uasset", room.Name, "RoomWidth",
                    $"{RoomTable}.uasset has no row named {room.Name}, so its size {room.Width}x{room.Height} could not be checked."));
                continue;
            }

            // A row holds only the values that differ from the sheet's default, and
            // the default size is 1x1.
            string width = row["RoomWidth"];
            string height = row["RoomHeight"];

            if (!TrySize(width, out int sheetWidth) || !TrySize(height, out int sheetHeight))
            {
                findings.Add(Unproven(FindingCodes.RoomSizeMismatch, RoomTable + ".uasset", room.Name, "RoomWidth",
                    $"{RoomTable}.uasset row {room.Name} holds a RoomWidth or RoomHeight this build cannot read, so its size is unproven."));
                continue;
            }

            if (sheetWidth == room.Width && sheetHeight == room.Height) continue;

            findings.Add(new Finding(FindingCodes.RoomSizeMismatch, FindingLevel.Error, room.Name, null,
                $"{RoomTable}.uasset row {room.Name} says {sheetWidth}x{sheetHeight}, but the layout places it as {room.Width}x{room.Height}.")
            {
                File = RoomTable + ".uasset",
                Row = room.Name,
                Field = "RoomWidth",
            });
        }
    }

    /// <summary>A requirement a row uses is a row of the requirement table.</summary>
    private static void CheckRequirements(GameFacts facts, List<Finding> findings)
    {
        if (facts.Requirements.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.RequirementDangling, RequirementTable + ".uasset", string.Empty, "Requirement",
                $"no field in the tables this build reads names a requirement, so a dangling requirement cannot be told."));
            return;
        }

        var known = facts.Table(RequirementTable).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (known.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.RequirementDangling, RequirementTable + ".uasset", string.Empty, "Requirement",
                $"{RequirementTable}.uasset was not read, so {facts.Requirements.Count} requirement name(s) could not be checked."));
            return;
        }

        foreach (RequirementReference reference in facts.Requirements)
        {
            if (known.Contains(reference.Requirement)) continue;

            findings.Add(new Finding(FindingCodes.RequirementDangling, FindingLevel.Error, string.Empty, null,
                $"{reference.File} row {reference.Row} field {reference.Field} names the requirement {reference.Requirement}, but {RequirementTable}.uasset has no such row.")
            {
                File = reference.File,
                Row = reference.Row,
                Field = reference.Field,
            });
        }
    }

    /// <summary>
    /// A key reads the same in the locres file and in the string tables. The game
    /// holds both, and this build cannot tell which one the UI shows, so it reports a
    /// key that differs instead of picking a winner.
    /// </summary>
    private static void CheckLocres(GameFacts facts, List<Finding> findings)
    {
        if (facts.LocresUnread is not null)
        {
            findings.Add(Unproven(FindingCodes.LocresDiffers, string.Empty, string.Empty, string.Empty,
                $"the locres file was not compared with the string tables: {facts.LocresUnread}"));
            return;
        }

        foreach (LocresDiff diff in facts.LocresDiffs)
        {
            findings.Add(new Finding(FindingCodes.LocresDiffers, FindingLevel.Warning, string.Empty, null,
                $"{diff.Namespace}.{diff.Key} reads '{diff.LocresText}' in the locres file and '{diff.TableText}' in the string tables. This build cannot tell which one the game shows, so change both.")
            {
                File = "Game.locres",
                Field = $"{diff.Namespace}.{diff.Key}",
            });
        }
    }

    /// <summary>A string key an asset asks for is in the string table.</summary>
    private static void CheckStringKeys(GameFacts facts, List<Finding> findings)
    {
        if (facts.StringKeys.Count == 0)
        {
            string text = facts.KnownStringKeys.Count == 0
                ? "no string table was read, so a missing string key cannot be told."
                : $"the string tables hold {facts.KnownStringKeys.Count} key(s), but no table this build reads names one, so no key was checked.";

            findings.Add(Unproven(FindingCodes.StringKeyMissing, string.Empty, string.Empty, string.Empty, text));
            return;
        }

        if (facts.KnownStringKeys.Count == 0)
        {
            findings.Add(Unproven(FindingCodes.StringKeyMissing, string.Empty, string.Empty, string.Empty,
                "no string key was found, so the key of a text asset could not be checked."));
            return;
        }

        foreach (StringKeyReference key in facts.StringKeys)
        {
            if (facts.KnownStringKeys.Contains(key.Key)) continue;

            findings.Add(new Finding(FindingCodes.StringKeyMissing, FindingLevel.Error, string.Empty, null,
                $"{key.File} asks for the string key {key.Key}, which the string tables do not hold.")
            {
                File = key.File,
                Field = key.Key,
            });
        }
    }

    /// <summary>A texture the game expects in a power of two has two sides in powers of two.</summary>
    private static void CheckTextures(GameFacts facts, List<Finding> findings)
    {
        foreach (TextureFact texture in facts.Textures)
        {
            if (texture.Width <= 0 || texture.Height <= 0)
            {
                findings.Add(Unproven(FindingCodes.TextureNotPowerOfTwo, texture.File, string.Empty, "Size",
                    $"{texture.File} states no readable size, so its power of two sides could not be checked."));
                continue;
            }

            if (PowerOfTwo(texture.Width) && PowerOfTwo(texture.Height)) continue;

            findings.Add(new Finding(FindingCodes.TextureNotPowerOfTwo, FindingLevel.Error, string.Empty, null,
                $"{texture.File} is {texture.Width}x{texture.Height}; the game expects a power of two on each side, such as 128x256.")
            {
                File = texture.File,
                Field = "Size",
            });
        }
    }

    private static Finding Unproven(string code, string file, string row, string field, string message) =>
        new(code, FindingLevel.Unproven, row, null, message)
        {
            File = file,
            Row = row,
            Field = field,
        };

    /// <summary>The package name of an asset path: <c>/Game/…/BP_X.BP_X_C</c> is <c>BP_X</c>.</summary>
    public static string PackageOf(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;

        int slash = path.LastIndexOf('/');
        string tail = slash >= 0 ? path[(slash + 1)..] : path;
        int dot = tail.IndexOf('.', StringComparison.Ordinal);
        string name = dot > 0 ? tail[..dot] : tail;

        return name.EndsWith("_C", StringComparison.Ordinal) ? name[..^2] : name;
    }

    private static bool PowerOfTwo(int value) => value > 0 && (value & (value - 1)) == 0;

    /// <summary>The sheet's size: the value when the row sets it, otherwise the sheet default of 1.</summary>
    private static bool TrySize(string text, out int size)
    {
        if (text.Length == 0)
        {
            size = 1;
            return true;
        }

        return int.TryParse(text, out size);
    }

    private static int Compare(Finding left, Finding right)
    {
        int byLevel = Rank(left.Level).CompareTo(Rank(right.Level));
        if (byLevel != 0) return byLevel;

        int byFile = string.CompareOrdinal(left.File, right.File);
        if (byFile != 0) return byFile;

        int byRow = string.CompareOrdinal(left.Row, right.Row);
        if (byRow != 0) return byRow;

        int byCode = string.CompareOrdinal(left.Code, right.Code);
        return byCode != 0 ? byCode : string.CompareOrdinal(left.Message, right.Message);
    }

    private static int Rank(FindingLevel level) => level switch
    {
        FindingLevel.Error => 0,
        FindingLevel.Unproven => 1,
        _ => 2,
    };
}
