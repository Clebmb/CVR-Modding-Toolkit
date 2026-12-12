using System.Globalization;
using System.Reflection;
using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Rooms;

/// <summary>
/// One property of one actor, as the package holds it: the game's own name, a
/// plain label beside it, the value, and whether this toolkit may change it.
/// </summary>
/// <param name="Owner"><c>actor</c> for the actor itself, <c>root</c> for its root component.</param>
/// <param name="Name">The property name in the package, such as <c>RelativeLocation</c>.</param>
/// <param name="Part">The part of a place or a facing: <c>X</c>, <c>Z</c>, <c>Yaw</c>, or empty.</param>
/// <param name="Path">Owner, name and part joined with a dot, for the page to send back.</param>
/// <param name="Label">The same name in plain words.</param>
/// <param name="Kind">Bool, int, float, name, text, or a shape this build only reads.</param>
/// <param name="Value">The value as text.</param>
/// <param name="Editable">True when this build may write a new value.</param>
public sealed record ActorPropertyRow(
    string Owner,
    string Name,
    string Part,
    string Path,
    string Label,
    string Kind,
    string Value,
    bool Editable);

/// <summary>Every property of one actor, and how many of them can be changed.</summary>
/// <param name="Room">Room name, such as <c>DAC_000</c>.</param>
/// <param name="Path">The package that was read.</param>
/// <param name="Actor">The actor's export name.</param>
/// <param name="Class">The actor's class.</param>
/// <param name="Rows">The properties, the actor's own first, then its root component's.</param>
/// <param name="Editable">How many rows this build may write.</param>
/// <param name="ReadOnly">How many rows it only reads.</param>
/// <param name="Milliseconds">How long the read took.</param>
public sealed record ActorPropertyReport(
    string Room,
    string Path,
    string Actor,
    string Class,
    IReadOnlyList<ActorPropertyRow> Rows,
    int Editable,
    int ReadOnly,
    int Milliseconds);

/// <summary>
/// Reads and labels the properties one actor holds, with no editor. A value this
/// build understands is marked editable; anything else is listed and left alone,
/// so nothing is guessed at and nothing is written blind.
/// </summary>
public static class ActorProperties
{
    private static readonly string[] Place = { "X", "Y", "Z" };

    private static readonly string[] Facing = { "Pitch", "Yaw", "Roll" };

    /// <summary>Plain labels for the names this toolkit has met. Anything else is humanised.</summary>
    private static readonly Dictionary<string, string> Known = new(StringComparer.Ordinal)
    {
        ["RelativeLocation"] = "Place",
        ["RelativeRotation"] = "Facing",
        ["RelativeScale3D"] = "Size",
        ["RootComponent"] = "Root part",
        ["Tags"] = "Tags",
        ["Health"] = "Health",
        ["MaxHealth"] = "Maximum health",
        ["Damage"] = "Damage",
        ["DropItem"] = "Drop item",
        ["DropChance"] = "Drop chance",
        ["DefaultSpawn"] = "Spawns",
        ["DefaultWeight"] = "Spawn weight",
        ["MimicChance"] = "Chance it is a mimic",
        ["EventFlag"] = "Chest event flag",
        ["SpriteScale"] = "Sprite size",
        ["ActorGuid"] = "Actor id",
        ["ActorLabel"] = "Actor label",
        ["UCSSerializationIndex"] = "Serialization index",
        ["CreationMethod"] = "Made by",
        ["BlueprintCreatedComponents"] = "Its parts",
    };

    /// <summary>Read every property of one actor in one package.</summary>
    public static ActorPropertyReport Read(string room, string packagePath, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        UAsset asset = RoomPackage.Load(packagePath);
        NormalExport export = RoomEditor.ActorExport(asset, actor);

        var rows = new List<ActorPropertyRow>();
        Rows(asset, rows, "actor", export.Data);
        Rows(asset, rows, "root", RootData(asset, export));

        watch.Stop();

        int editable = rows.Count(row => row.Editable);

        return new ActorPropertyReport(
            room,
            System.IO.Path.GetFullPath(packagePath),
            actor,
            export.GetExportClassType().ToString(),
            rows,
            editable,
            rows.Count - editable,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The property a row points at, or null when the package holds none.</summary>
    internal static PropertyData? Find(UAsset asset, NormalExport export, string owner, string name)
    {
        List<PropertyData>? data = owner == "root" ? RootData(asset, export) : export.Data;

        return data?.FirstOrDefault(property => property.Name.ToString() == name);
    }

    /// <summary>The value of a property as text: <c>true</c>, <c>12</c>, <c>0.5</c>, a name or a line of text.</summary>
    internal static string Format(PropertyData property, string part)
    {
        if (property is StructPropertyData structure && structure.Value is not null && part.Length > 0)
        {
            foreach (PropertyData inner in structure.Value)
            {
                if (inner is VectorPropertyData vector && ComponentText(vector.Value, part) is string place) return place;
                if (inner is RotatorPropertyData rotator && ComponentText(rotator.Value, part) is string facing) return facing;
            }

            return string.Empty;
        }

        string type = property.GetType().Name;

        if (type is "BytePropertyData" or "EnumPropertyData")
        {
            // The engine writes an enum as a number. This build does not guess which
            // number a name means, so it shows what is there and writes nothing.
            return Scalar(property)?.ToString() ?? string.Empty;
        }

        return Scalar(property) switch
        {
            bool flag => flag ? "true" : "false",
            float single => Number(single),
            double score => Number(score),
            FName name => name.ToString(),
            FString text => text.ToString(),
            string line => line,
            null => Describe(property),
            object other => other.ToString() ?? string.Empty,
        };
    }

    /// <summary>True when this build may write the row's value.</summary>
    internal static bool CanWrite(PropertyData property, string part)
    {
        string type = property.GetType().Name;

        if (type is "BytePropertyData" or "EnumPropertyData" or "ArrayPropertyData" or "MapPropertyData" or "SetPropertyData")
        {
            return false;
        }

        return ScalarType(property) is not null;
    }

    /// <summary>Write a value into a property, and say what the written copy must read back as.</summary>
    internal static string Set(UAsset asset, PropertyData property, string part, string text)
    {
        if (property is StructPropertyData structure && structure.Value is not null && part.Length > 0)
        {
            foreach (PropertyData inner in structure.Value)
            {
                if (inner is VectorPropertyData vector) SetPlace(vector, part, text);
                else if (inner is RotatorPropertyData rotator) SetFacing(rotator, part, text);
            }

            return Format(property, part);
        }

        Type? held = ScalarType(property);

        if (held is null)
        {
            throw new RoomEditException($"{property.Name} is a {property.GetType().Name}, which this build reads but does not write, so nothing was written");
        }

        PropertyInfo info = property.GetType().GetProperty("Value", BindingFlags.Public | BindingFlags.Instance)!;

        object value;

        try
        {
            value = held == typeof(bool) ? Flag(text, property)
                : held == typeof(int) ? int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture)
                : held == typeof(float) ? float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)
                : held == typeof(double) ? double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)
                : held == typeof(FName) ? new FName(asset, text, 0)
                : held == typeof(FString) ? new FString(text)
                : text;
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            throw new RoomEditException($"'{text}' is not a value {property.Name} can hold, so nothing was written");
        }

        info.SetValue(property, value);

        return Format(property, part);
    }

    /// <summary>The plain label for a property name: a known one, or the name in words.</summary>
    public static string Label(string name)
    {
        if (Known.TryGetValue(name, out string? known)) return known;

        string text = name;

        if (text.Length > 1 && text[0] == 'b' && char.IsUpper(text[1])) text = text[1..];
        else if (text.Length > 2 && text.StartsWith("Is", StringComparison.Ordinal) && char.IsUpper(text[2])) text = text[2..];

        var words = new List<string>();
        var word = new StringBuilder();

        foreach (char letter in text)
        {
            if (letter is '_' or ' ')
            {
                Flush();
                continue;
            }

            if (char.IsUpper(letter) && word.Length > 0) Flush();

            word.Append(letter);
        }

        Flush();

        if (words.Count == 0) return name;

        words[0] = Start(words[0]);

        for (int index = 1; index < words.Count; index++)
        {
            words[index] = words[index].ToLowerInvariant();
        }

        return string.Join(' ', words);

        void Flush()
        {
            if (word.Length == 0) return;

            words.Add(word.ToString());
            word.Clear();
        }

        static string Start(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant();
    }

    private static void Rows(UAsset asset, List<ActorPropertyRow> rows, string owner, List<PropertyData>? data)
    {
        if (data is null) return;

        foreach (PropertyData property in data)
        {
            string name = property.Name.ToString();

            if (property is StructPropertyData { Value: { Count: 1 } } structure)
            {
                if (structure.Value[0] is VectorPropertyData)
                {
                    foreach (string part in Place) rows.Add(Row(owner, name, part, Format(property, part), "float", true));
                    continue;
                }

                if (structure.Value[0] is RotatorPropertyData)
                {
                    foreach (string part in Facing) rows.Add(Row(owner, name, part, Format(property, part), "float", true));
                    continue;
                }
            }

            string kind = Kind(property);
            string value = property switch
            {
                StructPropertyData shape => $"struct with {shape.Value?.Count ?? 0} value(s)",
                ArrayPropertyData array => $"array of {array.Value?.Length ?? 0}",
                ObjectPropertyData reference => Pointed(asset, reference.Value),
                _ => Format(property, string.Empty),
            };

            rows.Add(Row(owner, name, string.Empty, value, kind, CanWrite(property, string.Empty)));
        }
    }

    private static ActorPropertyRow Row(string owner, string name, string part, string value, string kind, bool editable) =>
        new(
            owner,
            name,
            part,
            part.Length == 0 ? $"{owner}.{name}" : $"{owner}.{name}.{part}",
            Label(name),
            kind,
            value,
            editable);

    private static string Kind(PropertyData property)
    {
        Type? held = ScalarType(property);

        return held switch
        {
            _ when held == typeof(bool) => "bool",
            _ when held == typeof(int) => "int",
            _ when held == typeof(float) || held == typeof(double) => "float",
            _ when held == typeof(FName) => "name",
            _ when held == typeof(FString) || held == typeof(string) => "text",
            _ => property switch
            {
                StructPropertyData => "struct",
                ArrayPropertyData => "array",
                ObjectPropertyData => "object",
                _ => "other",
            },
        };
    }

    private static Type? ScalarType(PropertyData property)
    {
        PropertyInfo? info = property.GetType().GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);

        if (info is null || !info.CanRead || !info.CanWrite) return null;

        Type held = info.PropertyType;

        return held == typeof(bool)
            || held == typeof(int)
            || held == typeof(float)
            || held == typeof(double)
            || held == typeof(FName)
            || held == typeof(FString)
            || held == typeof(string)
                ? held
                : null;
    }

    private static object? Scalar(PropertyData property)
    {
        Type? held = ScalarType(property);

        return held is null ? null : property.GetType().GetProperty("Value", BindingFlags.Public | BindingFlags.Instance)!.GetValue(property);
    }

    private static string Describe(PropertyData property) => property.GetType().Name;

    private static List<PropertyData>? RootData(UAsset asset, NormalExport export)
    {
        ObjectPropertyData? root = export.Data?.OfType<ObjectPropertyData>().FirstOrDefault(property => property.Name.ToString() == "RootComponent");

        if (root is null) return null;

        int index = root.Value.Index;

        return index > 0 && index <= asset.Exports.Count && asset.Exports[index - 1] is NormalExport component
            ? component.Data
            : null;
    }

    private static string Pointed(UAsset asset, FPackageIndex index)
    {
        if (index.Index == 0) return "none";

        if (index.Index > 0 && index.Index <= asset.Exports.Count) return asset.Exports[index.Index - 1].ObjectName.ToString();

        int imported = -index.Index;

        return imported > 0 && imported <= asset.Imports.Count
            ? asset.Imports[imported - 1].ObjectName.ToString()
            : $"index {index.Index}";
    }

    private static string? ComponentText(FVector vector, string part) => part switch
    {
        "X" => Number(vector.X),
        "Y" => Number(vector.Y),
        "Z" => Number(vector.Z),
        _ => null,
    };

    private static string? ComponentText(FRotator rotator, string part) => part switch
    {
        "Pitch" => Number(rotator.Pitch),
        "Yaw" => Number(rotator.Yaw),
        "Roll" => Number(rotator.Roll),
        _ => null,
    };

    private static void SetPlace(VectorPropertyData vector, string part, string text)
    {
        double value = Read(text, part);
        FVector place = vector.Value;

        vector.Value = part switch
        {
            "X" => new FVector(value, place.Y, place.Z),
            "Y" => new FVector(place.X, value, place.Z),
            "Z" => new FVector(place.X, place.Y, value),
            _ => throw new RoomEditException($"'{part}' is not a part of a place, so nothing was written"),
        };
    }

    private static void SetFacing(RotatorPropertyData rotator, string part, string text)
    {
        double value = Read(text, part);
        FRotator facing = rotator.Value;

        rotator.Value = part switch
        {
            "Pitch" => new FRotator(value, facing.Yaw, facing.Roll),
            "Yaw" => new FRotator(facing.Pitch, value, facing.Roll),
            "Roll" => new FRotator(facing.Pitch, facing.Yaw, value),
            _ => throw new RoomEditException($"'{part}' is not a part of a facing, so nothing was written"),
        };
    }

    private static bool Flag(string text, PropertyData property)
    {
        return text.Trim().ToLowerInvariant() switch
        {
            "true" or "yes" or "on" or "1" => true,
            "false" or "no" or "off" or "0" => false,
            _ => throw new RoomEditException($"'{text}' is not true or false, so nothing was written (for {property.Name})"),
        };
    }

    private static double Read(string text, string part)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            throw new RoomEditException($"'{text}' is not a number, so {part} was not written");
        }

        return value;
    }

    private static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
