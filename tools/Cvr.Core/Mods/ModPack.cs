using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cvr.Core.Mods;

/// <summary>One file in a mod, at the path the game reads, with its size and hash.</summary>
public sealed record ModFile(string Path, long Bytes, string Sha256);

/// <summary>
/// What a mod says about itself. The folder holds a <c>mod.json</c> with the name,
/// the version and the list of files; the packed archive holds the same manifest
/// with the size and hash of every file filled in.
/// </summary>
public sealed record ModManifest(
    string Name,
    string Version,
    string Author,
    string Description,
    int LoadOrder,
    IReadOnlyList<ModFile> Files)
{
    /// <summary>One line for the page or the terminal.</summary>
    public string Describe() => $"{Name} {Version}: {Files.Count} file(s), load order {LoadOrder}";
}

/// <summary>What packing did: the archive, its size and hash, and the files in it.</summary>
public sealed record ModPackResult(string Path, long Bytes, string Sha256, ModManifest Manifest, int Milliseconds)
{
    /// <summary>One line for the terminal.</summary>
    public string Summary() => $"packed {Manifest.Name} {Manifest.Version}: {Manifest.Files.Count} file(s) in {Bytes} bytes";
}

/// <summary>One file as the archive holds it against what the manifest says.</summary>
public sealed record ModCheckEntry(string Path, string Expected, string Actual, long Bytes, string Status)
{
    public bool Ok => Status == "ok";
}

/// <summary>The result of checking an archive against its own manifest.</summary>
public sealed record ModCheckResult(string Path, ModManifest Manifest, IReadOnlyList<ModCheckEntry> Entries, int Milliseconds)
{
    public bool Ok => Entries.All(entry => entry.Ok);

    public int Bad => Entries.Count(entry => !entry.Ok);
}

/// <summary>
/// The mod archive: a zip with <c>mod.json</c> at the top and the files under the
/// paths the game reads. Packing hashes every file; checking reads the archive
/// again and compares each hash, so a changed byte is named before an install.
/// </summary>
public static class ModPack
{
    /// <summary>The manifest file name inside a mod folder and inside an archive.</summary>
    public const string ManifestName = "mod.json";

    /// <summary>The archive extension this build writes.</summary>
    public const string Extension = ".cvrmod";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Pack a folder that holds a <c>mod.json</c> into one archive.</summary>
    public static ModPackResult Pack(string folder, string output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);

        string root = System.IO.Path.GetFullPath(folder);

        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"no mod folder at {root}");
        }

        ModManifest declared = ReadManifest(System.IO.Path.Combine(root, ManifestName));
        string target = System.IO.Path.GetFullPath(output);

        if (!target.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            target += Extension;
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var files = new List<ModFile>();

        foreach (ModFile file in declared.Files)
        {
            string path = System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));

            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"the mod names {file.Path}, but the folder has no such file.", path);
            }

            byte[] bytes = File.ReadAllBytes(path);
            files.Add(new ModFile(file.Path, bytes.Length, Hash(bytes)));
        }

        var manifest = declared with { Files = files };
        string? parent = System.IO.Path.GetDirectoryName(target);

        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        string temporary = target + ".packing";

        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                WriteEntry(archive, ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, Json));

                foreach (ModFile file in files)
                {
                    string path = System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
                    WriteEntry(archive, file.Path, File.ReadAllBytes(path));
                }
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        watch.Stop();

        byte[] packed = File.ReadAllBytes(target);

        return new ModPackResult(target, packed.Length, Hash(packed), manifest, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>Read the manifest of a mod folder or of an archive.</summary>
    public static ModManifest Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (Directory.Exists(path))
        {
            return ReadManifest(System.IO.Path.Combine(System.IO.Path.GetFullPath(path), ManifestName));
        }

        using FileStream stream = File.OpenRead(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry(ManifestName)
            ?? throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} has no {ManifestName} at its top level.");

        using Stream manifest = entry.Open();
        using var memory = new MemoryStream();
        manifest.CopyTo(memory);

        return ParseManifest(memory.ToArray(), path);
    }

    /// <summary>Check every file in an archive against the hash its manifest gives.</summary>
    public static ModCheckResult Check(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string full = System.IO.Path.GetFullPath(path);

        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"no mod archive at {full}", full);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var entries = new List<ModCheckEntry>();

        using FileStream stream = File.OpenRead(full);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        ZipArchiveEntry manifestEntry = archive.GetEntry(ManifestName)
            ?? throw new InvalidDataException($"{System.IO.Path.GetFileName(full)} has no {ManifestName} at its top level.");

        ModManifest manifest;

        using (Stream manifestStream = manifestEntry.Open())
        using (var memory = new MemoryStream())
        {
            manifestStream.CopyTo(memory);
            manifest = ParseManifest(memory.ToArray(), full);
        }

        foreach (ModFile file in manifest.Files)
        {
            ZipArchiveEntry? entry = archive.GetEntry(file.Path);

            if (entry is null)
            {
                entries.Add(new ModCheckEntry(file.Path, file.Sha256, string.Empty, 0, "missing"));
                continue;
            }

            using Stream content = entry.Open();
            using var memory = new MemoryStream();
            content.CopyTo(memory);
            byte[] bytes = memory.ToArray();
            string actual = Hash(bytes);

            entries.Add(new ModCheckEntry(
                file.Path,
                file.Sha256,
                actual,
                bytes.Length,
                actual == file.Sha256 ? "ok" : "changed"));
        }

        watch.Stop();

        return new ModCheckResult(full, manifest, entries, (int)watch.ElapsedMilliseconds);
    }

    /// <summary>A mod name is a folder name: letters, digits, dot, dash and underscore.</summary>
    public static string CheckName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        string text = name.Trim();

        if (text.Length > 64)
        {
            throw new ArgumentException("a mod name holds at most 64 characters.", nameof(name));
        }

        if (!text.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or ' '))
        {
            throw new ArgumentException($"'{name}' holds a character a folder name cannot have; use letters, digits, dot, dash, underscore or space.", nameof(name));
        }

        if (text is "." or ".." || text.Trim('.').Length == 0)
        {
            throw new ArgumentException("the mod name needs a visible character.", nameof(name));
        }

        return text;
    }

    private static ModManifest ReadManifest(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"there is no {ManifestName} at {path}.", path);
        }

        return ParseManifest(File.ReadAllBytes(path), path);
    }

    private static ModManifest ParseManifest(byte[] bytes, string source)
    {
        ModManifest? manifest;

        try
        {
            manifest = JsonSerializer.Deserialize<ModManifest>(bytes, Json);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(source)} is not a mod manifest: {error.Message}");
        }

        if (manifest is null)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(source)} is empty.");
        }

        string name = CheckName(manifest.Name ?? string.Empty);
        string version = string.IsNullOrWhiteSpace(manifest.Version) ? "0.0.0" : manifest.Version.Trim();

        var files = new List<ModFile>();

        foreach (ModFile file in manifest.Files ?? Array.Empty<ModFile>())
        {
            string path = (file.Path ?? string.Empty).Replace('\\', '/').Trim();

            if (path.Length == 0)
            {
                throw new InvalidDataException($"{System.IO.Path.GetFileName(source)} names a file with no path.");
            }

            files.Add(file with { Path = path, Sha256 = (file.Sha256 ?? string.Empty).ToLowerInvariant() });
        }

        if (files.Count == 0)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(source)} names no files, so there is nothing to install.");
        }

        return new ModManifest(name, version, manifest.Author ?? string.Empty, manifest.Description ?? string.Empty, manifest.LoadOrder, files);
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);

        using Stream stream = entry.Open();
        stream.Write(bytes);
    }

    /// <summary>The lowercase sha256 of one file's bytes, as every manifest records it.</summary>
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
