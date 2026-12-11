using Cvr.Core.Content;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class ProjectJsonTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    private static Project Baseline()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        ConversionReport report = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry));
        Assert.True(report.CanWrite);
        return report.Project;
    }

    [Fact]
    public void A_project_survives_json_and_back_unchanged()
    {
        Project project = Baseline();
        string first = ProjectJson.Write(project);

        Project read = ProjectJson.ReadText(first, Registry, "memory");
        string second = ProjectJson.Write(read);

        Assert.Equal(first, second);
        Assert.Equal(project.RoomCount, read.RoomCount);
        Assert.Equal(project.SaveRoomCount, read.SaveRoomCount);
        Assert.Equal(project.SourceLayout, read.SourceLayout);
        Assert.Equal(0, read.RoomsWithoutDetails);
    }

    [Fact]
    public void Room_details_survive_json_and_back()
    {
        Project project = Baseline();
        Project read = ProjectJson.ReadText(ProjectJson.Write(project), Registry, "memory");

        ProjectRoom start = read.Rooms.Single(room => room.Name.Text == "STR_000");
        RoomDetails details = Assert.IsType<RoomDetails>(start.Details);

        Assert.Equal(2, details.Width);
        Assert.Equal(1, details.Height);
        Assert.Equal(RoomType.Normal, details.Type);
        Assert.Equal("None", details.Music);
        Assert.Equal(10, details.TimeLimit);
        Assert.True(details.NoGimmicks);
        Assert.False(details.Endgame);
        Assert.Equal(new[] { new Door(1, 0, Direction.Right) }, details.Doors);
    }

    [Fact]
    public void A_room_without_base_map_data_keeps_no_details()
    {
        var project = new Project(new[] { new ProjectRoom(RoomName.ForArea("GDN", 0), 4, -4, true, null) }, "memory");

        Project read = ProjectJson.ReadText(ProjectJson.Write(project), Registry, "memory");

        Assert.Null(Assert.Single(read.Rooms).Details);
        Assert.True(read.Rooms[0].Save);
        Assert.Equal(1, read.RoomsWithoutDetails);
    }

    [Fact]
    public void A_minimal_room_reads_with_defaults()
    {
        const string json = """
            {
              "format": "cvr-project",
              "formatVersion": 1,
              "rooms": [ { "name": "DAC_003", "x": 1, "z": -2 } ]
            }
            """;

        Project project = ProjectJson.ReadText(json, Registry, "memory");
        ProjectRoom room = Assert.Single(project.Rooms);

        Assert.Equal("DAC_003", room.Name.Text);
        Assert.False(room.Save);
        Assert.Null(room.Details);
        Assert.Null(project.SourceLayout);
    }

    [Fact]
    public void An_unknown_room_name_is_rejected_with_the_room_in_the_message()
    {
        const string json = """
            {
              "format": "cvr-project",
              "formatVersion": 1,
              "rooms": [
                { "name": "DAC_000", "x": 0, "z": 0 },
                { "name": "ABC_001", "x": 1, "z": 1 }
              ]
            }
            """;

        ProjectFormatException error = Assert.Throws<ProjectFormatException>(() => ProjectJson.ReadText(json, Registry, "evil.json"));

        Assert.Contains("rooms[1].name", error.Message, StringComparison.Ordinal);
        Assert.Contains("ABC_001", error.Message, StringComparison.Ordinal);
        Assert.Contains("not in the area list", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_breaks_the_grammar_is_rejected_with_the_room_in_the_message()
    {
        const string json = """
            {
              "format": "cvr-project",
              "formatVersion": 1,
              "rooms": [ { "name": "DAC_1", "x": 0, "z": 0 } ]
            }
            """;

        ProjectFormatException error = Assert.Throws<ProjectFormatException>(() => ProjectJson.ReadText(json, Registry, "evil.json"));

        Assert.Contains("DAC_1", error.Message, StringComparison.Ordinal);
        Assert.Contains("3 digits", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_future_format_version_is_rejected()
    {
        const string json = """
            { "format": "cvr-project", "formatVersion": 2, "rooms": [] }
            """;

        ProjectFormatException error = Assert.Throws<ProjectFormatException>(() => ProjectJson.ReadText(json, Registry, "future.json"));

        Assert.Contains("formatVersion 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wrong_format_name_is_rejected()
    {
        const string json = """
            { "format": "something-else", "formatVersion": 1, "rooms": [] }
            """;

        ProjectFormatException error = Assert.Throws<ProjectFormatException>(() => ProjectJson.ReadText(json, Registry, "other.json"));

        Assert.Contains("cvr-project", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_property_is_rejected()
    {
        const string json = """
            {
              "format": "cvr-project",
              "formatVersion": 1,
              "rooms": [ { "name": "DAC_000", "x": 0, "z": 0, "sav": true } ]
            }
            """;

        ProjectFormatException error = Assert.Throws<ProjectFormatException>(() => ProjectJson.ReadText(json, Registry, "typo.json"));

        Assert.Contains("'sav'", error.Message, StringComparison.Ordinal);
        Assert.Contains("rooms[0]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_seed_survives_json_and_back()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        Project project = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry)).Project;
        var seeded = new Project(project.Rooms, project.SourceLayout, "MAP_000.CVR");

        Project read = ProjectJson.ReadText(ProjectJson.Write(seeded), Registry, "memory");

        Assert.Equal("MAP_000.CVR", read.Seed);
        Assert.Equal("MAP_000.cvr", read.SourceLayout);
        Assert.Contains("\"seed\": \"MAP_000.CVR\"", ProjectJson.Write(read), StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_without_a_seed_writes_no_seed_property()
    {
        string json = ProjectJson.Write(Baseline());
        Project read = ProjectJson.ReadText(json, Registry, "memory");

        Assert.Null(read.Seed);
        Assert.DoesNotContain("\"seed\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_project_writes_and_reads()
    {
        var project = new Project(Array.Empty<ProjectRoom>(), "empty");

        Project read = ProjectJson.ReadText(ProjectJson.Write(project), Registry, "memory");

        Assert.Equal(0, read.RoomCount);
        Assert.Empty(read.Areas);
    }
}
