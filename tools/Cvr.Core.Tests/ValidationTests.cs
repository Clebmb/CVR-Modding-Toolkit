using Cvr.Core.Content;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

public class ValidationTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    private static ValidationRoom Room(string name, int x, int z, bool save = false, RoomDetails? details = null, int? offset = null) =>
        new(name, x, z, save, details, offset);

    private static RoomDetails Details(int width, int height, RoomType type = RoomType.Normal, params Door[] doors) =>
        new(width, height, type, doors, "None", 10, false, false);

    private static ValidationReport Check(params ValidationRoom[] rooms) =>
        LayoutValidator.Validate(new ValidationInput("test.cvr", rooms), Registry);

    [Fact]
    public void A_clean_layout_reports_nothing()
    {
        string[] areas = { "STR", "DAC", "UMZ", "MET", "END" };
        int[] counts = { 1, 27, 32, 49, 3 };
        var rooms = new List<ValidationRoom>();

        for (int area = 0; area < areas.Length; area++)
        {
            for (int index = 0; index < counts[area]; index++)
            {
                rooms.Add(Room($"{areas[area]}_{index:D3}", index * 2, area * 12));
            }
        }

        ValidationReport report = LayoutValidator.Validate(new ValidationInput("clean.cvr", rooms), Registry);

        Assert.True(report.IsClean, string.Join("; ", report.Findings.Select(finding => $"{finding.Code} {finding.Message}")));
    }

    [Fact]
    public void A_name_outside_the_grammar_is_an_error_at_its_offset()
    {
        ValidationReport report = Check(Room("DAC_1", 0, 0, offset: 6), Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.NameInvalid));
        Assert.True(finding.IsError);
        Assert.Equal(6, finding.Offset);
        Assert.Contains("3 digits", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_duplicate_name_is_an_error_naming_both_rooms()
    {
        ValidationReport report = Check(Room("DAC_000", 0, 0, offset: 6), Room("DAC_000", 9, 9, offset: 30), Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.DuplicateName));
        Assert.True(finding.IsError);
        Assert.Equal(30, finding.Offset);
        Assert.Contains("offset 6", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_rooms_on_one_cell_is_an_error()
    {
        ValidationReport report = Check(Room("DAC_000", 3, 3), Room("DAC_001", 3, 3), Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.DuplicateCell));
        Assert.True(finding.IsError);
        Assert.Contains("(3, 3)", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Overlapping_footprints_are_an_error()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(2, 1)),
            Room("DAC_001", 1, 0),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.RoomOverlap));
        Assert.True(finding.IsError);
        Assert.Contains("DAC_000", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_door_into_empty_space_is_an_error()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(2, 1, doors: new Door(1, 0, Direction.Right))),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.DoorNoRoom));
        Assert.True(finding.IsError);
        Assert.Contains("(2, 0)", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_door_that_faces_a_room_with_no_door_back_is_a_warning()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(2, 1, doors: new Door(1, 0, Direction.Right))),
            Room("DAC_022", 2, 0, details: Details(1, 1)),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.DoorUnmatched));
        Assert.False(finding.IsError);
        Assert.Contains("DAC_022", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Doors_that_face_each_other_are_not_reported()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(2, 1, doors: new Door(1, 0, Direction.Right))),
            Room("DAC_022", 2, 0, details: Details(1, 1, doors: new Door(0, 0, Direction.Left))),
            Room("STR_000", 40, 40));

        Assert.Empty(report.WithCode(FindingCodes.DoorUnmatched));
        Assert.Empty(report.WithCode(FindingCodes.DoorNoRoom));
        Assert.False(report.HasErrors);
    }

    [Fact]
    public void Too_many_doors_for_the_perimeter_is_an_error()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(1, 1, doors: new[]
            {
                new Door(0, 0, Direction.Left), new Door(0, 0, Direction.Right),
                new Door(0, 0, Direction.Up), new Door(0, 0, Direction.Down),
                new Door(0, 0, Direction.Left),
            })),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.TooManyDoors));
        Assert.True(finding.IsError);
        Assert.Contains("fits 4", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_door_outside_the_room_is_a_warning()
    {
        ValidationReport report = Check(
            Room("DAC_000", 0, 0, details: Details(1, 1, doors: new Door(1, 0, Direction.Right))),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.DoorOutsideRoom));
        Assert.False(finding.IsError);
    }

    [Fact]
    public void A_layout_without_the_start_room_is_an_error()
    {
        ValidationReport report = Check(Room("DAC_000", 0, 0));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.StartRoomMissing));
        Assert.True(finding.IsError);
        Assert.Contains("STR_000", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_layout_is_a_warning()
    {
        ValidationReport report = Check();

        Finding finding = Assert.Single(report.Findings);
        Assert.Equal(FindingCodes.EmptyLayout, finding.Code);
        Assert.False(finding.IsError);
        Assert.False(report.HasErrors);
    }

    [Fact]
    public void A_reserved_area_code_is_a_warning_with_its_count()
    {
        ValidationReport report = Check(Room("GDN_000", 0, 0), Room("GDN_001", 2, 0), Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.AreaReserved));
        Assert.False(finding.IsError);
        Assert.Contains("2 room(s)", finding.Message, StringComparison.Ordinal);
        Assert.Contains("GDN", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_count_that_differs_from_the_game_is_a_warning()
    {
        // Every area the game ships has a room here, so this reads as a full castle
        // with rooms missing, and the count is worth a warning.
        ValidationReport report = Check(
            Room("DAC_000", 0, 0),
            Room("MET_000", 100, 0),
            Room("UMZ_000", 200, 0),
            Room("END_000", 300, 0),
            Room("STR_000", 400, 0));

        // One finding per area that is short of its shipped count, and STR is right.
        Finding[] findings = report.WithCode(FindingCodes.AreaRoomCount).ToArray();

        Assert.Equal(4, findings.Length);
        Assert.All(findings, finding => Assert.False(finding.IsError));

        Finding dac = findings.First(finding => finding.RoomName == "DAC_000");

        Assert.Contains("1 DAC room", dac.Message, StringComparison.Ordinal);
        Assert.Contains("ships 27", dac.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_small_map_that_uses_two_areas_is_not_told_about_the_shipped_counts()
    {
        // A map made from nothing holds a few rooms on purpose. The shipped counts
        // describe the shipped castle, not this one.
        ValidationReport report = Check(Room("DAC_000", 0, 0), Room("MET_000", 100, 0), Room("STR_000", 200, 0));

        Assert.Empty(report.WithCode(FindingCodes.AreaRoomCount));
    }

    [Fact]
    public void A_room_without_base_map_data_is_a_warning()
    {
        RoomPool pool = TestData.Pool(Registry);
        ValidationReport report = LayoutValidator.Validate(
            new ValidationInput("test.cvr", new[]
            {
                Room("GDN_000", 0, 0),
                Room("STR_000", 40, 40, details: Details(1, 1)),
            }),
            Registry,
            pool);

        Assert.Single(report.WithCode(FindingCodes.NoBaseData));
        Assert.False(report.HasErrors);
    }

    [Fact]
    public void A_transition_that_does_not_join_two_rooms_is_a_warning()
    {
        ValidationReport report = Check(Room("Transition.3", 0, 0), Room("DAC_000", 1, 0), Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.TransitionNeighbours));
        Assert.False(finding.IsError);
        Assert.Contains("DAC_000", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_flag_on_a_boss_room_is_a_warning()
    {
        ValidationReport report = Check(
            Room("DAC_009", 0, 0, save: true, details: Details(2, 1, RoomType.Boss)),
            Room("STR_000", 40, 40));

        Finding finding = Assert.Single(report.WithCode(FindingCodes.SaveRoomNotNormal));
        Assert.False(finding.IsError);
        Assert.Contains("Boss", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_is_validated_the_same_way_without_offsets()
    {
        var project = new Project(new[]
        {
            new ProjectRoom(RoomName.ForArea("DAC", 0), 0, 0, false, null),
            new ProjectRoom(RoomName.ForArea("DAC", 0), 9, 9, false, null),
        }, "memory");

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(project), Registry);

        Finding duplicate = Assert.Single(report.WithCode(FindingCodes.DuplicateName));
        Assert.Null(duplicate.Offset);
        Assert.True(report.HasErrors);
    }

    [Fact]
    public void The_shipped_map_000_is_clean()
    {
        RoomPool pool = TestData.Pool(Registry);
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromLayout(layout, pool), Registry, pool);

        Assert.False(report.HasErrors);
        Assert.True(report.IsClean, string.Join("; ", report.Findings.Select(finding => $"{finding.Code} {finding.RoomName}")));
    }

    [Fact]
    public void The_shipped_map_001_only_warns_about_rooms_the_base_map_lacks()
    {
        RoomPool pool = TestData.Pool(Registry);
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_001.cvr"));

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromLayout(layout, pool), Registry, pool);

        Assert.False(report.HasErrors);
        Assert.Equal(9, report.WarningCount);
        Assert.Equal(3, report.WithCode(FindingCodes.NoBaseData).Count());
        Assert.Equal(6, report.WithCode(FindingCodes.DoorUnmatched).Count());
        Assert.All(report.WithCode(FindingCodes.NoBaseData), finding =>
            Assert.Contains(finding.RoomName, new[] { "Transition.7", "Transition.8", "Transition.9" }));
    }

    [Fact]
    public void The_shipped_base_layout_only_warns_that_it_is_empty()
    {
        RoomPool pool = TestData.Pool(Registry);
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_Base.cvr"));

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromLayout(layout, pool), Registry, pool);

        Finding finding = Assert.Single(report.Findings);
        Assert.Equal(FindingCodes.EmptyLayout, finding.Code);
        Assert.False(report.HasErrors);
    }
}
