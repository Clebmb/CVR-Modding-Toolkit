using Cvr.Core.Chests;
using Cvr.Core.Drops;
using Cvr.Core.Rooms;
using Cvr.Core.Saves;
using Cvr.Core.Tables;

namespace Cvr.Core.Validation;

/// <summary>One row of one of the game's tables, as the rule reads it.</summary>
public sealed record GameRow(string Table, string Name, IReadOnlyDictionary<string, string> Fields)
{
    /// <summary>One value, or empty when the row does not set it.</summary>
    public string this[string field] => Fields.TryGetValue(field, out string? value) ? value : string.Empty;
}

/// <summary>One item a drop table names, and where it was named.</summary>
public sealed record DropReference(string Table, string Row, string Item);

/// <summary>One item a save holds, and the list it is in.</summary>
public sealed record SaveItemReference(string File, string List, string Item);

/// <summary>One flag a save says is set.</summary>
public sealed record ChestFlagReference(string File, string Flag);

/// <summary>One chest actor, and the flag it sets when it opens.</summary>
public sealed record ChestFact(string Room, string Actor, string EventFlag);

/// <summary>A PNG that a mod or a texture pack adds, with the size its header states.</summary>
public sealed record TextureFact(string File, int Width, int Height);

/// <summary>One place a requirement name is used, and the row that uses it.</summary>
public sealed record RequirementReference(string File, string Row, string Field, string Requirement);

/// <summary>One string key a table or an asset asks for.</summary>
public sealed record StringKeyReference(string File, string Key);

/// <summary>A key whose locres text and string table text disagree.</summary>
public sealed record LocresDiff(string Namespace, string Key, string TableText, string LocresText);

/// <summary>A room as a layout has it: the name, and the size the room sheet should agree with.</summary>
public sealed record RoomSize(string Name, int Width, int Height);

/// <summary>The package path of one asset value of one row.</summary>
public sealed record AssetReference(string Table, string Row, string Field, string Path);

/// <summary>
/// What the phase 63 rules read. A rule sees only this, so a test can hand it a
/// small set of rows and ask one rule a question without a game folder. Anything a
/// loader did not read stays empty, and the rule that needs it says it cannot tell
/// instead of passing.
/// </summary>
public sealed class GameFacts
{
    public GameFacts(
        string source,
        IReadOnlyList<GameRow> rows,
        IReadOnlySet<string> packages,
        IReadOnlyList<DropReference> drops,
        IReadOnlyList<SaveItemReference> saveItems,
        IReadOnlyList<ChestFlagReference> chestFlags,
        IReadOnlyList<TextureFact> textures,
        IReadOnlyList<RequirementReference> requirements,
        IReadOnlyList<StringKeyReference> stringKeys,
        IReadOnlySet<string> knownStringKeys,
        IReadOnlyList<RoomSize> rooms,
        IReadOnlyList<AssetReference> assets,
        IReadOnlyList<ChestFact>? chests = null)
    {
        Source = source;
        Rows = rows;
        Packages = packages;
        Drops = drops;
        SaveItems = saveItems;
        ChestFlags = chestFlags;
        Textures = textures;
        Requirements = requirements;
        StringKeys = stringKeys;
        KnownStringKeys = knownStringKeys;
        Rooms = rooms;
        Assets = assets;
        Chests = chests ?? Array.Empty<ChestFact>();
    }

    /// <summary>The game folder, or the name of a fixture.</summary>
    public string Source { get; }

    /// <summary>Every row of every table the rules read.</summary>
    public IReadOnlyList<GameRow> Rows { get; }

    /// <summary>Every package name under the game's Content folder, without its extension.</summary>
    public IReadOnlySet<string> Packages { get; }

    /// <summary>The items the drop tables name.</summary>
    public IReadOnlyList<DropReference> Drops { get; }

    /// <summary>The items the save holds.</summary>
    public IReadOnlyList<SaveItemReference> SaveItems { get; }

    /// <summary>The flags the save says are set.</summary>
    public IReadOnlyList<ChestFlagReference> ChestFlags { get; }

    /// <summary>The PNGs a mod or a texture pack adds.</summary>
    public IReadOnlyList<TextureFact> Textures { get; }

    /// <summary>Places a requirement name is used.</summary>
    public IReadOnlyList<RequirementReference> Requirements { get; }

    /// <summary>String keys an asset asks for.</summary>
    public IReadOnlyList<StringKeyReference> StringKeys { get; }

    /// <summary>The string keys this build can find, empty while no reader exists.</summary>
    public IReadOnlySet<string> KnownStringKeys { get; }

    /// <summary>Rooms of the layout under the gate, when one was named.</summary>
    public IReadOnlyList<RoomSize> Rooms { get; }

    /// <summary>The package path of an asset value, such as an enemy class.</summary>
    public IReadOnlyList<AssetReference> Assets { get; }

    /// <summary>Chest actors the loader read from the rooms of the layout.</summary>
    public IReadOnlyList<ChestFact> Chests { get; }

    /// <summary>How many packages the layout points at were read for chests.</summary>
    public int ChestPackagesRead { get; init; }

    /// <summary>Rooms of the layout whose package could not be read, so the chest rule cannot tell.</summary>
    public IReadOnlyList<string> ChestRoomsUnread { get; init; } = Array.Empty<string>();

    /// <summary>A key whose locres text differs from the string table's text for the same key.</summary>
    public IReadOnlyList<LocresDiff> LocresDiffs { get; init; } = Array.Empty<LocresDiff>();

    /// <summary>How many locres keys were compared with the string tables.</summary>
    public int LocresCompared { get; init; }

    /// <summary>Why the locres file was not compared, or null when it was.</summary>
    public string? LocresUnread { get; init; }

    /// <summary>Rooms of the layout that were read and hold no player start.</summary>
    public IReadOnlyList<string> RoomsWithoutStart { get; init; } = Array.Empty<string>();

    /// <summary>A facts set with nothing read, for a test that asks one rule a question.</summary>
    public static GameFacts Empty(string source) => new(
        source,
        Array.Empty<GameRow>(),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<DropReference>(),
        Array.Empty<SaveItemReference>(),
        Array.Empty<ChestFlagReference>(),
        Array.Empty<TextureFact>(),
        Array.Empty<RequirementReference>(),
        Array.Empty<StringKeyReference>(),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<RoomSize>(),
        Array.Empty<AssetReference>());

    /// <summary>Every row of one table, in the order the table holds them.</summary>
    public IEnumerable<GameRow> Table(string table) =>
        Rows.Where(row => string.Equals(row.Table, table, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads the facts from a game folder, a save and a folder of PNGs. Every read is
/// one this build already has; a shape it cannot read is left empty, so the rule
/// that needs it says it cannot tell.
/// </summary>
public static class GameFactsLoader
{
    /// <summary>The tables the rules read.</summary>
    public static readonly IReadOnlyList<string> Tables = new[]
    {
        "DT_RoomParameter",
        "DT_EnemyParameter",
        "DT_MusicParameter",
        "DT_LogicParameter",
        "DT_ItemParameter",
        "Item/DT_AccessoryParameter",
        "Item/DT_ArmorParameter",
        "Item/DT_ConsumableParameter",
        "Item/DT_FoodParameter",
        "Item/DT_ProgressionParameter",
        "Item/DT_SpecialParameter",
        "Item/DT_UpgradeParameter",
        "Item/DT_WeaponParameter",
        "DT_CandleDropParameter",
        "DT_CandleDropGroupParameter",
        "DT_SpawnerParameter",
        "DT_RequirementParameter",
    };

    /// <summary>Read the facts for one game folder, and optionally one layout's rooms, one save and one PNG folder.</summary>
    public static GameFacts Load(
        string gameFolder,
        IReadOnlyList<RoomSize>? rooms = null,
        string? saveFile = null,
        string? textureFolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        var rows = new List<GameRow>();

        foreach (string table in Tables)
        {
            try
            {
                GameTableReport report = GameTables.Read(gameFolder, table);

                foreach (GameTableRow row in report.Rows)
                {
                    rows.Add(new GameRow(
                        table,
                        row.Name,
                        row.Fields.ToDictionary(field => field.Name, field => field.Value, StringComparer.OrdinalIgnoreCase)));
                }
            }
            catch (TableException)
            {
                // A table that is not there is a fact the rule can see: the table is
                // empty, and every name it should hold is unproven, not clean.
            }
        }

        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string content = System.IO.Path.Combine(gameFolder, "Content");

        if (Directory.Exists(content))
        {
            foreach (string file in Directory.EnumerateFiles(content, "*.uasset", SearchOption.AllDirectories))
            {
                packages.Add(System.IO.Path.GetFileNameWithoutExtension(file));
            }
        }

        var drops = new List<DropReference>();

        // Only the enemy drop table names items. A candle drop names a pickup
        // effect, and the game has no item row for those, so it is not checked
        // against the item table.
        try
        {
            DropTableReport enemy = DropTables.Read(gameFolder, "enemy");

            foreach (DropRow row in enemy.Rows)
            {
                drops.Add(new DropReference(enemy.Table, row.Name, row.Name));
            }
        }
        catch (DropException)
        {
            // No drop table is a missing fact, not a clean one.
        }

        var saveItems = new List<SaveItemReference>();
        var chestFlags = new List<ChestFlagReference>();

        if (!string.IsNullOrWhiteSpace(saveFile) && File.Exists(saveFile))
        {
            SaveFile save = Gvas.Read(saveFile);
            string name = System.IO.Path.GetFileName(saveFile);

            foreach (SaveProperty property in save.Properties)
            {
                // Only an array of item structures holds items. A set of room names
                // or flags is not an item list, and must not be checked as one.
                bool items = property.Type.StartsWith("ArrayProperty(StructProperty", StringComparison.Ordinal);

                foreach (SaveEntry entry in items ? property.Entries : Array.Empty<SaveEntry>())
                {
                    string item = entry.Value.Split(',')[0].Trim();

                    if (item.Length > 0) saveItems.Add(new SaveItemReference(name, property.Name, item));
                }

                if (string.Equals(property.Name, "EventFlags", StringComparison.Ordinal))
                {
                    foreach (SaveEntry entry in property.Entries)
                    {
                        if (entry.Value.Contains("_Item", StringComparison.OrdinalIgnoreCase))
                        {
                            chestFlags.Add(new ChestFlagReference(name, entry.Value));
                        }
                    }
                }
            }
        }

        var textures = new List<TextureFact>();

        if (!string.IsNullOrWhiteSpace(textureFolder) && Directory.Exists(textureFolder))
        {
            foreach (string file in Directory.EnumerateFiles(textureFolder, "*.png", SearchOption.AllDirectories))
            {
                Cvr.Core.Art.PngImage? png = Cvr.Core.Art.PngSource.Find(file);

                if (png is not null) textures.Add(new TextureFact(file, png.Width, png.Height));
            }
        }

        var chests = new List<ChestFact>();
        var unread = new List<string>();
        var startless = new List<string>();
        int read = 0;

        if (rooms is { Count: > 0 } && Directory.Exists(System.IO.Path.Combine(gameFolder, "Content", "Level")))
        {
            // A transition room shares one package, so the same file is read once for
            // every name that points at it. The reads run side by side: 114 small
            // packages take about two seconds that way, and about twelve one by one.
            var byPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (RoomSize room in rooms)
            {
                try
                {
                    byPath.TryAdd(RoomPackage.PathOf(gameFolder, room.Name), room.Name);
                }
                catch (ArgumentException)
                {
                    unread.Add(room.Name);
                }
            }

            var found = new System.Collections.Concurrent.ConcurrentBag<(string Path, string Room, ChestReport? Report, bool Missing)>();

            Parallel.ForEach(byPath, pair =>
            {
                try
                {
                    found.Add((pair.Key, pair.Value, ChestSheet.ReadPackage(pair.Value, pair.Key), false));
                }
                catch (FileNotFoundException)
                {
                    found.Add((pair.Key, pair.Value, null, true));
                }
                catch (IOException)
                {
                    found.Add((pair.Key, pair.Value, null, true));
                }
                catch (RoomEditException)
                {
                    found.Add((pair.Key, pair.Value, null, true));
                }
            });

            foreach ((string _, string room, ChestReport? report, bool missing) in found)
            {
                if (missing || report is null)
                {
                    unread.Add(room);
                    continue;
                }

                read++;

                if (report.PlayerStarts == 0) startless.Add(room);

                foreach (ChestRow chest in report.Chests)
                {
                    chests.Add(new ChestFact(room, chest.Actor, chest.EventFlag));
                }
            }

        }

        // The string tables are read now, so a key a table names can be told. Nothing
        // this build reads names a string key yet, so the reason stays unproven, but
        // the reason is now the references, not the reader.
        var knownKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (string name in Strings.StringTables.Names)
        {
            try
            {
                foreach (Strings.StringEntry entry in Strings.StringTables.Read(gameFolder, name).Entries)
                {
                    knownKeys.Add(entry.Key);
                }
            }
            catch (Strings.StringTableException)
            {
                // A table that is not readable leaves its keys unknown.
            }
        }

        // The locres file and the string tables hold the same keys. This build cannot
        // tell which one the UI reads, so the gate holds them against each other and
        // reports a key that differs instead of picking a winner.
        var locresDiffs = new List<LocresDiff>();
        int locresCompared = 0;
        string? locresUnread = null;

        try
        {
            Locres.LocresReport? locres = null;

            try
            {
                locres = Locres.LocresFile.Read(gameFolder);
            }
            catch (Locres.LocresException error)
            {
                locresUnread = error.Message;
            }

            if (locres is not null && knownKeys.Count > 0)
            {
                var texts = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (string name in Strings.StringTables.Names)
                {
                    foreach (Strings.StringEntry entry in Strings.StringTables.Read(gameFolder, name).Entries)
                    {
                        texts[entry.Key] = entry.Value;
                    }
                }

                foreach (Locres.LocresEntry entry in locres.Entries)
                {
                    if (!texts.TryGetValue(entry.Key, out string? text)) continue;

                    locresCompared++;

                    if (!string.Equals(text, entry.Value, StringComparison.Ordinal))
                    {
                        locresDiffs.Add(new LocresDiff(entry.Namespace, entry.Key, text, entry.Value));
                    }
                }
            }
        }
        catch (Strings.StringTableException error)
        {
            locresUnread = error.Message;
        }

        var assets = new List<AssetReference>();

        try
        {
            foreach ((string row, string assetPath) in GameTables.AssetPaths(gameFolder, "DT_EnemyParameter", "SpawnClass"))
            {
                assets.Add(new AssetReference("DT_EnemyParameter", row, "SpawnClass", assetPath));
            }
        }
        catch (TableException)
        {
            // A table that is not there leaves its assets unproven.
        }

        return new GameFacts(
            gameFolder,
            rows,
            packages,
            drops,
            saveItems,
            chestFlags,
            textures,
            Array.Empty<RequirementReference>(),
            Array.Empty<StringKeyReference>(),
            knownKeys,
            rooms ?? Array.Empty<RoomSize>(),
            assets,
            chests)
        {
            ChestPackagesRead = read,
            LocresDiffs = locresDiffs,
            LocresCompared = locresCompared,
            LocresUnread = locresUnread,
            ChestRoomsUnread = unread.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            RoomsWithoutStart = startless.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
        };
    }
}
