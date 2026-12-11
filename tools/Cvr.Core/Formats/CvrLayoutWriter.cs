using System.Buffers.Binary;
using System.Text;
using Cvr.Core.Model;

namespace Cvr.Core.Formats;

/// <summary>
/// Writes a run layout file. The output is the header followed by one record per
/// room, in list order, and nothing else: no count, no checksum, no trailing
/// newline. Reading a file and writing it back gives the same bytes.
/// </summary>
public static class CvrLayoutWriter
{
    /// <summary>The format stores the name length in one byte.</summary>
    public const int MaxNameBytes = 255;

    /// <summary>Length of one record with a name of the given byte length.</summary>
    public static int RecordLength(int nameBytes) => 1 + nameBytes + 4 + 4 + 1;

    public static byte[] Write(Layout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        int count = layout.Rooms.Count;
        var names = new byte[count][];
        int length = CvrLayoutReader.HeaderLength;

        // Encode and check every name before a single byte is placed, so a name
        // the format cannot hold never yields a partial layout.
        for (int index = 0; index < count; index++)
        {
            names[index] = EncodeName(layout.Rooms[index], index);
            length += RecordLength(names[index].Length);
        }

        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(CvrLayoutReader.Magic).CopyTo(bytes, 0);

        int offset = CvrLayoutReader.HeaderLength;

        for (int index = 0; index < count; index++)
        {
            Room room = layout.Rooms[index];
            byte[] name = names[index];

            bytes[offset] = (byte)name.Length;
            offset++;
            name.CopyTo(bytes, offset);
            offset += name.Length;

            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(offset, 4), room.X);
            offset += 4;

            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(offset, 4), room.Z);
            offset += 4;

            bytes[offset] = room.SaveRoom ? (byte)1 : (byte)0;
            offset++;
        }

        return bytes;
    }

    /// <summary>
    /// Writes to the path it is given and to no other path. There is no default
    /// output and no side file.
    /// </summary>
    public static void Write(Layout layout, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        byte[] bytes = Write(layout);
        File.WriteAllBytes(path, bytes);
    }

    private static byte[] EncodeName(Room room, int index)
    {
        string name = room.Name ?? string.Empty;

        if (name.Length > MaxNameBytes)
        {
            throw new LayoutWriteException(index,
                $"Cannot write room {index}: its name is {name.Length} bytes long and the format allows {MaxNameBytes}.");
        }

        foreach (char character in name)
        {
            if (character > 0x7F)
            {
                throw new LayoutWriteException(index,
                    $"Cannot write room {index} ('{name}'): the format holds ASCII names only, and this name has '\\u{(int)character:X4}'.");
            }
        }

        return Encoding.ASCII.GetBytes(name);
    }
}
