using System.Buffers.Binary;
using System.Text;
using Cvr.Core.Model;

namespace Cvr.Core.Formats;

/// <summary>
/// Reads a run layout file (<c>.cvr</c>): the 6 byte header <c>CVRMAP</c>, then
/// records of a length prefixed room name, a big-endian X, a big-endian Z and a
/// save room flag. There is no count and no terminator, so the file ends where
/// the records end.
/// </summary>
public static class CvrLayoutReader
{
    public const string Magic = "CVRMAP";

    public const int HeaderLength = 6;

    private static readonly byte[] HeaderBytes = Encoding.ASCII.GetBytes(Magic);

    public static Layout Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        byte[] bytes = File.ReadAllBytes(path);
        return Read(bytes, path);
    }

    public static Layout Read(ReadOnlySpan<byte> bytes, string sourceName)
    {
        if (bytes.Length < HeaderLength)
        {
            throw new LayoutFormatException(0,
                $"'{sourceName}' is not a run layout: it is {bytes.Length} bytes long and the header '{Magic}' needs {HeaderLength}.");
        }

        if (!bytes[..HeaderLength].SequenceEqual(HeaderBytes))
        {
            throw new LayoutFormatException(0,
                $"'{sourceName}' is not a run layout: expected the header '{Magic}' at offset 0, found '{Describe(bytes[..HeaderLength])}'.");
        }

        // A record is at least 12 bytes (name length, one name byte, X, Z, save),
        // so this is an upper bound and keeps the usual case to one allocation.
        var rooms = new List<Room>(bytes.Length / 12 + 1);
        int offset = HeaderLength;

        while (offset < bytes.Length)
        {
            int recordStart = offset;
            int nameLength = bytes[offset];
            int recordLength = 1 + nameLength + 4 + 4 + 1;

            if (offset + recordLength > bytes.Length)
            {
                throw new LayoutFormatException(recordStart,
                    $"'{sourceName}' is cut short at offset {recordStart}: the record there needs {recordLength} bytes and only {bytes.Length - recordStart} are left.");
            }

            ReadOnlySpan<byte> nameBytes = bytes.Slice(offset + 1, nameLength);
            int nonAscii = nameBytes.IndexOfAnyInRange((byte)0x80, (byte)0xFF);
            if (nonAscii >= 0)
            {
                throw new LayoutFormatException(offset + 1 + nonAscii,
                    $"'{sourceName}' has a byte outside ASCII in a room name at offset {offset + 1 + nonAscii}: the format holds ASCII names only.");
            }

            string name = Encoding.ASCII.GetString(nameBytes);
            offset += 1 + nameLength;

            int x = BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]);
            offset += 4;

            int z = BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]);
            offset += 4;

            bool saveRoom = bytes[offset] != 0;
            offset += 1;

            rooms.Add(new Room(name, x, z, saveRoom, recordStart));
        }

        return new Layout(sourceName, bytes.Length, rooms);
    }

    private static string Describe(ReadOnlySpan<byte> bytes)
    {
        Span<char> text = stackalloc char[bytes.Length];
        for (int index = 0; index < bytes.Length; index++)
        {
            byte value = bytes[index];
            text[index] = value is >= 0x20 and < 0x7F ? (char)value : '?';
        }

        return new string(text);
    }
}
