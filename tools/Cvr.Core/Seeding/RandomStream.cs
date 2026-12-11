namespace Cvr.Core.Seeding;

/// <summary>
/// A copy of the engine's <c>FRandomStream</c>, which is what
/// <c>SetRandomStreamSeed</c>, <c>ResetRandomStream</c> and
/// <c>Array_RandomFromStream</c> read and change in the game.
/// </summary>
/// <remarks>
/// The engine keeps two numbers, the initial seed and the current seed, and
/// moves the current seed forward with <c>Seed = Seed * 196314165 + 907633515</c>
/// on every draw. Only one draw is needed to pick a layout file, so the exact
/// quality of the generator does not matter here; its exact output does.
/// </remarks>
public struct RandomStream
{
    private const int Multiplier = 196314165;
    private const int Increment = 907633515;

    private int _seed;

    public RandomStream(int seed)
    {
        InitialSeed = seed;
        _seed = seed;
    }

    /// <summary>The seed the stream was last set to.</summary>
    public int InitialSeed { get; private set; }

    /// <summary>Set the stream to a seed, as <c>SetRandomStreamSeed</c> does: both numbers move.</summary>
    public void SetSeed(int seed)
    {
        InitialSeed = seed;
        _seed = seed;
    }

    /// <summary>Go back to the initial seed, as <c>ResetRandomStream</c> does.</summary>
    public void Reset() => _seed = InitialSeed;

    /// <summary>Move the seed forward and return a fraction in [0, 1).</summary>
    public float Fraction()
    {
        unchecked
        {
            _seed = (_seed * Multiplier) + Increment;
        }

        return (_seed & 0x007FFFFF) / 8388608f;
    }

    /// <summary>A number from 0 to <paramref name="max"/> inclusive.</summary>
    public int Range(int min, int max) => min + Below(max - min + 1);

    /// <summary>A number from 0 to <paramref name="count"/> - 1. Zero when the count is zero.</summary>
    public int Below(int count) => count > 0 ? (int)(Fraction() * (float)count) : 0;
}
