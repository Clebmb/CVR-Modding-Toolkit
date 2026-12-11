using System.Diagnostics;
using System.Text;

namespace Cvr.Core.Content;

/// <summary>An index, where it came from, and how long getting it took.</summary>
public sealed record CachedIndex(ContentIndex Index, bool FromCache, TimeSpan Elapsed, string CachePath);

/// <summary>
/// Keeps one index file per game folder, under the user's local application
/// data, never inside the game folder. A cache is used only while its stored
/// fingerprint equals the folder's current fingerprint, so adding, removing or
/// replacing a package, or bumping the build stamp, rebuilds the index.
/// </summary>
public static class ContentIndexCache
{
    /// <summary><c>%LOCALAPPDATA%\CvrModdingToolkit\index</c> on Windows.</summary>
    public static string CacheFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CvrModdingToolkit",
        "index");

    public static string PathFor(string gameFolder, string? cacheFolder = null) =>
        Path.Combine(cacheFolder ?? CacheFolder, $"content-index-{ContentIndex.ShortHash(Path.GetFullPath(gameFolder))}.json");

    /// <summary>The cached index when it still matches the folder, otherwise a fresh one.</summary>
    public static CachedIndex LoadOrBuild(string gameFolder, bool refresh = false, string? cacheFolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameFolder);

        string root = Path.GetFullPath(gameFolder);
        string folder = cacheFolder ?? CacheFolder;
        string path = Path.Combine(folder, $"content-index-{ContentIndex.ShortHash(root)}.json");
        var watch = Stopwatch.StartNew();

        if (!refresh && File.Exists(path))
        {
            try
            {
                ContentIndex cached = ContentIndex.Read(path);

                if (string.Equals(cached.Fingerprint, ContentIndexBuilder.Fingerprint(root), StringComparison.Ordinal))
                {
                    return new CachedIndex(cached, true, watch.Elapsed, path);
                }
            }
            catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
            {
                // A cache that cannot be read is not a problem: build the index again.
            }
        }

        ContentIndex index = ContentIndexBuilder.Build(root);

        Directory.CreateDirectory(folder);
        File.WriteAllText(path, index.ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        return new CachedIndex(index, false, watch.Elapsed, path);
    }

    /// <summary>Bytes the cache file takes, or 0 when there is none.</summary>
    public static long SizeOf(string cachePath) => File.Exists(cachePath) ? new FileInfo(cachePath).Length : 0;
}
