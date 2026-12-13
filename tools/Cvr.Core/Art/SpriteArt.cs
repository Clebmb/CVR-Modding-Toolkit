using SkiaSharp;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Art;

/// <summary>
/// The image an actor class draws: its blueprint names a sprite, the sprite names
/// a texture, and a texture keeps a PNG only when the editor saved one. A class
/// with no such image keeps the reason, so the page can say which class has art
/// and which has none.
/// </summary>
public sealed record ActorSprite(
    string Class,
    string Texture,
    int Width,
    int Height,
    string? Image,
    string Reason)
{
    /// <summary>True when the class has a pixel image the page can draw.</summary>
    public bool Ready => Image is not null;
}

/// <summary>Finds the image behind one actor class, three packages deep at most.</summary>
public static class SpriteArt
{
    /// <summary>Read the image of one actor class, from inside one room map.</summary>
    public static ActorSprite Resolve(string roomPath, string actorClass, string gameFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorClass);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string? classPackage = ClassPackage(roomPath, actorClass);

        if (classPackage is null)
        {
            return new ActorSprite(actorClass, string.Empty, 0, 0, null, "the room names no package for this class");
        }

        if (!classPackage.StartsWith("/Game/", StringComparison.Ordinal))
        {
            return new ActorSprite(actorClass, string.Empty, 0, 0, null, "it is an engine class, so it has no sprite in the game's content");
        }

        string blueprintPath = AssetPath(classPackage, gameFolder);

        if (!File.Exists(blueprintPath))
        {
            return new ActorSprite(actorClass, string.Empty, 0, 0, null, $"the game has no asset at Content/{classPackage["/Game/".Length..]}.uasset");
        }

        ActorSprite? direct = FromTexture(actorClass, classPackage, blueprintPath, out string directReason);

        if (direct is not null)
        {
            return direct;
        }

        foreach (string sprite in Sprites(blueprintPath, gameFolder))
        {
            string spritePath = AssetPath(sprite, gameFolder);

            if (!File.Exists(spritePath))
            {
                continue;
            }

            foreach (string texture in Textures(spritePath))
            {
                ActorSprite? found = FromTexture(actorClass, texture, AssetPath(texture, gameFolder), out _);

                if (found is not null)
                {
                    return found;
                }
            }
        }

        return new ActorSprite(actorClass, string.Empty, 0, 0, null, directReason);
    }

    /// <summary>The PNG of one texture package, decoded once, or null with the reason.</summary>
    private static ActorSprite? FromTexture(string actorClass, string texturePackage, string texturePath, out string reason)
    {
        reason = "its textures are compressed with Oodle, and the game keeps that decoder inside its own executable, so this build decodes no image from them";

        if (!File.Exists(texturePath))
        {
            reason = $"the game has no texture at Content/{texturePackage["/Game/".Length..]}.uasset";
            return null;
        }

        PngImage? png = PngSource.Find(texturePath);

        if (png is null)
        {
            return null;
        }

        try
        {
            using SKBitmap sheet = SKBitmap.Decode(png.Bytes)
                ?? throw new InvalidOperationException("the PNG does not decode");

            return new ActorSprite(actorClass, texturePackage, sheet.Width, sheet.Height, Convert.ToBase64String(png.Bytes), string.Empty);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            reason = error.Message;
            return null;
        }
    }

    /// <summary>The package that holds the actor's class, by walking the room's imports.</summary>
    private static string? ClassPackage(string roomPath, string actorClass)
    {
        UAsset map;

        try
        {
            map = new(roomPath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error) when (error is IOException or ArgumentException)
        {
            return null;
        }

        foreach (NormalExport export in map.Exports.OfType<NormalExport>())
        {
            string name = export.ObjectName.ToString();

            if (!string.Equals(name, actorClass, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(export.GetExportClassType().ToString(), actorClass, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (export.ClassIndex.Index >= 0)
            {
                continue;
            }

            int position = -export.ClassIndex.Index - 1;

            if (position < 0 || position >= map.Imports.Count)
            {
                continue;
            }

            string? package = PackageOf(map, map.Imports[position]);

            if (package is not null)
            {
                return package;
            }
        }

        // No actor of that class: the class may still be a name the map imports.
        foreach (Import import in map.Imports)
        {
            string? name = import.ObjectName?.ToString();

            if (name is null || !name.EndsWith(actorClass, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? package = PackageOf(map, import);

            if (package is not null)
            {
                return package;
            }
        }

        return null;
    }

    /// <summary>The sprite packages a blueprint names.</summary>
    private static List<string> Sprites(string packagePath, string gameFolder)
    {
        var sprites = new List<string>();

        foreach (string package in Packages(packagePath))
        {
            string name = package[(package.LastIndexOf('/') + 1)..];

            bool sprite = package.Contains("/Sprite/", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("SP_", StringComparison.Ordinal)
                || name.StartsWith("FB_", StringComparison.Ordinal);

            if (sprite)
            {
                sprites.Add(package);
            }
        }

        return sprites;
    }

    /// <summary>The texture packages a sprite names.</summary>
    private static List<string> Textures(string packagePath) =>
        Packages(packagePath)
            .Where(package => package.Contains("/Texture/", StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>Every game package one asset imports.</summary>
    private static List<string> Packages(string packagePath)
    {
        var packages = new List<string>();

        UAsset asset;

        try
        {
            asset = new(packagePath, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);
        }
        catch (Exception error) when (error is IOException or ArgumentException)
        {
            return packages;
        }

        foreach (Import import in asset.Imports)
        {
            string? package = PackageOf(asset, import);

            if (package is not null && package.StartsWith("/Game/", StringComparison.Ordinal) && !packages.Contains(package, StringComparer.Ordinal))
            {
                packages.Add(package);
            }
        }

        return packages;
    }

    /// <summary>The package an import lives in, by walking its outer chain.</summary>
    private static string? PackageOf(UAsset asset, Import import)
    {
        FPackageIndex? outer = import.OuterIndex;
        int guard = 0;

        while (outer is not null && guard++ < 16)
        {
            int index = outer.Index;

            if (index >= 0)
            {
                return null;
            }

            int position = -index - 1;

            if (position < 0 || position >= asset.Imports.Count)
            {
                return null;
            }

            Import parent = asset.Imports[position];
            string? name = parent.ObjectName?.ToString();

            if (parent.ClassName?.ToString() == "Package" && name is not null)
            {
                return name;
            }

            outer = parent.OuterIndex;
        }

        return null;
    }

    private static string AssetPath(string package, string gameFolder)
    {
        string relative = package["/Game/".Length..];
        return System.IO.Path.Combine(gameFolder, "Content", relative.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".uasset");
    }
}
