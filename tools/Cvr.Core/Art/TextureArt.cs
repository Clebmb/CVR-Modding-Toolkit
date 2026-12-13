using System.Buffers.Binary;

namespace Cvr.Core.Art;

/// <summary>One texture of a source project: its file, its size, and whether it keeps a PNG.</summary>
public sealed record SourceTexture(
    string RelativePath,
    string Name,
    long Bytes,
    bool HasPng,
    int Width,
    int Height,
    string Folder)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Describe() => HasPng
        ? $"{Name}: {Width} × {Height}, {Bytes} bytes, keeps a PNG"
        : $"{Name}: {Bytes} bytes, keeps no PNG";
}

/// <summary>What a replace did, and the three checks it made.</summary>
public sealed record TextureReplaceResult(
    string Output,
    string RelativePath,
    int BytesBefore,
    int BytesAfter,
    int Width,
    int Height,
    long PngBefore,
    long PngAfter,
    bool SameSize,
    bool RestUnchanged,
    bool ReadsBack,
    string Sha256)
{
    /// <summary>True when every check passed.</summary>
    public bool Proven => SameSize && RestUnchanged && ReadsBack;

    /// <summary>One line for the page or the terminal.</summary>
    public string Summary() => Proven
        ? $"{RelativePath}: PNG {PngBefore} → {PngAfter} bytes at the same size, the rest of the file unchanged, read back"
        : $"{RelativePath}: not proven — same size {SameSize}, rest unchanged {RestUnchanged}, read back {ReadsBack}";
}

/// <summary>
/// The art of the source project. A texture there keeps the artist's PNG inside the
/// package, after the cooked data, when the editor saved one. This finds that PNG and
/// cuts it out, and it replaces one with a same-size PNG in a copy, so a picture can be
/// seen and changed without decoding the compressed pixels the shipped build holds.
/// </summary>
public static class TextureArt
{
    /// <summary>The sentence a texture without a PNG gets, and the reason behind it.</summary>
    public const string NoPngReason =
        "keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture. The game keeps that decoder inside its own executable and exports none of it, so this build decodes no image from it and no decoder can be added.";

    /// <summary>Every texture of a source project, with whether it keeps a PNG.</summary>
    public static IReadOnlyList<SourceTexture> Scan(string gameFolder, string? folder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = System.IO.Path.Combine(System.IO.Path.GetFullPath(gameFolder), "Content");
        string start = folder is null || folder.Length == 0 ? root : System.IO.Path.Combine(root, folder.Replace('/', System.IO.Path.DirectorySeparatorChar));

        if (!Directory.Exists(start))
        {
            throw new DirectoryNotFoundException($"there is no folder at '{start}'.");
        }

        var found = new List<SourceTexture>();

        foreach (string path in Directory.EnumerateFiles(start, "*.uasset", SearchOption.AllDirectories))
        {
            string relative = System.IO.Path.GetRelativePath(root, path).Replace(System.IO.Path.DirectorySeparatorChar, '/');

            if (!IsTexture(relative))
            {
                continue;
            }

            var file = new FileInfo(path);
            PngImage? png = null;

            try
            {
                png = PngSource.Find(File.ReadAllBytes(path));
            }
            catch (IOException)
            {
                // A file that cannot be read is listed without a PNG and with its size.
            }

            found.Add(new SourceTexture(
                relative,
                System.IO.Path.GetFileNameWithoutExtension(path),
                file.Length,
                png is not null,
                png?.Width ?? 0,
                png?.Height ?? 0,
                System.IO.Path.GetDirectoryName(relative)?.Replace(System.IO.Path.DirectorySeparatorChar, '/') ?? string.Empty));
        }

        return found.OrderBy(texture => texture.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>The PNG one texture keeps, or a refusal that says why it has none.</summary>
    public static PngImage Read(string gameFolder, string relativePath)
    {
        string path = PathOf(gameFolder, relativePath);
        PngImage? png = PngSource.Find(File.ReadAllBytes(path));

        return png ?? throw new InvalidDataException($"'{relativePath}' {NoPngReason}");
    }

    /// <summary>
    /// Put a PNG of the same size into a copy of one texture, in place of the PNG it keeps.
    /// It refuses a different size, and it checks the copy three ways: the same PNG size in
    /// the file, every other byte unchanged, and the new PNG read back from the copy.
    /// </summary>
    public static TextureReplaceResult Replace(string gameFolder, string relativePath, byte[] png, string output)
    {
        ArgumentNullException.ThrowIfNull(png);

        string path = PathOf(gameFolder, relativePath);
        byte[] before = File.ReadAllBytes(path);
        PngImage? old = PngSource.Find(before)
            ?? throw new InvalidDataException($"'{relativePath}' {NoPngReason}");

        PngImage? replacement = PngSource.Find(png)
            ?? throw new InvalidDataException("the picture given is not a PNG, so nothing was written.");

        if (replacement.Width != old.Width || replacement.Height != old.Height)
        {
            throw new InvalidDataException(
                $"'{relativePath}' keeps a {old.Width} × {old.Height} PNG, and the picture given is {replacement.Width} × {replacement.Height}; a texture is replaced at the same size, so nothing was written.");
        }

        int start = IndexOf(before, old.Bytes);
        byte[] after = [.. before.AsSpan(0, start), .. replacement.Bytes, .. before.AsSpan(start + old.Bytes.Length)];

        string target = System.IO.Path.GetFullPath(output);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, after);

        byte[] written = File.ReadAllBytes(target);
        PngImage? back = PngSource.Find(written);

        bool sameSize = written.Length == before.Length - old.Bytes.Length + replacement.Bytes.Length;
        bool restUnchanged = written.AsSpan(0, start).SequenceEqual(before.AsSpan(0, start))
            && written.AsSpan(start + replacement.Bytes.Length).SequenceEqual(before.AsSpan(start + old.Bytes.Length));
        bool readsBack = back is not null && back.Bytes.AsSpan().SequenceEqual(replacement.Bytes);

        return new TextureReplaceResult(
            target,
            relativePath,
            before.Length,
            written.Length,
            replacement.Width,
            replacement.Height,
            old.Bytes.Length,
            replacement.Bytes.Length,
            sameSize,
            restUnchanged,
            readsBack,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(written)).ToLowerInvariant());
    }

    /// <summary>True when a path inside Content is a texture: under a Texture folder, or named TEX_.</summary>
    public static bool IsTexture(string relativePath) =>
        relativePath.Contains("/Texture/", StringComparison.OrdinalIgnoreCase)
        || System.IO.Path.GetFileNameWithoutExtension(relativePath).StartsWith("TEX_", StringComparison.OrdinalIgnoreCase);

    /// <summary>The full path of one texture, checked to live under Content.</summary>
    private static string PathOf(string gameFolder, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        string root = System.IO.Path.Combine(System.IO.Path.GetFullPath(gameFolder), "Content");
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar)));

        if (!path.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relativePath}' is not inside the project's Content folder.");
        }

        return File.Exists(path) ? path : throw new FileNotFoundException($"there is no texture at '{path}'.", path);
    }

    private static int IndexOf(byte[] file, byte[] part)
    {
        for (int index = 0; index <= file.Length - part.Length; index++)
        {
            if (file.AsSpan(index, part.Length).SequenceEqual(part))
            {
                return index;
            }
        }

        throw new InvalidDataException("the PNG this file keeps could not be found again, so nothing was written.");
    }
}
