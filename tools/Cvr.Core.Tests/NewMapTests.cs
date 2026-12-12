using Cvr.Core.Authoring;
using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// A layout from nothing: an empty file, rooms one at a time, and doors that meet.
/// The proof walks the whole path a person walks: 6 rooms, every door paired, the
/// validator clean, a .cvr written, and the bytes read back.
/// </summary>
public sealed class NewMapTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-new-map", Guid.NewGuid().ToString("n"));

    private static AreaRegistry Registry => TestData.Areas();

    private static RoomPool Pool => TestData.Pool(Registry);

    public NewMapTests()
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

    /// <summary>A 1x1 room with two doors, which is what the middle of a chain needs.</summary>
    private static RoomSpec TwoDoors(Direction first, Direction second) =>
        RoomSpec.With(1, 1, RoomSpec.DoorOn(1, 1, first), RoomSpec.DoorOn(1, 1, second));

    /// <summary>Add a one-door room and hand back the project.</summary>
    private static Project AddOneDoor(Project project, string area, int x, int z, Direction side)
    {
        RoomName name = RoomName.ForArea(area, LayoutEditor.NextFreeIndex(project, area) ?? 0);

        return LayoutEditor.Place(project, name, x, z, false, RoomSpec.OneDoor(1, 1, side).ToDetails());
    }

    [Fact]
    public void A_new_map_has_no_rooms_and_keeps_its_file_name()
    {
        Project project = NewMap.Create("NEW_000.cvr");

        Assert.Empty(project.Rooms);
        Assert.Equal("NEW_000.cvr", project.SourceLayout);
        Assert.False(NewMap.Check(project, Registry, Pool).HasErrors);
    }

    [Fact]
    public void A_name_with_a_path_or_another_extension_is_refused()
    {
        Assert.Equal("NEW_000.cvr", NewMap.CheckFileName("  NEW_000.cvr "));
        Assert.Contains("is a path", Assert.Throws<LayoutEditException>(() => NewMap.CheckFileName("C:/work/NEW.cvr")).Message, StringComparison.Ordinal);
        Assert.Contains("is a path", Assert.Throws<LayoutEditException>(() => NewMap.CheckFileName("../NEW.cvr")).Message, StringComparison.Ordinal);
        Assert.Contains("ends in .cvr", Assert.Throws<LayoutEditException>(() => NewMap.CheckFileName("NEW.json")).Message, StringComparison.Ordinal);
        Assert.Contains("name the new map", Assert.Throws<LayoutEditException>(() => NewMap.CheckFileName("")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_is_already_in_Maps_is_refused_so_a_shipped_file_is_kept()
    {
        string maps = Path.Combine(_root, "Maps");
        Directory.CreateDirectory(maps);
        File.WriteAllText(Path.Combine(maps, "MAP_000.cvr"), "a shipped layout");

        LayoutEditException error = Assert.Throws<LayoutEditException>(() => NewMap.RefuseExisting("MAP_000.cvr", maps));

        Assert.Contains("already in", error.Message, StringComparison.Ordinal);
        Assert.Contains("pick another name", error.Message, StringComparison.Ordinal);

        // A name that is not there passes, and the shipped file keeps its bytes.
        NewMap.RefuseExisting("NEW_000.cvr", maps);
        Assert.Equal("a shipped layout", File.ReadAllText(Path.Combine(maps, "MAP_000.cvr")));
    }

    [Fact]
    public void A_room_takes_the_next_free_name_and_its_entered_size_and_door()
    {
        Project project = NewMap.Create("NEW_000.cvr");

        project = NewMap.Add(project, "DAC", 0, 0, RoomSpec.OneDoor(2, 1, Direction.Right), Registry, Pool);

        ProjectRoom room = Assert.Single(project.Rooms);

        Assert.Equal("DAC_000", room.Name.Text);
        Assert.Equal(2, room.Details!.Width);
        Assert.Equal(1, room.Details.Height);
        Assert.Equal(new Door(1, 0, Direction.Right), Assert.Single(room.Details.Doors));
    }

    [Fact]
    public void The_base_map_fills_in_size_and_doors_when_no_size_is_entered()
    {
        Project project = NewMap.Create("NEW_000.cvr");

        project = NewMap.Add(project, "DAC", 0, 0, null, Registry, Pool);

        ProjectRoom room = Assert.Single(project.Rooms);
        ProjectRoom baseRoom = Pool.Rooms.First(candidate => candidate.Name.Text == room.Name.Text);

        Assert.NotNull(room.Details);
        Assert.Equal(baseRoom.Details!.Width, room.Details!.Width);
        Assert.Equal(baseRoom.Details.Doors.Count, room.Details.Doors.Count);
    }

    [Fact]
    public void A_room_that_would_cover_another_room_is_refused()
    {
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "DAC", 0, 0, Direction.Right);

        LayoutEditException error = Assert.Throws<LayoutEditException>(() =>
            NewMap.Add(project, "DAC", 0, 0, RoomSpec.OneDoor(1, 1, Direction.Left), Registry, Pool));

        Assert.Contains("already owns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_side_with_no_door_faces_nothing_and_is_refused()
    {
        // The start room has its one door on the right, so pairing on the left has
        // no door to meet.
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "STR", 0, 0, Direction.Right);

        LayoutEditException error = Assert.Throws<LayoutEditException>(() =>
            NewMap.Pair(project, "STR_000", Direction.Left, "DAC", null, Registry, Pool));

        Assert.Contains("no door on its left side", error.Message, StringComparison.Ordinal);
        Assert.Contains("face a wall", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_room_with_no_door_back_is_refused()
    {
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "STR", 0, 0, Direction.Right);

        // A room whose only door is on the right cannot meet a door on its left.
        LayoutEditException error = Assert.Throws<LayoutEditException>(() =>
            NewMap.Pair(project, "STR_000", Direction.Right, "DAC", RoomSpec.OneDoor(1, 1, Direction.Right), Registry, Pool));

        Assert.Contains("no left door", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Pairing_puts_the_room_next_to_the_door_and_both_doors_meet()
    {
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "STR", 0, 0, Direction.Right);

        project = NewMap.Pair(project, "STR_000", Direction.Right, "DAC", RoomSpec.OneDoor(1, 1, Direction.Left), Registry, Pool);

        ProjectRoom start = LayoutEditor.Find(project, "STR_000");
        ProjectRoom next = LayoutEditor.Find(project, project.Rooms[^1].Name.Text);

        Assert.Equal(start.X + 1, next.X);
        Assert.Equal(start.Z, next.Z);

        ValidationReport report = NewMap.Check(project, Registry, Pool);

        Assert.Empty(report.WithCode(FindingCodes.DoorNoRoom));
        Assert.Empty(report.WithCode(FindingCodes.DoorUnmatched));
    }

    [Fact]
    public void Pairing_refuses_when_the_only_cell_is_taken()
    {
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "STR", 0, 0, Direction.Right);
        project = AddOneDoor(project, "DAC", 1, 0, Direction.Left);

        LayoutEditException error = Assert.Throws<LayoutEditException>(() =>
            NewMap.Pair(project, "STR_000", Direction.Right, "MET", RoomSpec.OneDoor(1, 1, Direction.Left), Registry, Pool));

        Assert.Contains("already owns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_map_with_no_start_room_is_refused_by_the_validator_finding()
    {
        // A room with no doors, so the start room is the only thing wrong.
        Project project = NewMap.Create("NEW_000.cvr");
        project = NewMap.Add(project, "DAC", 0, 0, RoomSpec.With(1, 1), Registry, Pool);

        LayoutEditException error = Assert.Throws<LayoutEditException>(() => NewMap.RequireClean(project, Registry, Pool));

        Assert.Contains(FindingCodes.StartRoomMissing, error.Message, StringComparison.Ordinal);
        Assert.Contains("STR_000", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_nearest_free_cell_is_the_cell_asked_for_when_it_is_free()
    {
        Project project = AddOneDoor(NewMap.Create("NEW_000.cvr"), "STR", 0, 0, Direction.Right);

        Assert.Equal((5, 5), LayoutEditor.NearestFreeCell(project, 5, 5, 1, 1));

        // The cell asked for is taken, so the answer is the cell next to it.
        (int x, int z) = LayoutEditor.NearestFreeCell(project, 0, 0, 1, 1);

        Assert.NotEqual((0, 0), (x, z));
        Assert.Equal(1, Math.Max(Math.Abs(x), Math.Abs(z)));
    }

    /// <summary>
    /// The explorer proof: 3 DAC rooms, 2 MET rooms, one save room and a start room,
    /// every door paired. It must validate with no error and no warning, and the
    /// file it writes must read back with the same rooms.
    /// </summary>
    [Fact]
    public void Six_rooms_with_every_door_paired_validate_clean_and_write_a_layout_file()
    {
        Project project = NewMap.Create("NEW_000.cvr");

        project = NewMap.Add(project, "STR", 0, 0, RoomSpec.OneDoor(1, 1, Direction.Right), Registry, Pool);
        // Every room in the chain has a door for the room before it and a door for
        // the room after it, so no door is left facing nothing.
        project = NewMap.Pair(project, "STR_000", Direction.Right, "DAC", TwoDoors(Direction.Left, Direction.Right), Registry, Pool);
        project = NewMap.Pair(project, "DAC_000", Direction.Right, "DAC", TwoDoors(Direction.Left, Direction.Right), Registry, Pool);
        project = NewMap.Pair(project, "DAC_001", Direction.Right, "DAC", TwoDoors(Direction.Left, Direction.Up), Registry, Pool);
        project = NewMap.Pair(project, "DAC_002", Direction.Up, "MET", TwoDoors(Direction.Down, Direction.Right), Registry, Pool);
        project = NewMap.Pair(project, "MET_000", Direction.Right, "MET", RoomSpec.OneDoor(1, 1, Direction.Left), Registry, Pool);
        project = LayoutEditor.SetSave(project, "DAC_001", true);

        ValidationReport report = NewMap.Check(project, Registry, Pool);

        Assert.True(report.IsClean, string.Join("\n", report.Findings.Select(finding => $"{finding.Code} {finding.Message}")));
        Assert.Equal(6, project.RoomCount);
        Assert.Equal(1, project.SaveRoomCount);
        Assert.Equal(3, project.Areas.First(area => area.Area == "DAC").Rooms);
        Assert.Equal(2, project.Areas.First(area => area.Area == "MET").Rooms);

        string path = Path.Combine(_root, "NEW_000.cvr");

        CvrLayoutWriter.Write(ProjectConverter.ToLayout(project), path);

        Layout written = CvrLayoutReader.Read(path);

        Assert.Equal(6, written.RoomCount);
        Assert.Equal(1, written.SaveRoomCount);
        Assert.True(new FileInfo(path).Length > 0);
        Assert.Equal(project.Rooms.Select(room => room.Name.Text), written.Rooms.Select(room => room.Name));
    }

    [Fact]
    public void A_broken_map_is_refused_with_the_first_finding()
    {
        Project project = NewMap.Create("NEW_000.cvr");
        project = AddOneDoor(project, "STR", 0, 0, Direction.Right);

        // A room placed far away leaves the start room's door facing nothing.
        project = AddOneDoor(project, "DAC", 40, 40, Direction.Right);

        LayoutEditException error = Assert.Throws<LayoutEditException>(() => NewMap.RequireClean(project, Registry, Pool));

        Assert.Contains(FindingCodes.DoorNoRoom, error.Message, StringComparison.Ordinal);
    }
}
