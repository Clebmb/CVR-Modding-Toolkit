using System.Buffers.Binary;

namespace Cvr.Core.Art;

/// <summary>A PNG that was found inside a package file, with the size its header states.</summary>
public sealed record PngImage(byte[] Bytes, int Width, int Height);

/// <summary>
/// The editor keeps the artist's PNG inside a texture package, after the cooked
/// data. This finds that PNG and cuts it out, so the toolkit can show real art
/// without decoding the cooked texture format. A package with no PNG in it says
/// so; nothing is drawn in its place.
/// </summary>
public static class PngSource
{
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>The first PNG in the file, or null when the file holds none.</summary>
    public static PngImage? Find(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);

        int start = FindSignature(file, 0);

        while (start >= 0)
        {
            if (TryCut(file, start, out PngImage? image))
            {
                return image;
            }

            start = FindSignature(file, start + Signature.Length);
        }

        return null;
    }

    /// <summary>The first PNG in a file, or null when it holds none.</summary>
    public static PngImage? Find(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return Find(File.ReadAllBytes(path));
    }

    /// <summary>The first chunk header after the signature: a length and the name <c>IHDR</c>.</summary>
    private static int FirstChunk(byte[] file, int from)
    {
        for (int index = from; index < from + 8 && index + 8 <= file.Length; index++)
        {
            if (System.Text.Encoding.ASCII.GetString(file, index + 4, 4) == "IHDR")
            {
                return index;
            }
        }

        return from;
    }

    private static int FindSignature(byte[] file, int from)
    {
        for (int index = from; index <= file.Length - Signature.Length; index++)
        {
            if (file[index] == Signature[0] && file.AsSpan(index, Signature.Length).SequenceEqual(Signature))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Walk the chunks from the signature to IEND and rebuild the PNG. An editor wrote three
    /// bytes between the signature and the first chunk in this game's packages, so the first
    /// chunk header is looked for in the eight bytes after the signature, and those bytes are
    /// left out of the PNG that comes out.
    /// </summary>
    private static bool TryCut(byte[] file, int start, out PngImage? image)
    {
        image = null;
        int index = FirstChunk(file, start + Signature.Length);
        int width = 0;
        int height = 0;
        bool first = true;
        var bytes = new List<byte>(Signature);

        while (index + 8 <= file.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(index, 4));

            if (length < 0 || index + 12 + length > file.Length)
            {
                return false;
            }

            string type = System.Text.Encoding.ASCII.GetString(file, index + 4, 4);

            if (first)
            {
                if (type != "IHDR" || length < 13)
                {
                    return false;
                }

                width = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(index + 8, 4));
                height = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(index + 12, 4));

                if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
                {
                    return false;
                }

                first = false;
            }

            int next = index + 12 + length;
            bytes.AddRange(file.AsSpan(index, next - index).ToArray());

            if (type == "IEND")
            {
                image = new PngImage(bytes.ToArray(), width, height);
                return true;
            }

            index = next;
        }

        return false;
    }
}
