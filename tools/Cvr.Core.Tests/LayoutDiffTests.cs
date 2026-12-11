using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutDiffTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    private static RoomPool Pool() => TestData.Pool(Registry);

    private static Project Map000()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        return ProjectConverter.FromLayout(layout, Registry, Pool()).Project;
    }

    [Fact]
    public void Two_copies_of_one_layout_have_no_differences()
    {
        LayoutDiffResult diff = LayoutDiff.Compare(Map000(), Map000());

        Assert.True(diff.IsEmpty);
        Assert.Equal(0, diff.Total);
    }

    [Fact]
    public void A_move_is_one_moved_room_with_both_cells()
    {
        Project before = Map000();
        Project after = LayoutEditor.Move(before, "DAC_005", 24, -6);

        LayoutDiffResult diff = LayoutDiff.Compare(before, after);

        RoomChange change = Assert.Single(diff.Changes);
        Assert.Equal(RoomChangeKind.Moved, change.Kind);
        Assert.Equal("DAC_005", change.Room);
        ProjectRoom was = LayoutEditor.Find(before, "DAC_005");
        Assert.Equal((was.X, was.Z), (change.FromX!.Value, change.FromZ!.Value));
        Assert.Equal((24, -6), (change.ToX!.Value, change.ToZ!.Value));
        Assert.Equal(1, diff.Moved);
        Assert.Contains("moved", change.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_removed_room_and_an_added_room_are_told_apart()
    {
        Project before = Map000();
        Project without = LayoutEditor.Remove(before, "DAC_005");
        Project after = LayoutEditor.Add(without, "MET", 40, 40, Registry, Pool());

        LayoutDiffResult diff = LayoutDiff.Compare(before, after);

        Assert.Equal(1, diff.Removed);
        Assert.Equal(1, diff.Added);
        Assert.Contains(diff.Changes, change => change.Kind == RoomChangeKind.Removed && change.Room == "DAC_005");
        Assert.Contains(diff.Changes, change => change.Kind == RoomChangeKind.Added && change.Room == "MET_049");
    }

    [Fact]
    public void A_save_flag_is_a_changed_room_not_a_moved_one()
    {
        Project before = Map000();
        Assert.True(LayoutEditor.Find(before, "DAC_005").Save);
        Project after = LayoutEditor.SetSave(before, "DAC_005", false);

        LayoutDiffResult diff = LayoutDiff.Compare(before, after);

        RoomChange change = Assert.Single(diff.Changes);
        Assert.Equal(RoomChangeKind.Changed, change.Kind);
        Assert.Equal(0, diff.Moved);
        Assert.Equal(1, diff.Changed);
        Assert.Contains("save", change.Fields);
    }

    [Fact]
    public void Room_order_is_not_a_difference()
    {
        Project before = Map000();
        var reversed = before.Rooms.Reverse().ToArray();
        var after = new Project(reversed, before.SourceLayout);

        Assert.True(LayoutDiff.Compare(before, after).IsEmpty);
    }
}
