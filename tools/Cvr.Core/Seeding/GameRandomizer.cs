namespace Cvr.Core.Seeding;

/// <summary>One layout file, chosen the way the game chooses it.</summary>
/// <param name="SeedText">The text the stream was seeded with.</param>
/// <param name="Seed">The seed that text produces.</param>
/// <param name="Pool">The pool in the order it was given, which is the order the game sees.</param>
/// <param name="Index">Index into <paramref name="Pool"/>.</param>
/// <param name="File">The chosen file.</param>
public sealed record LayoutChoice(string SeedText, int Seed, IReadOnlyList<string> Pool, int Index, string File);

/// <summary>
/// The game's shuffle, step by step, using the toolkit's own model. The sequence
/// below is <c>BP_RandoManager</c>: <c>RandomizeRooms</c> clears
/// <c>RandomMapPool</c>, fills it with the files found in the maps folder, seeds
/// <c>GlobalStream</c> with <see cref="GameSeed.FromText"/> of the saved layout
/// file name, and calls <c>Array_RandomFromStream</c> once — the engine's
/// "Random Array Item from Stream", which draws one index in
/// <c>[0, count - 1]</c>. The ubergraph then resets the stream. So the layout is
/// fixed after one draw, and every room after that starts from its own stream.
/// </summary>
public static class GameRandomizer
{
    /// <summary>How many draws happen before the layout is fixed. One, in <c>RandomizeRooms</c>.</summary>
    public const int DrawsBeforeLayoutIsFixed = 1;

    /// <summary>
    /// Pick the layout file for a seed text. The pool keeps the order it is given,
    /// because the game does not sort it: it uses the order the file search returns.
    /// </summary>
    public static LayoutChoice ChooseLayout(IReadOnlyList<string> pool, string seedText)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(seedText);

        if (pool.Count == 0)
        {
            throw new ArgumentException("The pool is empty, so there is nothing to choose.", nameof(pool));
        }

        int seed = GameSeed.FromText(seedText);

        var stream = new RandomStream(seed);
        int index = stream.Range(0, pool.Count - 1);

        return new LayoutChoice(seedText, seed, pool, index, pool[index]);
    }

    /// <summary>The seed for one room load: the file name and the room name, hashed together.</summary>
    public static int RoomSeed(string layoutFile, string roomName) => GameSeed.FromText(GameSeed.RoomText(layoutFile, roomName));
}
