using Cvr.Core.Editor;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The answers the Unreal plugin asks for: a layout list, the rooms of one layout,
/// and the package a room lives in. None of this needs the editor.
/// </summary>
public sealed class EditorBridgeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-editor-bridge", Guid.NewGuid().ToString("n"));

    public EditorBridgeTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Maps"));
        Directory.CreateDirectory(Path.Combine(_root, "Content", "Level", "DAC"));
        Directory.CreateDirectory(Path.Combine(_root, "Config"));
        File.Copy(TestData.Fixture("MAP_000.cvr"), Path.Combine(_root, "Maps", "MAP_000.cvr"));
        File.WriteAllText(Path.Combine(_root, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");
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
    public void Layouts_lists_the_file_and_its_room_counts()
    {
        IReadOnlyList<BridgeLayout> layouts = EditorBridge.Layouts(_root);

        BridgeLayout layout = Assert.Single(layouts);

        Assert.Equal("MAP_000.cvr", layout.Name);
        Assert.Equal(118, layout.Rooms);
        Assert.Equal(11, layout.SaveRooms);
        Assert.True(layout.Bytes > 0);
        Assert.Null(layout.Problem);
        Assert.Equal(Path.Combine(_root, "Maps", "MAP_000.cvr"), layout.Path);
    }

    [Fact]
    public void Rooms_gives_every_room_with_the_package_the_editor_opens()
    {
        BridgeRooms rooms = EditorBridge.Rooms(Path.Combine(_root, "Maps", "MAP_000.cvr"));

        Assert.Equal(118, rooms.Count);
        Assert.Equal("MAP_000.cvr", rooms.Name);

        BridgeRoom dac = rooms.Rooms.First(room => room.Name == "DAC_000");

        Assert.Equal("DAC", dac.Area);
        Assert.Equal(Path.Combine(_root, "Content", "Level", "DAC", "DAC_000.umap"), dac.Package);
    }

    [Fact]
    public void Every_transition_room_opens_the_one_transition_package()
    {
        IReadOnlyList<BridgeRoom> transitions = EditorBridge.Rooms(Path.Combine(_root, "Maps", "MAP_000.cvr"))
            .Rooms
            .Where(room => room.Name.StartsWith("Transition", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(transitions);

        foreach (BridgeRoom room in transitions)
        {
            Assert.EndsWith(Path.Combine("Content", "Level", "Transition", "Transition.umap"), room.Package, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Single(transitions.Select(room => room.Package).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_room_name_without_an_area_is_refused_with_a_readable_line()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => EditorBridge.PackagePath(_root, "nope"));

        Assert.Contains("is not a room name", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Parameter", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_is_not_a_game_folder_is_refused()
    {
        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);

        Assert.Throws<ArgumentException>(() => EditorBridge.Layouts(empty));
        Assert.Throws<ArgumentException>(() => EditorBridge.PackagePath(empty, "DAC_000"));
    }

    [Fact]
    public void A_layout_outside_a_Maps_folder_has_no_game_folder()
    {
        string stray = Path.Combine(_root, "stray.cvr");
        File.Copy(TestData.Fixture("MAP_000.cvr"), stray, overwrite: true);

        ArgumentException error = Assert.Throws<ArgumentException>(() => EditorBridge.GameFolderOf(stray));

        Assert.Contains("not inside a Maps folder", error.Message, StringComparison.Ordinal);
        Assert.Equal(_root, EditorBridge.GameFolderOf(Path.Combine(_root, "Maps", "MAP_000.cvr")));
    }

    [Fact]
    public void A_layout_that_is_not_there_is_a_missing_file()
    {
        Assert.Throws<FileNotFoundException>(() => EditorBridge.Rooms(Path.Combine(_root, "Maps", "MAP_999.cvr")));
    }
}
