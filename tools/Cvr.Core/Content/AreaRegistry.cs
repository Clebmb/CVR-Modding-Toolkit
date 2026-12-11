using System.Text.Json;

namespace Cvr.Core.Content;

/// <summary>One area code, its colour, and whether the shipped game has rooms for it.</summary>
/// <param name="Code">The three letter code, for example <c>DAC</c>.</param>
/// <param name="Red">Red, 0 to 1.</param>
/// <param name="Green">Green, 0 to 1.</param>
/// <param name="Blue">Blue, 0 to 1.</param>
/// <param name="InShippedGame">True when Castlevania Remembrance 0.5.1 ships rooms for this code.</param>
/// <param name="ShippedRooms">Rooms the game ships for this code, or 0.</param>
public sealed record AreaDefinition(string Code, double Red, double Green, double Blue, bool InShippedGame, int ShippedRooms)
{
    /// <summary>Colour as <c>#rrggbb</c>, for a UI or a log.</summary>
    public string Hex => $"#{Channel(Red):X2}{Channel(Green):X2}{Channel(Blue):X2}";

    private static int Channel(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);
}

/// <summary>
/// The area codes, from the Map Builder's <c>area_color.json</c>, plus the record
/// of which codes the shipped game uses, from <c>shipped-areas.json</c>. The
/// builder lists 14 codes; the game ships five. Both sets stay visible here.
/// </summary>
public sealed class AreaRegistry
{
    public const string Transition = "Transition";

    /// <summary>Builder area codes, in the order the builder file lists them.</summary>
    public IReadOnlyList<AreaDefinition> Areas { get; }

    private readonly HashSet<string> _codes;

    private AreaRegistry(IReadOnlyList<AreaDefinition> areas)
    {
        Areas = areas;
        _codes = areas.Select(area => area.Code).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Codes the shipped game uses, at least one room each.</summary>
    public IEnumerable<AreaDefinition> Shipped => Areas.Where(area => area.InShippedGame);

    /// <summary>Codes the Map Builder keeps for areas the game does not have yet.</summary>
    public IEnumerable<AreaDefinition> Reserved => Areas.Where(area => !area.InShippedGame);

    public bool Contains(string code) => _codes.Contains(code);

    public AreaDefinition? Find(string code) => Areas.FirstOrDefault(area => string.Equals(area.Code, code, StringComparison.Ordinal));

    public static AreaRegistry Load(string areaColorPath, string shippedAreasPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(areaColorPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(shippedAreasPath);

        return Create(File.ReadAllText(areaColorPath), File.ReadAllText(shippedAreasPath));
    }

    public static AreaRegistry Create(string areaColorJson, string shippedAreasJson)
    {
        ArgumentNullException.ThrowIfNull(areaColorJson);
        ArgumentNullException.ThrowIfNull(shippedAreasJson);

        var shipped = new Dictionary<string, int>(StringComparer.Ordinal);

        using (JsonDocument document = JsonDocument.Parse(shippedAreasJson))
        {
            if (document.RootElement.TryGetProperty("areas", out JsonElement areas) && areas.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in areas.EnumerateObject())
                {
                    if (property.Value.TryGetInt32(out int count)) shipped[property.Name] = count;
                }
            }
        }

        var definitions = new List<AreaDefinition>();

        using (JsonDocument document = JsonDocument.Parse(areaColorJson))
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("area_color.json must be an object of area code to [red, green, blue].");
            }

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Array || property.Value.GetArrayLength() != 3)
                {
                    throw new FormatException($"area_color.json: '{property.Name}' must be a list of three numbers.");
                }

                double[] colour = property.Value.EnumerateArray().Select(channel => channel.GetDouble()).ToArray();
                bool used = shipped.TryGetValue(property.Name, out int rooms);

                definitions.Add(new AreaDefinition(property.Name, colour[0], colour[1], colour[2], used, used ? rooms : 0));
            }
        }

        return new AreaRegistry(definitions);
    }
}
