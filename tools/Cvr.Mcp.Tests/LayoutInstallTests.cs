using Cvr.Mcp;
using ModelContextProtocol;
using Xunit;

namespace Cvr.Mcp.Tests;

/// <summary>
/// The one tool that writes into the game folder: it needs confirm, it keeps the file
/// it replaces, and it lands in Maps, which is the place the game reads.
/// </summary>
public sealed class LayoutInstallTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    /// <summary>A folder that looks enough like a game folder for the install check.</summary>
    private static string Game()
    {
        string game = Path.Combine(Path.GetTempPath(), "cvr-game-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        File.WriteAllText(Path.Combine(game, "CVR.uproject"), "{}");
        return game;
    }

    [Fact]
    public void An_install_without_confirm_names_the_file_and_writes_nothing()
    {
        string game = Game();

        try
        {
            McpException error = Assert.Throws<McpException>(
                () => LayoutTools.LayoutInstall(Fixture("MAP_000.cvr"), "MAP_000.cvr", game));

            Assert.Contains("confirm true", error.Message, StringComparison.Ordinal);
            Assert.Contains("backup", error.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(game, "Maps", "MAP_000.cvr")));
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }

    [Fact]
    public void An_install_without_a_game_folder_says_what_it_needs()
    {
        string? before = Environment.GetEnvironmentVariable("CVR_GAME");
        Environment.SetEnvironmentVariable("CVR_GAME", null);

        try
        {
            McpException error = Assert.Throws<McpException>(
                () => LayoutTools.LayoutInstall(Fixture("MAP_000.cvr"), "MAP_000.cvr", null, confirm: true));

            Assert.Contains("game folder", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CVR_GAME", before);
        }
    }

    [Fact]
    public void An_install_writes_the_file_and_keeps_the_one_it_replaces()
    {
        string game = Game();
        string target = Path.Combine(game, "Maps", "MAP_000.cvr");

        try
        {
            string first = LayoutTools.LayoutInstall(Fixture("MAP_000.cvr"), "MAP_000.cvr", game, confirm: true);

            Assert.True(File.Exists(target));
            Assert.Equal(2040, new FileInfo(target).Length);
            Assert.Contains("\"rooms\": 118", first, StringComparison.Ordinal);
            Assert.Contains("\"backup\": null", first, StringComparison.Ordinal);

            string second = LayoutTools.LayoutInstall(Fixture("MAP_001.cvr"), "MAP_000.cvr", game, confirm: true);

            Assert.Equal(2128, new FileInfo(target).Length);
            Assert.Contains("\"rooms\": 122", second, StringComparison.Ordinal);
            Assert.DoesNotContain("\"backup\": null", second, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }
}
