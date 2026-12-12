using Cvr.Core.Install;
using Xunit;

namespace Cvr.Core.Tests;

public sealed class GameFoldersTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-folders", Guid.NewGuid().ToString("n"));

    public GameFoldersTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // The system cleans the temp folder later.
        }
    }

    [Fact]
    public void A_folder_with_the_unreal_project_is_the_source()
    {
        string folder = Path.Combine(_root, "source");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "CVR.uproject"), "{}");

        Assert.Equal("source", GameFolders.KindOf(folder));
        Assert.Equal("Source project", GameFolders.Describe(folder).Name);
    }

    [Fact]
    public void A_folder_with_an_executable_is_the_shipped_build()
    {
        string folder = Path.Combine(_root, "shipped");
        Directory.CreateDirectory(Path.Combine(folder, "Binaries", "Win64"));
        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        Directory.CreateDirectory(Path.Combine(folder, "Content"));
        File.WriteAllText(Path.Combine(folder, "Binaries", "Win64", "CVR-Win64-Shipping.exe"), "an executable");
        File.WriteAllText(Path.Combine(folder, "Maps", "MAP_000.cvr"), "a layout");
        File.WriteAllText(Path.Combine(folder, "Maps", "MAP_001.cvr"), "another layout");

        GameFolderInfo described = GameFolders.Describe(folder);

        Assert.Equal("shipped", described.Kind);
        Assert.True(described.IsShipped);
        Assert.Equal("Shipped build", described.Name);
        Assert.Equal(2, described.Layouts);
        Assert.Contains("MAP_000.cvr", described.LayoutNames);
    }

    [Fact]
    public void A_folder_without_a_game_is_named_and_explained()
    {
        string folder = Path.Combine(_root, "empty");
        Directory.CreateDirectory(folder);

        GameFolderInfo described = GameFolders.Describe(folder);

        Assert.Equal("unknown", described.Kind);
        Assert.False(described.IsGame);
        Assert.False(string.IsNullOrWhiteSpace(described.Why));
        Assert.Equal(0, described.Layouts);
    }

    [Fact]
    public void The_extra_variable_adds_a_folder_and_a_missing_one_is_left_out()
    {
        string folder = Path.Combine(_root, "extra");
        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        Directory.CreateDirectory(Path.Combine(folder, "Content"));
        File.WriteAllText(Path.Combine(folder, "Maps", "MAP_000.cvr"), "a layout");

        IReadOnlyList<GameFolderInfo> found = GameFolders.Discover(folder + ";" + Path.Combine(_root, "not-here"));

        Assert.Contains(found, one => one.Path == Path.GetFullPath(folder) && one.IsGame);
        Assert.DoesNotContain(found, one => one.Path == Path.Combine(_root, "not-here"));
    }
}
