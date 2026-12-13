namespace Cvr.Core.Saves;

using System.Text;

/// <summary>
/// One entry of the item lists, read from the bytes: a tag named <c>ItemName_n_GUID</c>,
/// a <c>NameProperty</c> tag, then the name it holds, then a <c>None</c> terminator. The
/// entry is found by its own tag and its own terminator, not by a header size that this
/// build reads wrong.
/// </summary>
internal static class SaveEntryWalk
{
    private static readonly byte[] None = { 0x05, 0x00, 0x00, 0x00, 0x4E, 0x6F, 0x6E, 0x65, 0x00 };

    public sealed record Walk(int Start, int End, int ValueStart, int ValueLength, string Name)
    {
        public int ValueEnd => ValueStart + ValueLength;
    }

    /// <summary>Every entry of a list value, or a save refusal that says where it stopped.</summary>
    public static List<Walk> Entries(byte[] value, string list)
    {
        var starts = new List<int>();

        for (int at = 4; at + 17 < value.Length; at++)
        {
            if (value[at] != 0x2C || value[at + 1] != 0 || value[at + 2] != 0 || value[at + 3] != 0) continue;

            if (Encoding.ASCII.GetString(value, at + 4, 9) == "ItemName_") starts.Add(at);
        }

        if (starts.Count == 0)
        {
            throw new SaveEditException($"{list} holds no entry this build can read, so nothing was written.");
        }

        var walks = new List<Walk>();

        for (int i = 0; i < starts.Count; i++)
        {
            int start = starts[i];
            int end = i + 1 < starts.Count ? starts[i + 1] : value.Length;
            int noneAt = Last(value, None, start, end);

            if (noneAt < 0)
            {
                throw new SaveEditException($"{list} entry {i} has no end marker this build can read, so nothing was written.");
            }

            int valueStart = -1;
            int valueLength = 0;

            for (int at = start; at < noneAt; at++)
            {
                int length = BitConverter.ToInt32(value, at);

                if (length < 2 || length > 400) continue;
                if (at + 4 + length != noneAt) continue;

                valueStart = at;
                valueLength = length;
                break;
            }

            if (valueStart < 0)
            {
                throw new SaveEditException($"{list} entry {i} has no name this build can place, so nothing was written.");
            }

            walks.Add(new Walk(start, end, valueStart, valueLength, Text(value, valueStart, valueLength)));
        }

        return walks;
    }

    /// <summary>The same entry bytes, with the name it holds replaced.</summary>
    public static byte[] With(Walk walk, byte[] entry, string name)
    {
        byte[] text = Encoding.ASCII.GetBytes(name);

        if (text.Any(item => item == 0))
        {
            throw new SaveEditException($"'{name}' holds a byte this build cannot write into a name.");
        }

        var output = new List<byte>(entry.Length + text.Length);
        int offset = walk.ValueStart - walk.Start;

        output.AddRange(entry.AsSpan(0, offset).ToArray());
        output.AddRange(BitConverter.GetBytes(text.Length + 1));
        output.AddRange(text);
        output.Add(0);
        output.AddRange(entry.AsSpan(offset + walk.ValueLength).ToArray());

        return output.ToArray();
    }

    private static string Text(byte[] value, int at, int length) =>
        Encoding.ASCII.GetString(value, at + 4, Math.Max(0, length - 1));

    private static int Last(byte[] value, byte[] find, int from, int to)
    {
        for (int at = to - find.Length; at >= from; at--)
        {
            if (value.AsSpan(at, find.Length).SequenceEqual(find)) return at;
        }

        return -1;
    }
}
