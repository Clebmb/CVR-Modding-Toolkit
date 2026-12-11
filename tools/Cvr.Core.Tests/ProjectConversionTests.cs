using Cvr.Core.Content;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class ProjectConversionTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    [Fact]
    public void A_real_layout_survives_json_and_comes_back_byte_for_byte()
    {
        byte[] original = File.ReadAllBytes(TestData.Fixture("MAP_000.cvr"));
        Layout layout = CvrLayoutReader.Read(original, "MAP_000.cvr");

        ConversionReport report = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry));
        string json = ProjectJson.Write(report.Project);
        Project read = ProjectJson.ReadText(json, Registry, "memory");

        byte[] written = CvrLayoutWriter.Write(ProjectConverter.ToLayout(read));

        Assert.True(original.AsSpan().SequenceEqual(written), "the .cvr to project to .cvr round trip changed the bytes");
        Assert.Equal(118, read.RoomCount);
        Assert.Equal(11, read.SaveRoomCount);
        Assert.Equal("MAP_000.cvr", read.SourceLayout);
    }

    [Fact]
    public void A_layout_built_from_scratch_in_json_writes_a_layout_that_reads_back_the_same()
    {
        const string json = """
            {
              "format": "cvr-project",
              "formatVersion": 1,
              "sourceLayout": "scratch",
              "rooms": [
                { "name": "DAC_005", "x": 3, "z": -2, "save": true },
                { "name": "Transition", "x": 0, "z": 0 },
                { "name": "Transition.2", "x": -1, "z": 4 },
                { "name": "GDN_000", "x": 9, "z": 9, "details": { "width": 2, "height": 2, "type": "Boss", "music": "BGM_FoolsNation", "timeLimit": 5 } }
              ]
            }
            """;

        Project project = ProjectJson.ReadText(json, Registry, "scratch.json");
        byte[] bytes = CvrLayoutWriter.Write(ProjectConverter.ToLayout(project));
        Layout read = CvrLayoutReader.Read(bytes, "memory");

        Assert.Equal(4, read.RoomCount);
        Assert.Equal("DAC_005", read.Rooms[0].Name);
        Assert.Equal(3, read.Rooms[0].X);
        Assert.Equal(-2, read.Rooms[0].Z);
        Assert.True(read.Rooms[0].SaveRoom);
        Assert.Equal("Transition", read.Rooms[1].Name);
        Assert.Equal("Transition.2", read.Rooms[2].Name);
        Assert.Equal(-1, read.Rooms[2].X);
        Assert.Equal("GDN_000", read.Rooms[3].Name);
        Assert.False(read.Rooms[3].SaveRoom);
        Assert.Equal(1, read.SaveRoomCount);
    }

    [Fact]
    public void The_base_map_converts_to_a_project_and_back_without_loss()
    {
        RoomPool pool = TestData.Pool(Registry);

        Assert.Empty(pool.Problems);
        Assert.Equal(119, pool.Rooms.Count);

        var project = new Project(pool.Rooms, "base_map.json");
        Project read = ProjectJson.ReadText(ProjectJson.Write(project), Registry, "memory");

        Assert.Equal(project.RoomCount, read.RoomCount);
        Assert.Equal("base_map.json", read.SourceLayout);

        for (int index = 0; index < project.RoomCount; index++)
        {
            ProjectRoom before = project.Rooms[index];
            ProjectRoom after = read.Rooms[index];

            Assert.Equal(before.Name.Text, after.Name.Text);
            Assert.Equal(before.X, after.X);
            Assert.Equal(before.Z, after.Z);
            Assert.Equal(before.Save, after.Save);

            RoomDetails beforeDetails = Assert.IsType<RoomDetails>(before.Details);
            RoomDetails afterDetails = Assert.IsType<RoomDetails>(after.Details);

            Assert.Equal(beforeDetails.Width, afterDetails.Width);
            Assert.Equal(beforeDetails.Height, afterDetails.Height);
            Assert.Equal(beforeDetails.Type, afterDetails.Type);
            Assert.Equal(beforeDetails.Music, afterDetails.Music);
            Assert.Equal(beforeDetails.TimeLimit, afterDetails.TimeLimit);
            Assert.Equal(beforeDetails.NoGimmicks, afterDetails.NoGimmicks);
            Assert.Equal(beforeDetails.Endgame, afterDetails.Endgame);
            Assert.Equal(beforeDetails.Doors, afterDetails.Doors);
        }
    }

    [Fact]
    public void The_area_list_keeps_the_codes_the_game_does_not_use()
    {
        Assert.Equal(14, Registry.Areas.Count);

        string[] shipped = Registry.Shipped.Select(area => area.Code).OrderBy(code => code, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "DAC", "END", "MET", "STR", "UMZ" }, shipped);

        string[] reserved = Registry.Reserved.Select(area => area.Code).OrderBy(code => code, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "CRC", "DGH", "GDN", "LIB", "MNS", "PRS", "SND", "TOP", "TWR" }, reserved);

        Assert.Equal(27, Registry.Find("DAC")!.ShippedRooms);
        Assert.Equal(0, Registry.Find("GDN")!.ShippedRooms);
    }

    [Fact]
    public void A_room_from_a_reserved_area_converts_with_no_details()
    {
        var layout = new Layout("x", 0, new[] { new Room("GDN_000", 1, 1, false, 0) });

        ConversionReport report = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry));

        Assert.True(report.CanWrite);
        Assert.Null(Assert.Single(report.Project.Rooms).Details);
        Assert.Equal(new[] { "GDN_000" }, report.RoomsWithoutDetails);
    }

    [Fact]
    public void An_unknown_area_and_a_bad_index_are_reported_with_the_room()
    {
        var layout = new Layout("x", 0, new[]
        {
            new Room("ABC_001", 1, 2, false, 0),
            new Room("DAC_9", 3, 4, false, 0),
            new Room("STR_000", 0, 0, false, 26),
        });

        ConversionReport report = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry));

        Assert.False(report.CanWrite);
        Assert.Equal(2, report.Problems.Count);
        Assert.Contains(report.Problems, problem => problem.RoomName == "ABC_001"
            && problem.X == 1 && problem.Z == 2
            && problem.Reason.Contains("not in the area list", StringComparison.Ordinal));
        Assert.Contains(report.Problems, problem => problem.RoomName == "DAC_9"
            && problem.Reason.Contains("3 digits", StringComparison.Ordinal));
        Assert.Equal(1, report.Project.RoomCount);
        Assert.Equal(1, report.RoomsWithDetails);
    }

    [Fact]
    public void Expanded_rooms_take_the_layout_position_not_the_base_map_position()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        Room record = layout.Rooms.Single(room => room.Name == "STR_000");

        Project project = ProjectConverter.FromLayout(layout, Registry, TestData.Pool(Registry)).Project;
        ProjectRoom room = project.Rooms.Single(entry => entry.Name.Text == "STR_000");

        Assert.Equal(record.X, room.X);
        Assert.Equal(record.Z, room.Z);
        Assert.NotEqual(TestData.Pool(Registry).Rooms.Single(entry => entry.Name.Text == "STR_000").X, room.X);
    }
}
