using System.Text;

namespace Cvr.Core.Seeding;

/// <summary>What the game would do with one seed text, and the pool it read.</summary>
/// <param name="Text">The seed text, which is the layout file name the save holds.</param>
/// <param name="Seed">The number <see cref="GameSeed.FromText"/> makes of the text.</param>
/// <param name="Pool">The files in the Maps folder, in the order the reader got them.</param>
/// <param name="Folder">The folder the pool was read from.</param>
/// <param name="Index">The one index the draw gives.</param>
/// <param name="File">The file at that index.</param>
/// <param name="OrderProven">False: the game's own file-search order is not measured yet.</param>
/// <param name="Note">One plain sentence about the order and what confirms it.</param>
public sealed record SeedPick(
    string Text,
    int Seed,
    IReadOnlyList<string> Pool,
    string Folder,
    int Index,
    string File,
    bool OrderProven,
    string Note);

/// <summary>
/// The layout a seed picks, from a real Maps folder. This is the game's rule as it
/// was read from <c>BP_RandoManager</c>: the seed text is hashed with MD5, the
/// first four bytes read big-endian are the seed, and one draw of the engine's
/// random stream gives an index into the files found in <c>Maps</c>.
/// </summary>
/// <remarks>
/// The order of the pool is the order the folder reader returns, because the game
/// does not sort it. That order is a property of the file system and has not been
/// measured against a game run, so <see cref="SeedPick.OrderProven"/> stays false
/// until one run is compared with this answer. A different order can pick a
/// different file from the same seed.
/// </remarks>
public static class SeedPicks
{
    public const string OrderNote =
        "The pool is in the order the folder reader returns; the game does not sort it. That order is unproven, so another order can pick another file. One game run with a known seed confirms it.";

    /// <summary>The layout a seed text picks from the Maps folder.</summary>
    public static SeedPick Pick(string text, string mapsFolder)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapsFolder);

        if (!Directory.Exists(mapsFolder))
        {
            throw new DirectoryNotFoundException($"no Maps folder at '{mapsFolder}'");
        }

        IReadOnlyList<string> pool = Pool(mapsFolder);

        if (pool.Count == 0)
        {
            throw new InvalidOperationException($"the Maps folder '{mapsFolder}' holds no .cvr file, so a seed cannot pick one");
        }

        LayoutChoice choice = GameRandomizer.ChooseLayout(pool, text);

        return new SeedPick(text, choice.Seed, pool, mapsFolder, choice.Index, choice.File, false, OrderNote);
    }

    /// <summary>
    /// The files in a folder, in the order the reader returns them. Nothing is
    /// sorted: this is the order the game uses.
    /// </summary>
    public static IReadOnlyList<string> Pool(string mapsFolder) =>
        Directory.EnumerateFiles(mapsFolder, "*.cvr")
            .Select(path => Path.GetFileName(path))
            .ToArray();
}

/// <summary>A layout file name found in a save file, with where it was seen.</summary>
/// <param name="Path">The save file that was read.</param>
/// <param name="Name">The pool file name the save holds, or null when none was found.</param>
/// <param name="Offset">Byte offset of the name, or -1.</param>
/// <param name="Message">One plain sentence about what was read.</param>
public sealed record SaveName(string Path, string? Name, long Offset, string Message);

/// <summary>
/// Looks in a save for the layout file name, without claiming to know the save's
/// whole layout. The name is only reported when it is one of the names in the
/// Maps pool, as plain text or as UTF-16, so a guess is never returned.
/// </summary>
public static class SaveNames
{
    /// <summary>Find the pool name a save holds, or say that none was found.</summary>
    public static SaveName Find(string savePath, IReadOnlyList<string> pool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(savePath);
        ArgumentNullException.ThrowIfNull(pool);

        if (!File.Exists(savePath))
        {
            throw new FileNotFoundException($"no save file at '{savePath}'", savePath);
        }

        byte[] bytes = File.ReadAllBytes(savePath);

        foreach (string name in pool.OrderByDescending(candidate => candidate.Length))
        {
            long offset = IndexOf(bytes, Encoding.ASCII.GetBytes(name));

            if (offset >= 0)
            {
                return new SaveName(savePath, name, offset, $"the save holds '{name}' as plain text at byte {offset}");
            }

            offset = IndexOf(bytes, Encoding.Unicode.GetBytes(name));

            if (offset >= 0)
            {
                return new SaveName(savePath, name, offset, $"the save holds '{name}' as UTF-16 text at byte {offset}");
            }
        }

        return new SaveName(
            savePath,
            null,
            -1,
            $"no name from the Maps pool was found in this save ({bytes.Length} bytes), so the toolkit will not guess which layout it used");
    }

    private static long IndexOf(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || needle.Length > haystack.Length) return -1;

        for (int index = 0; index <= haystack.Length - needle.Length; index++)
        {
            bool match = true;

            for (int offset = 0; offset < needle.Length; offset++)
            {
                if (haystack[index + offset] != needle[offset])
                {
                    match = false;
                    break;
                }
            }

            if (match) return index;
        }

        return -1;
    }
}
