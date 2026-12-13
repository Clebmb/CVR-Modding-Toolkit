namespace Cvr.Core.Art;

using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

/// <summary>A flipbook that cannot be read. The message is shown as it is.</summary>
public sealed class FlipbookException : Exception
{
    public FlipbookException(string message) : base(message) { }
}

/// <summary>One frame of a flipbook: the sprite it shows and how long it runs.</summary>
public sealed record FlipFrame(int Index, string Sprite, int FrameRun, string SpritePath);

/// <summary>One flipbook: its frames, its rate and whether its pixels can be read.</summary>
public sealed record FlipbookReport(
    string Name,
    string Path,
    long Bytes,
    IReadOnlyList<FlipFrame> Frames,
    double FramesPerSecond,
    bool RateStated,
    string Sheet,
    string Pixels,
    int Milliseconds);

/// <summary>
/// Reads a PaperFlipbook: its keyframes, each naming a PaperSprite, and the sheet
/// behind the first sprite. The frames are reachable; the pixels of a sprite are
/// Oodle-compressed, so this build says so instead of drawing them.
/// </summary>
public static class Flipbooks
{
    /// <summary>The prefix of a flipbook package.</summary>
    public const string Prefix = "FB_";

    /// <summary>Every flipbook of the game, by name, in order.</summary>
    public static IReadOnlyList<string> Names(string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);
        string content = System.IO.Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new FlipbookException($"the game has no Content folder at '{content}', so no flipbook was read.");
        }

        return Directory.EnumerateFiles(content, Prefix + "*.uasset", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null)
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The path of one flipbook, or a sentence that names the ones that exist.</summary>
    public static string PathOf(string gameFolder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string content = System.IO.Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new FlipbookException($"the game has no Content folder at '{content}', so no flipbook was read.");
        }

        string[] matches = Directory.EnumerateFiles(content, name + ".uasset", SearchOption.AllDirectories).ToArray();

        return matches.Length switch
        {
            0 => throw new FlipbookException($"the game has no flipbook named '{name}': there is no file of that name under Content."),
            > 1 => throw new FlipbookException($"the name '{name}' is on {matches.Length} files, so the flipbook was not guessed: {string.Join(", ", matches)}"),
            _ => matches[0],
        };
    }

    /// <summary>One flipbook, read from its package.</summary>
    public static FlipbookReport Read(string gameFolder, string name)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string path = PathOf(gameFolder, name);
        byte[] file = File.ReadAllBytes(path);
        UAsset asset = Load(path, file);

        NormalExport flipbook = asset.Exports
            .OfType<NormalExport>()
            .FirstOrDefault(export => export.GetExportClassType().ToString() == "PaperFlipbook")
            ?? throw new FlipbookException($"'{name}.uasset' holds no PaperFlipbook export, so nothing was read. Its exports are: {string.Join(", ", asset.Exports.Select(item => item.GetExportClassType().ToString()).Distinct())}.");

        ArrayPropertyData? keyFrames = flipbook.Data?.OfType<ArrayPropertyData>().FirstOrDefault(property => property.Name.ToString() == "KeyFrames");

        if (keyFrames is null)
        {
            throw new FlipbookException($"'{name}.uasset' holds no keyframes, so it has no frame to show.");
        }

        var frames = new List<FlipFrame>();
        int index = 0;

        foreach (var item in keyFrames.Value.OfType<StructPropertyData>())
        {
            index++;

            // A keyframe holds the sprite link and the run length side by side.
            ObjectPropertyData? link = item.Value?.OfType<ObjectPropertyData>().FirstOrDefault(field => field.Name.ToString() == "Sprite");
            int property = link?.Value.Index ?? 0;
            string spriteName = NameOf(asset, property);
            string spritePath = PackageOf(asset, property);

            int run = item.Value?.OfType<IntPropertyData>().FirstOrDefault(field => field.Name.ToString() == "FrameRun")?.Value ?? 1;
            frames.Add(new FlipFrame(index, spriteName, run, spritePath));
        }

        FloatPropertyData? rate = flipbook.Data?.OfType<FloatPropertyData>().FirstOrDefault(property => property.Name.ToString() == "FramesPerSecond");
        (string sheet, string pixels) = SheetOf(asset, gameFolder, frames);
        watch.Stop();

        return new FlipbookReport(
            name,
            path,
            file.LongLength,
            frames,
            rate?.Value ?? 0,
            rate is not null,
            sheet,
            pixels,
            (int)watch.ElapsedMilliseconds);
    }

    /// <summary>The sheet behind the first frame's sprite, and whether it holds a PNG.</summary>
    private static (string Sheet, string Pixels) SheetOf(UAsset flipbook, string gameFolder, IReadOnlyList<FlipFrame> frames)
    {
        if (frames.Count == 0 || frames[0].SpritePath.Length == 0)
        {
            return (string.Empty, "the first frame names no sprite, so there is no sheet to look for.");
        }

        string sprite = AssetPath(frames[0].SpritePath, gameFolder);

        if (!File.Exists(sprite))
        {
            return (frames[0].SpritePath, $"the game has no sprite package at '{sprite}', so no sheet was read.");
        }

        try
        {
            byte[] spriteFile = System.IO.File.ReadAllBytes(sprite);
            UAsset package = Load(sprite, spriteFile);
            // The texture import names its own package, which can sit beside the sprite folder.
            int textureIndex = Enumerable.Range(0, package.Imports.Count)
                .Select(position => -position - 1)
                .FirstOrDefault(index => package.Imports[-index - 1].ClassName?.ToString() == "Texture2D", int.MinValue);

            if (textureIndex == int.MinValue)
            {
                return (frames[0].SpritePath, "the sprite names no texture, so there is no sheet to read.");
            }

            string texture = package.Imports[-textureIndex - 1].ObjectName.ToString();
            string sheet = AssetPath(PackageOf(package, textureIndex), gameFolder);

            if (sheet.Length == 0 || !File.Exists(sheet))
            {
                return (texture, $"the sprite names {texture}, and there is no file at '{(sheet.Length > 0 ? sheet : texture)}' for it.");
            }

            PngImage? png = PngSource.Find(sheet);

            return png is not null
                ? (texture, $"the sheet {texture} holds a PNG of {png.Width} × {png.Height}, so its pixels are reachable.")
                : (texture, $"the sheet {texture} keeps no PNG the editor saved, and its pixels are compressed with Oodle Texture: the frames show their names and their run lengths here, and no box is drawn for the picture. The game keeps that decoder inside its own executable and exports none of it, so no decoder can be added.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NullReferenceException)
        {
            return (frames[0].SpritePath, $"{frames[0].SpritePath} could not be read: {error.Message}");
        }
    }

    /// <summary><c>/Game/A/B/SP_X</c> is <c>&lt;game&gt;/Content/A/B/SP_X.uasset</c>.</summary>
    private static string AssetPath(string package, string gameFolder)
    {
        if (!package.StartsWith("/Game/", StringComparison.Ordinal) || package.Length <= "/Game/".Length) return string.Empty;

        string relative = package["/Game/".Length..];
        return Path.Combine(gameFolder, "Content", relative.Replace('/', Path.DirectorySeparatorChar) + ".uasset");
    }

    /// <summary>The object name a package index names, or empty for none.</summary>
    private static string NameOf(UAsset asset, int index)
    {
        if (index > 0 && index <= asset.Exports.Count) return asset.Exports[index - 1].ObjectName.ToString();

        if (index < 0 && -index <= asset.Imports.Count) return asset.Imports[-index - 1].ObjectName.ToString();

        return string.Empty;
    }

    /// <summary>The package a sprite import sits in, as <c>/Game/…</c>.</summary>
    private static string PackageOf(UAsset asset, int index)
    {
        if (index >= 0 || -index > asset.Imports.Count) return string.Empty;

        var import = asset.Imports[-index - 1];
        int outer = import.OuterIndex.Index;

        // A sprite import sits in the package import; its name is the asset path.
        if (outer < 0 && -outer <= asset.Imports.Count)
        {
            string name = asset.Imports[-outer - 1].ObjectName.ToString();
            return name.StartsWith("/Game/", StringComparison.Ordinal) ? name : string.Empty;
        }

        return string.Empty;
    }

    private static UAsset Load(string path, byte[] file)
    {
        try
        {
            return new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error)
        {
            throw new FlipbookException($"'{Path.GetFileName(path)}' ({file.Length} bytes) is not a package this build can open: {error.Message}");
        }
    }
}
