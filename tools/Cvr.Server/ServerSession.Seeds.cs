using Cvr.Core.Seeding;

namespace Cvr.Server;

/// <summary>
/// The seed browser: pick a seed, see the layout it makes, and keep the good ones.
/// The pool order is still unproven, so every answer says so and every kept seed
/// remembers whether a run had confirmed it.
/// </summary>
public sealed partial class ServerSession
{
    private SeedShelf? _seeds;

    /// <summary>The seeds this person kept, and the plain word on the pool order.</summary>
    public object Seeds()
    {
        IReadOnlyList<KeptSeed> seeds = SeedShelf_.List();

        return new
        {
            path = SeedShelf_.Path,
            count = seeds.Count,
            orderProven = seeds.Count > 0 && seeds.All(seed => seed.OrderProven),
            note = SeedPicks.OrderNote,
            seeds,
        };
    }

    /// <summary>Keep the seed in the box, with the layout it picks now.</summary>
    public object SeedKeep(string? text)
    {
        string game = GameFolder ?? throw new SessionException("no_game", "connect a game folder first.");
        SeedPick pick = PickFor(text ?? string.Empty, game);
        KeptSeed kept = SeedShelf_.Keep(pick.Text, pick.File, pick.Seed, pick.OrderProven);

        return new
        {
            kept,
            orderProven = pick.OrderProven,
            note = pick.Note,
            seeds = Seeds(),
        };
    }

    /// <summary>Forget one kept seed.</summary>
    public object SeedForget(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new SessionException("seed_needed", "name the seed text to forget.", 400);
        }

        if (!SeedShelf_.Forget(text))
        {
            throw new SessionException("seed_not_kept", $"no kept seed has the text '{text.Trim()}'.", 404);
        }

        return Seeds();
    }

    private SeedShelf SeedShelf_ => _seeds ??= new SeedShelf(System.IO.Path.Combine(_state, "seeds.json"));
}
