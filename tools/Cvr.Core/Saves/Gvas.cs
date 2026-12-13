using System.Globalization;
using System.Text;

namespace Cvr.Core.Saves;

/// <summary>A save file this build cannot read. The sentence is shown as it is.</summary>
public sealed class SaveFormatException : Exception
{
    public SaveFormatException(string message) : base(message) { }
}

/// <summary>One custom version the engine wrote: a GUID and a number.</summary>
public sealed record SaveCustomVersion(string Guid, int Version);

/// <summary>The header of a GVAS file, as the game wrote it.</summary>
/// <param name="SaveVersion">The save game file version, 3 in this build.</param>
/// <param name="PackageUe4">The package file version the engine knew as UE4.</param>
/// <param name="PackageUe5">The package file version the engine knew as UE5.</param>
/// <param name="CustomVersionFormat">How the custom version list is written, 3 here.</param>
/// <param name="ClassName">The save class, such as <c>BP_GameSave_C</c>.</param>
public sealed record SaveHeader(
    int SaveVersion,
    int PackageUe4,
    int PackageUe5,
    int EngineMajor,
    int EngineMinor,
    int EnginePatch,
    uint EngineBuild,
    string Branch,
    int CustomVersionFormat,
    IReadOnlyList<SaveCustomVersion> CustomVersions,
    string ClassName)
{
    /// <summary>The engine version as one line, such as <c>5.4.4</c>.</summary>
    public string Engine => $"{EngineMajor}.{EngineMinor}.{EnginePatch}";
}

/// <summary>The type of a property: a name, and the types inside it for an array, set or map.</summary>
public sealed record SaveType(string Name, IReadOnlyList<SaveType> Params)
{
    /// <summary>The type as one line, such as <c>SetProperty(NameProperty)</c>.</summary>
    public string Display => Params.Count == 0 ? Name : $"{Name}({string.Join(", ", Params.Select(item => item.Display))})";

    /// <summary>The type inside an array or a set, or empty.</summary>
    public string Inner => Params.Count > 0 ? Params[0].Name : string.Empty;
}

/// <summary>One value inside an array, a set or a map, as text.</summary>
public sealed record SaveEntry(string Key, string Value);

/// <summary>One property of a save, with the bytes it was read from.</summary>
public sealed record SaveProperty(
    string Name,
    string Type,
    int Size,
    int ArrayIndex,
    byte Flags,
    string Detail,
    string Value,
    bool Understood,
    IReadOnlyList<SaveEntry> Entries,
    long Offset,
    byte[] TypeBytes,
    byte[] ValueBytes,
    bool HasGuid,
    string Guid);

/// <summary>A save file as this build reads it.</summary>
public sealed record SaveFile(
    string Path,
    long Bytes,
    SaveHeader Header,
    byte[] HeaderPadding,
    IReadOnlyList<SaveProperty> Properties,
    string Terminator,
    byte[] Trailer)
{
    /// <summary>The properties this build did not read.</summary>
    public IReadOnlyList<SaveProperty> NotRead => Properties.Where(property => !property.Understood).ToArray();
}

/// <summary>
/// Reads and writes the game's save files without Unreal. The format is GVAS: a
/// fixed header, a custom version list, the save class, then tagged properties
/// that end with <c>None</c>.
/// </summary>
/// <remarks>
/// This build reads the tag layout UE 5.4 writes: a property name, a complete
/// type name that can hold the types inside it, a size, a flag byte, an optional
/// array index and property GUID, then the value. A boolean keeps its value in
/// the flags. A file that says it uses another package version is refused with a
/// sentence that names the version and the offset. A type this build does not
/// read is kept byte for byte and listed; nothing is guessed.
/// </remarks>
public static class Gvas
{
    /// <summary>The package version where the complete type name arrived.</summary>
    private const int CompleteTypeNameVersion = 1012;

    /// <summary>The only save game file version this build reads.</summary>
    private const int KnownSaveVersion = 3;

    /// <summary>Read a save file from disk.</summary>
    public static SaveFile Read(string path, Action<string>? trace = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new SaveFormatException($"no save file at '{path}'");
        }

        return Parse(File.ReadAllBytes(path), path, trace);
    }

    /// <summary>Read a save from bytes. The path is only used for messages and the report.</summary>
    public static SaveFile Parse(byte[] bytes, string path, Action<string>? trace = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        var cursor = new Cursor(bytes, path);
        SaveHeader header = ReadHeader(cursor);

        // The engine writes a zero byte between the save class and the first
        // property in these files. It is kept as it is and written back.
        byte[] padding = cursor.ZeroPadding();

        var properties = new List<SaveProperty>();
        string terminator = string.Empty;

        while (true)
        {
            long offset = cursor.Position;
            string name = cursor.Text();

            if (name.Length == 0 || name == "None")
            {
                terminator = name;
                break;
            }

            trace?.Invoke($"{offset,8}  {name}");
            SaveProperty property = ReadProperty(cursor, offset, name);
            trace?.Invoke($"          {property.Type} size={property.Size} flags=0x{property.Flags:x2} value='{property.Value}' ends {cursor.Position}");
            properties.Add(property);
        }

        byte[] trailer = cursor.Rest();

        return new SaveFile(path, bytes.LongLength, header, padding, properties, terminator, trailer);
    }

    /// <summary>
    /// Write a save back from what was read. Every header value, tag and value is
    /// written from the parsed data; a value this build does not read is written
    /// from its own bytes. Reading then writing gives the input again.
    /// </summary>
    public static byte[] Write(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);

        var output = new List<byte>(checked((int)save.Bytes));

        output.AddRange(Encoding.ASCII.GetBytes("GVAS"));
        AddInt32(output, save.Header.SaveVersion);
        AddInt32(output, save.Header.PackageUe4);
        AddInt32(output, save.Header.PackageUe5);
        AddUInt16(output, (ushort)save.Header.EngineMajor);
        AddUInt16(output, (ushort)save.Header.EngineMinor);
        AddUInt16(output, (ushort)save.Header.EnginePatch);
        AddUInt32(output, save.Header.EngineBuild);
        AddText(output, save.Header.Branch);
        AddInt32(output, save.Header.CustomVersionFormat);
        AddInt32(output, save.Header.CustomVersions.Count);

        foreach (SaveCustomVersion version in save.Header.CustomVersions)
        {
            output.AddRange(Convert.FromHexString(version.Guid));
            AddInt32(output, version.Version);
        }

        AddText(output, save.Header.ClassName);
        output.AddRange(save.HeaderPadding);

        foreach (SaveProperty property in save.Properties)
        {
            AddText(output, property.Name);
            output.AddRange(property.TypeBytes);
            AddInt32(output, property.Size);
            output.Add(property.Flags);

            if ((property.Flags & 0x01) != 0) AddInt32(output, property.ArrayIndex);
            if (property.HasGuid) output.AddRange(Convert.FromHexString(property.Guid));

            output.AddRange(property.ValueBytes);
        }

        AddText(output, save.Terminator);
        output.AddRange(save.Trailer);

        return output.ToArray();
    }

    private static SaveHeader ReadHeader(Cursor cursor)
    {
        string magic = cursor.Ascii(4);

        if (magic != "GVAS")
        {
            throw new SaveFormatException(
                $"this is not a save file: it starts with '{Printable(magic)}', not 'GVAS' (offset 0).");
        }

        int saveVersion = cursor.Int32();

        if (saveVersion != KnownSaveVersion)
        {
            throw new SaveFormatException(
                $"this save uses save version {saveVersion}; this build reads version {KnownSaveVersion} (offset 4).");
        }

        int packageUe4 = cursor.Int32();
        int packageUe5 = cursor.Int32();
        int major = cursor.UInt16();
        int minor = cursor.UInt16();
        int patch = cursor.UInt16();
        uint build = cursor.UInt32();
        string branch = cursor.Text();
        int customFormat = cursor.Int32();

        if (customFormat != 3)
        {
            throw new SaveFormatException(
                $"this save writes its custom versions in format {customFormat}; this build reads format 3 (offset {cursor.Position - 4}).");
        }

        if (packageUe5 < CompleteTypeNameVersion)
        {
            throw new SaveFormatException(
                $"this save uses package version {packageUe5}; this build reads {CompleteTypeNameVersion} or later, where a property tag carries its complete type name (offset 12).");
        }

        int count = cursor.Int32();

        if (count < 0 || count > 4096)
        {
            throw new SaveFormatException(
                $"the save says it holds {count} custom versions, which cannot be right (offset {cursor.Position - 4}).");
        }

        var versions = new List<SaveCustomVersion>(count);

        for (int index = 0; index < count; index++)
        {
            byte[] guid = cursor.Bytes(16);
            versions.Add(new SaveCustomVersion(Convert.ToHexString(guid).ToLowerInvariant(), cursor.Int32()));
        }

        string className = cursor.Text();

        if (className.Length == 0)
        {
            throw new SaveFormatException($"the save names no save class at offset {cursor.Position}.");
        }

        return new SaveHeader(saveVersion, packageUe4, packageUe5, major, minor, patch, build, branch, customFormat, versions, className);
    }

    /// <summary>The complete type name: a name, then the count and names of the types inside it.</summary>
    private static SaveType ReadType(Cursor cursor)
    {
        string name = cursor.Text();
        int count = cursor.Int32();

        if (count < 0 || count > 8)
        {
            throw new SaveFormatException(
                $"the type '{name}' says it holds {count} inner type(s), which cannot be right (offset {cursor.Position - 4}).");
        }

        var parameters = new List<SaveType>(count);

        for (int index = 0; index < count; index++)
        {
            parameters.Add(ReadType(cursor));
        }

        return new SaveType(name, parameters);
    }

    private static SaveProperty ReadProperty(Cursor cursor, long offset, string name)
    {
        long typeStart = cursor.Position;
        SaveType type = ReadType(cursor);
        byte[] typeBytes = cursor.Slice(typeStart, cursor.Position);

        int size = cursor.Int32();

        if (size < 0 || size > cursor.Remaining)
        {
            throw new SaveFormatException(
                $"{name} says its value is {size} bytes, but {cursor.Remaining} byte(s) are left at offset {offset}.");
        }

        byte flags = (byte)cursor.Byte();
        int arrayIndex = (flags & 0x01) != 0 ? cursor.Int32() : 0;
        bool hasGuid = (flags & 0x02) != 0;
        string guid = hasGuid ? Convert.ToHexString(cursor.Bytes(16)).ToLowerInvariant() : string.Empty;
        byte[] value = cursor.Bytes(size);

        bool understood;
        var entries = new List<SaveEntry>();
        string detail = type.Params.Count == 0 ? type.Name : string.Join(", ", type.Params.Select(item => item.Display));
        string text;

        switch (type.Name)
        {
            case "BoolProperty":
                understood = true;
                text = (flags & 0x10) != 0 ? "true" : "false";
                break;

            case "IntProperty":
                understood = size == 4;
                text = understood ? BitConverter.ToInt32(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "Int64Property":
                understood = size == 8;
                text = understood ? BitConverter.ToInt64(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "UInt64Property":
                understood = size == 8;
                text = understood ? BitConverter.ToUInt64(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "UInt32Property":
                understood = size == 4;
                text = understood ? BitConverter.ToUInt32(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "Int16Property":
                understood = size == 2;
                text = understood ? BitConverter.ToInt16(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "UInt16Property":
                understood = size == 2;
                text = understood ? BitConverter.ToUInt16(value, 0).ToString(CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "FloatProperty":
                understood = size == 4;
                text = understood ? BitConverter.ToSingle(value, 0).ToString("0.######", CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "DoubleProperty":
                understood = size == 8;
                text = understood ? BitConverter.ToDouble(value, 0).ToString("0.######", CultureInfo.InvariantCulture) : NotRead(type, size);
                break;

            case "StrProperty":
            case "NameProperty":
            case "ObjectProperty":
            case "SoftObjectProperty":
            case "ClassProperty":
            case "InterfaceProperty":
                understood = ReadText(value, 0, out text) && text.Length >= 0;
                if (!understood) text = NotRead(type, size);
                break;

            case "EnumProperty":
            case "ByteProperty":
                understood = ReadText(value, 0, out text);
                if (!understood) text = NotRead(type, size);
                break;

            case "ArrayProperty":
                understood = type.Params.Count > 0 && ReadArray(type.Params[0], value, entries, cursor.Path);
                text = understood ? $"{entries.Count} item(s)" : NotRead(type, size);
                break;

            case "SetProperty":
                understood = ReadCollection(type.Inner, value, entries);
                text = understood ? $"{entries.Count} item(s)" : NotRead(type, size);
                break;

            case "MapProperty":
                understood = type.Params.Count >= 2 && ReadMap(type.Params[0].Name, type.Params[1].Name, value, entries);
                text = understood ? $"{entries.Count} pair(s)" : NotRead(type, size);
                break;

            default:
                understood = false;
                text = NotRead(type, size);
                break;
        }

        return new SaveProperty(
            name,
            type.Display,
            size,
            arrayIndex,
            flags,
            detail,
            text,
            understood,
            entries,
            offset,
            typeBytes,
            value,
            hasGuid,
            guid);
    }

    private static string NotRead(SaveType type, int size) => $"{type.Name}, {size} byte(s), not read";

    /// <summary>Read an array: a count, then one value for each item.</summary>
    private static bool ReadArray(SaveType inner, byte[] value, List<SaveEntry> entries, string path)
    {
        if (inner.Name == "StructProperty") return ReadStructArray(value, entries, path);

        if (value.Length < 4) return false;

        int count = BitConverter.ToInt32(value, 0);

        if (count < 0) return false;

        int at = 4;

        for (int index = 0; index < count; index++)
        {
            if (!ReadElement(inner.Name, value, ref at, out string text)) return Fail(entries);

            entries.Add(new SaveEntry(index.ToString(CultureInfo.InvariantCulture), text));
        }

        return at == value.Length;
    }

    /// <summary>
    /// Read an array of structures. Each item is a tagged property list of its
    /// own that ends with <c>None</c>; the fields are summed up as one line so a
    /// list of items can be read without opening the game.
    /// </summary>
    private static bool ReadStructArray(byte[] value, List<SaveEntry> entries, string path)
    {
        if (value.Length < 4) return false;

        int count = BitConverter.ToInt32(value, 0);

        if (count < 0 || count > 100000) return false;

        int at = 4;

        for (int index = 0; index < count; index++)
        {
            var cursor = new Cursor(value, path, at, value.Length - at);
            var fields = new List<SaveProperty>();

            try
            {
                while (true)
                {
                    long offset = cursor.Position;
                    string name = cursor.Text();

                    if (name.Length == 0 || name == "None") break;

                    fields.Add(ReadProperty(cursor, offset, name));
                }
            }
            catch (SaveFormatException)
            {
                return Fail(entries);
            }

            if (fields.Count == 0) return Fail(entries);

            at = checked((int)cursor.Position);
            entries.Add(new SaveEntry(index.ToString(CultureInfo.InvariantCulture), Summarize(fields)));
        }

        return at == value.Length;
    }

    /// <summary>One line for a structure: its item name, then its number, then other read fields.</summary>
    private static string Summarize(List<SaveProperty> fields)
    {
        var parts = new List<string>();
        SaveProperty? item = Find(fields, "ItemName", "Name", "Id", "ID", "RowName", "Key");
        SaveProperty? number = Find(fields, "Count", "Quantity", "Amount", "Num", "Level");

        if (item is not null) parts.Add(item.Value);
        if (number is not null) parts.Add($"x{number.Value}");

        foreach (SaveProperty field in fields)
        {
            if (ReferenceEquals(field, item) || ReferenceEquals(field, number)) continue;
            if (!field.Understood || field.Value.Length == 0) continue;
            if (field.Value == "0" || field.Value == "false") continue;

            parts.Add($"{ShortName(field.Name)}={field.Value}");

            if (parts.Count >= 6) break;
        }

        return parts.Count == 0 ? $"{fields.Count} field(s)" : string.Join(", ", parts);
    }

    private static SaveProperty? Find(List<SaveProperty> fields, params string[] names)
    {
        foreach (string name in names)
        {
            SaveProperty? match = fields.FirstOrDefault(field => field.Name == name)
                ?? fields.FirstOrDefault(field => field.Name.StartsWith(name + "_", StringComparison.Ordinal));

            if (match is not null) return match;
        }

        return null;
    }

    /// <summary>A blueprint field carries a GUID after its name; the panel shows the name only.</summary>
    private static string ShortName(string name)
    {
        int at = name.IndexOf('_', StringComparison.Ordinal);
        return at > 0 && name.Length - at > 30 ? name[..at] : name;
    }

    /// <summary>Read a set: the count of removed items, a count, then one value for each item.</summary>
    private static bool ReadCollection(string inner, byte[] value, List<SaveEntry> entries)
    {
        if (value.Length < 8) return false;

        int removed = BitConverter.ToInt32(value, 0);
        int count = BitConverter.ToInt32(value, 4);

        if (removed != 0 || count < 0 || count > value.Length) return false;

        int at = 8;

        for (int index = 0; index < count; index++)
        {
            if (!ReadElement(inner, value, ref at, out string text)) return Fail(entries);

            entries.Add(new SaveEntry(index.ToString(CultureInfo.InvariantCulture), text));
        }

        return at == value.Length;
    }

    /// <summary>Read a map: the count of removed keys, a count, then a key and a value for each pair.</summary>
    private static bool ReadMap(string keyType, string valueType, byte[] value, List<SaveEntry> entries)
    {
        if (value.Length < 8) return false;

        int removed = BitConverter.ToInt32(value, 0);
        int count = BitConverter.ToInt32(value, 4);

        if (removed != 0 || count < 0) return false;

        int at = 8;

        for (int index = 0; index < count; index++)
        {
            if (!ReadElement(keyType, value, ref at, out string key)) return Fail(entries);
            if (!ReadElement(valueType, value, ref at, out string text)) return Fail(entries);

            entries.Add(new SaveEntry(key, text));
        }

        return at == value.Length;
    }

    private static bool Fail(List<SaveEntry> entries)
    {
        entries.Clear();
        return false;
    }

    private static bool ReadElement(string type, byte[] value, ref int at, out string text)
    {
        text = string.Empty;

        switch (type)
        {
            case "NameProperty":
            case "StrProperty":
                return ReadTextAt(value, ref at, out text);

            case "BoolProperty":
            {
                if (at + 1 > value.Length) return false;
                text = value[at] != 0 ? "true" : "false";
                at += 1;
                return true;
            }

            case "IntProperty":
            {
                if (at + 4 > value.Length) return false;
                text = BitConverter.ToInt32(value, at).ToString(CultureInfo.InvariantCulture);
                at += 4;
                return true;
            }

            case "UInt32Property":
            {
                if (at + 4 > value.Length) return false;
                text = BitConverter.ToUInt32(value, at).ToString(CultureInfo.InvariantCulture);
                at += 4;
                return true;
            }

            case "Int64Property":
            {
                if (at + 8 > value.Length) return false;
                text = BitConverter.ToInt64(value, at).ToString(CultureInfo.InvariantCulture);
                at += 8;
                return true;
            }

            case "FloatProperty":
            {
                if (at + 4 > value.Length) return false;
                text = BitConverter.ToSingle(value, at).ToString("0.######", CultureInfo.InvariantCulture);
                at += 4;
                return true;
            }

            default:
                return false;
        }
    }

    private static bool ReadText(byte[] value, int at, out string text) => ReadTextAt(value, ref at, out text);

    /// <summary>Read one text and move past it. A negative length is UTF-16 text.</summary>
    private static bool ReadTextAt(byte[] value, ref int at, out string text)
    {
        text = string.Empty;

        if (at + 4 > value.Length) return false;

        int length = BitConverter.ToInt32(value, at);

        if (length == 0)
        {
            at += 4;
            return true;
        }

        if (length < 0)
        {
            int bytes = checked(-length * 2);

            if (at + 4 + bytes > value.Length) return false;

            text = Encoding.Unicode.GetString(value, at + 4, Math.Max(0, bytes - 2));
            at += 4 + bytes;
            return true;
        }

        if (at + 4 + length > value.Length) return false;

        text = Encoding.ASCII.GetString(value, at + 4, length - 1);
        at += 4 + length;
        return true;
    }

    private static string Printable(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (char letter in text)
        {
            builder.Append(letter is >= ' ' and <= '~' ? letter : '?');
        }

        return builder.ToString();
    }

    private static void AddText(List<byte> output, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        AddInt32(output, bytes.Length + 1);
        output.AddRange(bytes);
        output.Add(0);
    }

    private static void AddInt32(List<byte> output, int value) => output.AddRange(BitConverter.GetBytes(value));

    private static void AddUInt32(List<byte> output, uint value) => output.AddRange(BitConverter.GetBytes(value));

    private static void AddUInt16(List<byte> output, ushort value) => output.AddRange(BitConverter.GetBytes(value));

    /// <summary>A position in a byte array that refuses to read past the end.</summary>
    private sealed class Cursor
    {
        private readonly byte[] _bytes;
        private readonly string _path;

        public Cursor(byte[] bytes, string path)
            : this(bytes, path, 0, bytes.Length)
        {
        }

        /// <summary>A window on part of the bytes, used for one structure in an array.</summary>
        public Cursor(byte[] bytes, string path, int start, int length)
        {
            _bytes = bytes;
            _path = path;
            _end = checked(start + length);
            Position = start;
        }

        private readonly int _end;

        public string Path => _path;

        public long Position { get; private set; }

        public int Remaining => checked(_end - (int)Position);

        public int Byte()
        {
            Need(1, "a byte");
            return _bytes[Position++];
        }

        public byte[] Bytes(int count)
        {
            if (count < 0) throw new SaveFormatException($"{_path}: a value claims {count} bytes, which cannot be right (offset {Position}).");

            Need(count, $"{count} byte(s)");
            byte[] slice = _bytes.AsSpan(checked((int)Position), count).ToArray();
            Position += count;
            return slice;
        }

        public byte[] Slice(long start, long end) => _bytes.AsSpan(checked((int)start), checked((int)(end - start))).ToArray();

        public byte[] Rest()
        {
            byte[] rest = _bytes.AsSpan(checked((int)Position), Remaining).ToArray();
            Position = _end;
            return rest;
        }

        public int Int32() => BitConverter.ToInt32(Bytes(4), 0);

        public int UInt16() => BitConverter.ToUInt16(Bytes(2), 0);

        public uint UInt32() => BitConverter.ToUInt32(Bytes(4), 0);

        public string Ascii(int count) => Encoding.ASCII.GetString(Bytes(count));

        /// <summary>
        /// The zero bytes between the save class and the first property. One is
        /// skipped only when the four bytes after it are a text length and the text
        /// is printable, so a normal file keeps every byte it has.
        /// </summary>
        public byte[] ZeroPadding()
        {
            var skipped = new List<byte>();

            while (PlausibleText(1) && ByteAt(0) == 0)
            {
                skipped.Add((byte)Byte());
            }

            return skipped.ToArray();
        }

        public string Text()
        {
            int length = Int32();

            if (length == 0) return string.Empty;

            if (length < 0)
            {
                int bytes = checked(-length * 2);

                Need(bytes, $"{bytes} byte(s) of text");
                string wide = Encoding.Unicode.GetString(_bytes, checked((int)Position), bytes);
                Position += bytes;

                return wide.EndsWith('\0') ? wide[..^1] : wide;
            }

            Need(length, $"{length} byte(s) of text");
            int at = checked((int)Position);
            string text = Encoding.ASCII.GetString(_bytes, at, length).TrimEnd('\0');

            if (_bytes[at + length - 1] != 0)
            {
                throw new SaveFormatException($"{_path}: the text at offset {at - 4} does not end where it says it does.");
            }

            Position += length;
            return text;
        }

        private byte ByteAt(int ahead) => Position + ahead < _end ? _bytes[checked((int)Position) + ahead] : (byte)0;

        private bool PlausibleText(int ahead)
        {
            long at = Position + ahead;

            if (at + 4 > _end) return false;

            int length = BitConverter.ToInt32(_bytes, checked((int)at));

            if (length < 1 || length > 512 || at + 4 + length > _end) return false;

            for (int index = 0; index < length - 1; index++)
            {
                byte letter = _bytes[checked((int)at) + 4 + index];

                if (letter < 32 || letter > 126) return false;
            }

            return _bytes[checked((int)at) + 4 + length - 1] == 0;
        }

        private void Need(int count, string what)
        {
            if (count > Remaining)
            {
                throw new SaveFormatException(
                    $"{_path}: the save ends at offset {_end}, but {what} was needed at offset {Position}.");
            }
        }
    }
}
