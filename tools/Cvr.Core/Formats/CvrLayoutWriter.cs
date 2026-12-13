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
        var seen = new Dictionary<string, int>(count, StringComparer.Ordinal);

        // Encode and check every name before a single byte is placed, so a name
        // the format cannot hold never yields a partial layout.
        for (int index = 0; index < count; index++)
        {
            Room room = layout.Rooms[index];
            names[index] = EncodeName(room, index);

            if (names[index].Length == 0)
            {
                throw new LayoutWriteException(index,
                    $"Cannot write room {index}: it has no name, and the game looks a room up by its name.");
            }

            if (seen.TryGetValue(room.Name, out int first))
            {
                throw new LayoutWriteException(index,
                    $"Cannot write room {index} ('{room.Name}'): record {first} already holds that name, so one of the two could never be reached.");
            }

            seen[room.Name] = index;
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

        // The last word on the output: the file must read back as the layout that
        // was asked for. A record that writes but does not read is not written.
        Layout again = CvrLayoutReader.Read(bytes, "the written layout");

        if (again.RoomCount != count)
        {
            throw new LayoutWriteException(0,
                $"The written layout holds {again.RoomCount} rooms and {count} were asked for, so nothing was written.");
        }

        for (int index = 0; index < count; index++)
        {
            Room asked = layout.Rooms[index];
            Room written = again.Rooms[index];

            if (asked.Name != written.Name || asked.X != written.X || asked.Z != written.Z || asked.SaveRoom != written.SaveRoom)
            {
                throw new LayoutWriteException(written.OffsetInFile,
                    $"Room {index} ('{asked.Name}') would not read back as it was asked for, so nothing was written.");
            }
        }

        return bytes;
    }

    /// <summary>
    /// The same layout with one room at a new place. Offsets are recomputed for the
    /// whole file, and a name that is not there, or is there twice, is refused.
    /// </summary>
    public static Layout Move(Layout layout, string room, int x, int z)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentException.ThrowIfNullOrWhiteSpace(room);

        int first = -1;
        int found = 0;

        for (int index = 0; index < layout.Rooms.Count; index++)
        {
            if (string.Equals(layout.Rooms[index].Name, room, StringComparison.Ordinal))
            {
                if (first < 0)
                {
                    first = index;
                }

                found++;
            }
        }

        if (found == 0)
        {
            throw new LayoutWriteException(-1,
                $"The layout holds no room named '{room}', so nothing was moved.");
        }

        if (found > 1)
        {
            throw new LayoutWriteException(-1,
                $"The layout holds {found} rooms named '{room}', so which one to move is not clear and nothing was moved.");
        }

        var rooms = new List<Room>(layout.Rooms.Count);
        int offset = CvrLayoutReader.HeaderLength;

        for (int index = 0; index < layout.Rooms.Count; index++)
        {
            Room current = layout.Rooms[index];
            Room placed = index == first ? new Room(current.Name, x, z, current.SaveRoom, offset) : new Room(current.Name, current.X, current.Z, current.SaveRoom, offset);
            rooms.Add(placed);
            offset += RecordLength(Encoding.ASCII.GetByteCount(placed.Name));
        }

        return new Layout(layout.SourcePath, offset, rooms);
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
