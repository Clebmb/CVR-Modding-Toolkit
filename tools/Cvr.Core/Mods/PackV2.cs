namespace Cvr.Core.Mods;

using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>One typed part of a mod: a layout, a table row, a string or a piece of art.</summary>
public sealed record PackPart(string Kind, string Name, string Path, long Bytes, string Sha256);

/// <summary>A part as the mod folder declares it, before its bytes are hashed.</summary>
public sealed record PackClaim(string Kind, string Name, string Path);

/// <summary>The parts a mod says it carries.</summary>
public sealed record PackClaims(IReadOnlyList<PackClaim> Parts);

/// <summary>A pack that was written or read: what it holds, and the hash of the archive.</summary>
public sealed record PackV2Result(
    string Path,
    long Bytes,
    string Sha256,
    ModManifest Manifest,
    IReadOnlyList<PackPart> Parts,
    int Milliseconds)
{
    public string Summary() => $"{(Path.Length > 0 ? System.IO.Path.GetFileName(Path) : "folder")}: {Manifest.Files.Count} file(s), {Parts.Count} part(s), {Bytes} bytes";
}

/// <summary>
/// Pack v2: the same archive as pack v1, plus <c>parts.json</c>, which says what each
/// file is for — a layout, a table row, a string or a piece of art — with its size and
/// hash. A part must name a file the manifest already lists, so the file list stays the
/// one place a pack says what it holds. Reading a pack back gives the same two lists,
/// and <see cref="SameFiles"/> compares them.
/// </summary>
public static class PackV2
{
    /// <summary>The parts file inside a mod folder and inside an archive.</summary>
    public const string PartsName = "parts.json";

    /// <summary>The kinds of part this build writes.</summary>
    public static readonly IReadOnlyList<string> Kinds = new[] { "layout", "table", "string", "art" };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Write one archive from a folder that holds <c>mod.json</c> and <c>parts.json</c>.</summary>
    public static PackV2Result Pack(string folder, string output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string root = System.IO.Path.GetFullPath(folder);

        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"there is no mod folder at '{root}', so nothing was packed.");
        }

        string partsPath = System.IO.Path.Combine(root, PartsName);

        if (!File.Exists(partsPath))
        {
            throw new FileNotFoundException($"the mod folder holds no {PartsName}, so there is no part to pack.", partsPath);
        }

        ModManifest declared = ModPack.Read(root);
        PackClaims claims = Claims(File.ReadAllBytes(partsPath), partsPath);

        if (claims.Parts.Count == 0)
        {
            throw new InvalidDataException($"{PartsName} names no part, so the pack would say nothing about its files.");
        }

        var listed = declared.Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var parts = new List<PackPart>();

        foreach (PackClaim claim in claims.Parts)
        {
            string kind = claim.Kind.Trim().ToLowerInvariant();

            if (!Kinds.Contains(kind, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"'{claim.Kind}' is not a part kind; use {string.Join(", ", Kinds)}.");
            }

            if (!names.Add(claim.Name))
            {
                throw new InvalidDataException($"two parts are called '{claim.Name}', so a reader could not tell them apart.");
            }

            if (!listed.Contains(claim.Path))
            {
                throw new InvalidDataException($"the part '{claim.Name}' names '{claim.Path}', and {ModPack.ManifestName} does not list that file.");
            }

            string path = System.IO.Path.Combine(root, claim.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));

            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"the part '{claim.Name}' names '{claim.Path}', and the folder has no such file.", path);
            }

            byte[] bytes = File.ReadAllBytes(path);
            parts.Add(new PackPart(kind, claim.Name, claim.Path, bytes.Length, ModPack.Hash(bytes)));
        }

        // The manifest is written with the sizes and hashes of this folder, not the ones
        // the mod folder happened to carry.
        var files = new List<ModFile>();

        foreach (ModFile file in declared.Files)
        {
            string path = System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
            byte[] bytes = File.ReadAllBytes(path);
            files.Add(new ModFile(file.Path, bytes.Length, ModPack.Hash(bytes)));
        }

        var manifest = declared with { Files = files };
        string target = System.IO.Path.GetFullPath(output);

        if (!target.EndsWith(ModPack.Extension, StringComparison.OrdinalIgnoreCase)) target += ModPack.Extension;

        string? parent = System.IO.Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        string temporary = target + ".packing";

        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                Write(archive, ModPack.ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, Json));
                Write(archive, PartsName, JsonSerializer.SerializeToUtf8Bytes(new PackClaims(parts.Select(part => new PackClaim(part.Kind, part.Name, part.Path)).ToArray()), Json));

                foreach (ModFile file in files)
                {
                    string path = System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
                    Write(archive, file.Path, File.ReadAllBytes(path));
                }
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        watch.Stop();

        byte[] packed = File.ReadAllBytes(target);
        PackV2Result written = new(target, packed.Length, ModPack.Hash(packed), manifest, parts, (int)watch.ElapsedMilliseconds);

        // Read the archive back at once: a pack that cannot be read is not a pack.
        PackV2Result read = Read(target);

        if (!SameFiles(written, read))
        {
            throw new InvalidDataException($"'{System.IO.Path.GetFileName(target)}' was written, and the read back does not match what was packed.");
        }

        return read;
    }

    /// <summary>Read an archive back, with its manifest, its parts and every hash.</summary>
    public static PackV2Result Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string full = System.IO.Path.GetFullPath(path);

        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"there is no pack at '{full}', so nothing was read.", full);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        using FileStream stream = File.OpenRead(full);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        ZipArchiveEntry manifestEntry = archive.GetEntry(ModPack.ManifestName)
            ?? throw new InvalidDataException($"'{System.IO.Path.GetFileName(full)}' has no {ModPack.ManifestName} at its top level.");

        ZipArchiveEntry partsEntry = archive.GetEntry(PartsName)
            ?? throw new InvalidDataException($"'{System.IO.Path.GetFileName(full)}' has no {PartsName} at its top level, so it is a pack v1.");

        // The v1 reader parses and checks the same manifest this pack writes.
        ModManifest manifest = ModPack.Read(full);
        PackClaims claims = Claims(ReadBytes(partsEntry), full);
        var parts = new List<PackPart>();

        foreach (PackClaim claim in claims.Parts)
        {
            ZipArchiveEntry? entry = archive.GetEntry(claim.Path);

            if (entry is null)
            {
                throw new InvalidDataException($"the part '{claim.Name}' names '{claim.Path}', and the archive holds no such file.");
            }

            byte[] bytes = ReadBytes(entry);
            parts.Add(new PackPart(claim.Kind, claim.Name, claim.Path, bytes.Length, ModPack.Hash(bytes)));
        }

        watch.Stop();

        byte[] whole = File.ReadAllBytes(full);

        return new PackV2Result(full, whole.Length, ModPack.Hash(whole), manifest, parts, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Whether two packs hold the same files and parts, name for name and hash for hash.</summary>
    public static bool SameFiles(PackV2Result left, PackV2Result right) =>
        Same(left.Manifest.Files, right.Manifest.Files) && Same(left.Parts, right.Parts);

    private static bool Same(IReadOnlyList<ModFile> left, IReadOnlyList<ModFile> right) =>
        left.Count == right.Count &&
        left.Zip(right).All(pair => pair.First.Path == pair.Second.Path && pair.First.Bytes == pair.Second.Bytes && pair.First.Sha256 == pair.Second.Sha256);

    private static bool Same(IReadOnlyList<PackPart> left, IReadOnlyList<PackPart> right) =>
        left.Count == right.Count &&
        left.Zip(right).All(pair =>
            pair.First.Kind == pair.Second.Kind &&
            pair.First.Name == pair.Second.Name &&
            pair.First.Path == pair.Second.Path &&
            pair.First.Bytes == pair.Second.Bytes &&
            pair.First.Sha256 == pair.Second.Sha256);

    private static PackClaims Claims(byte[] bytes, string source)
    {
        PackClaims? claims;

        try
        {
            claims = JsonSerializer.Deserialize<PackClaims>(bytes, Json);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"'{System.IO.Path.GetFileName(source)}' is not a parts file: {error.Message}");
        }

        if (claims?.Parts is null)
        {
            throw new InvalidDataException($"'{System.IO.Path.GetFileName(source)}' holds no parts.");
        }

        return claims;
    }

    private static byte[] ReadBytes(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();
        using var memory = new MemoryStream();
        content.CopyTo(memory);

        return memory.ToArray();
    }

    private static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);

        using Stream stream = entry.Open();
        stream.Write(bytes);
    }
}
