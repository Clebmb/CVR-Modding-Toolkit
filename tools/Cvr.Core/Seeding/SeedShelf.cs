using System.Text.Json;

namespace Cvr.Core.Seeding;

/// <summary>One seed a person decided to keep.</summary>
/// <param name="Text">The seed text, which is a layout file name.</param>
/// <param name="Layout">The layout it picked when it was kept.</param>
/// <param name="Seed">The number the text makes.</param>
/// <param name="OrderProven">False until a game run proves the pool order.</param>
/// <param name="KeptAt">When it was kept.</param>
public sealed record KeptSeed(string Text, string Layout, int Seed, bool OrderProven, DateTimeOffset KeptAt)
{
    /// <summary>One line for the terminal.</summary>
    public string Describe() => $"{Text,-28} picks {Layout} (seed {Seed}) {(OrderProven ? "· order proven" : "· order unproven")}";
}

/// <summary>
/// The seeds a person keeps, in one small file in the toolkit's state folder. A
/// kept seed remembers the layout it picked and whether the pool order was proven,
/// so a list made before a run never looks like it was checked by one.
/// </summary>
public sealed class SeedShelf
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _path;

    public SeedShelf(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = System.IO.Path.GetFullPath(path);
    }

    /// <summary>Where the list is kept.</summary>
    public string Path => _path;

    /// <summary>Every kept seed, newest last.</summary>
    public IReadOnlyList<KeptSeed> List()
    {
        if (!File.Exists(_path)) return Array.Empty<KeptSeed>();

        try
        {
            using FileStream stream = File.OpenRead(_path);
            List<KeptSeed> seeds = JsonSerializer.Deserialize<List<KeptSeed>>(stream, Json) ?? [];

            return seeds.OrderBy(seed => seed.KeptAt).ToArray();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            // A list that will not read is an empty list, not a lost folder.
            return Array.Empty<KeptSeed>();
        }
    }

    /// <summary>Keep one seed. A text already kept is replaced, so the list holds one of each.</summary>
    public KeptSeed Keep(string text, string layout, int seed, bool orderProven)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("a seed text is needed.", nameof(text));

        string clean = text.Trim();
        var seeds = List().Where(item => item.Text != clean).ToList();
        var kept = new KeptSeed(clean, layout, seed, orderProven, DateTimeOffset.UtcNow);
        seeds.Add(kept);
        Write(seeds);

        return kept;
    }

    /// <summary>Forget one seed by its text. A text that is not kept is refused by name.</summary>
    public bool Forget(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("a seed text is needed.", nameof(text));

        string clean = text.Trim();
        var seeds = List().ToList();

        if (seeds.RemoveAll(item => item.Text == clean) == 0) return false;

        Write(seeds);
        return true;
    }

    private void Write(IEnumerable<KeptSeed> seeds)
    {
        string? folder = System.IO.Path.GetDirectoryName(_path);

        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        File.WriteAllText(_path, JsonSerializer.Serialize(seeds.ToArray(), Json));
    }
}
