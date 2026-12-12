using System.ComponentModel;
using System.Text.Json;
using Cvr.Core.Seeding;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>
/// The seed tools: what the game's randomizer would pick for one seed text, and
/// what a save says it picked. The answer follows the game's rule as it was read
/// from the blueprint; one game run is what confirms the pool order.
/// </summary>
[McpServerToolType]
public static class SeedTools
{
    [McpServerTool(Name = "seed_pick", ReadOnly = true, Idempotent = true)]
    [Description("The layout a seed text picks from the game's Maps folder, with the seed number, the one draw's index, and the pool in the order it was read. The pool order is unproven; one game run confirms it.")]
    public static string SeedPick(
        [Description("The seed text, which is the layout file name the save holds, for example MAP_000.CVR.")] string text,
        [Description("The game folder that holds Maps.")] string game)
    {
        try
        {
            return Text(SeedPicks.Pick(text, Path.Combine(game, "Maps")));
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidOperationException or ArgumentException)
        {
            throw new McpException(error.Message);
        }
    }

    [McpServerTool(Name = "seed_compare", ReadOnly = true, Idempotent = true)]
    [Description("Compare the layout a save file names with the layout the seed text picks. When the save holds no readable layout name, it says so and compares nothing.")]
    public static string SeedCompare(
        [Description("The seed text, which is the layout file name the save is expected to hold.")] string text,
        [Description("A save file, for example Data0.sav.")] string save,
        [Description("The game folder that holds Maps.")] string game)
    {
        try
        {
            SeedPick pick = SeedPicks.Pick(text, Path.Combine(game, "Maps"));
            SaveName found = SaveNames.Find(save, pick.Pool);

            return Text(new
            {
                pick,
                save = found,
                matches = found.Name is null ? (bool?)null : found.Name == pick.File,
                answer = found.Name is null
                    ? "the save did not name a layout the toolkit can read, so nothing is compared"
                    : found.Name == pick.File
                        ? $"the seed picks the same file as the save ({found.Name})"
                        : $"the seed picks {pick.File}, but the save holds {found.Name}, so they differ",
            });
        }
        catch (Exception error) when (error is DirectoryNotFoundException or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            throw new McpException(error.Message);
        }
    }

    private static string Text(object value) =>
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
}
