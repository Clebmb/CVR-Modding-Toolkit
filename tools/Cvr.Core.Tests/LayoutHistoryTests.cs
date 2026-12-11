using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutHistoryTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    private static RoomPool Pool() => TestData.Pool(Registry);

    private static Project Map000()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        return ProjectConverter.FromLayout(layout, Registry, Pool()).Project;
    }

    [Fact]
    public void A_change_can_be_taken_back_and_put_back()
    {
        Project start = Map000();
        var history = new LayoutHistory(start);

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        Project moved = history.Apply("moved STR_000 to (4, 0)", project => LayoutEditor.Move(project, "STR_000", 4, 0));

        Assert.Equal(4, LayoutEditor.Find(moved, "STR_000").X);
        Assert.True(history.CanUndo);
        Assert.Equal("moved STR_000 to (4, 0)", history.UndoLabel);

        Project back = history.Undo()!;

        Assert.Equal(0, LayoutEditor.Find(back, "STR_000").X);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);

        Project again = history.Redo()!;

        Assert.Equal(4, LayoutEditor.Find(again, "STR_000").X);
        Assert.Same(moved, again);
    }

    [Fact]
    public void Undo_and_redo_at_the_ends_do_nothing()
    {
        var history = new LayoutHistory(Map000());

        Assert.Null(history.Undo());
        Assert.Null(history.Redo());
        Assert.Equal(0, history.UndoCount);
    }

    [Fact]
    public void A_new_change_drops_the_redone_ones()
    {
        var history = new LayoutHistory(Map000());

        history.Apply("one", project => LayoutEditor.Move(project, "STR_000", 2, 0));
        history.Apply("two", project => LayoutEditor.Move(project, "STR_000", 3, 0));
        history.Undo();
        history.Undo();

        history.Apply("three", project => LayoutEditor.Move(project, "STR_000", 5, 0));

        Assert.False(history.CanRedo);
        Assert.Equal(1, history.UndoCount);
    }

    [Fact]
    public void A_refused_change_costs_no_undo_step()
    {
        var history = new LayoutHistory(Map000());

        Assert.Throws<LayoutEditException>(() => history.Apply("missing room", project => LayoutEditor.Move(project, "DAC_900", 0, 0)));

        Assert.False(history.CanUndo);
        Assert.Equal(118, history.Current.RoomCount);
    }

    [Fact]
    public void The_history_stops_at_its_limit_and_forgets_the_oldest_step()
    {
        var history = new LayoutHistory(Map000(), limit: 2);

        history.Apply("one", project => LayoutEditor.Move(project, "STR_000", 1, 0));
        history.Apply("two", project => LayoutEditor.Move(project, "STR_000", 2, 0));
        history.Apply("three", project => LayoutEditor.Move(project, "STR_000", 3, 0));

        Assert.Equal(2, history.UndoCount);
        Assert.Equal("three", history.UndoLabel);
    }

    [Fact]
    public void Reset_drops_the_history_and_keeps_the_layout_it_is_given()
    {
        var history = new LayoutHistory(Map000());

        history.Apply("one", project => LayoutEditor.Move(project, "STR_000", 2, 0));
        history.Undo();
        history.Reset(Map000());

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(118, history.Current.RoomCount);
    }

    [Fact]
    public void Duplicate_puts_a_second_room_of_the_area_beside_the_first()
    {
        Project before = Map000();
        Project after = LayoutEditor.Duplicate(before, "DAC_005", Registry, Pool());

        ProjectRoom copy = after.Rooms[^1];

        Assert.Equal(before.RoomCount + 1, after.RoomCount);
        Assert.StartsWith("DAC_", copy.Name.Text, StringComparison.Ordinal);
        Assert.NotEqual("DAC_005", copy.Name.Text);
        Assert.True(copy.Save == LayoutEditor.Find(before, "DAC_005").Save);
        Assert.Null(copy.Details);
    }

    [Fact]
    public void A_duplicate_never_lands_on_a_room_that_is_already_there()
    {
        Project after = LayoutEditor.Duplicate(Map000(), "DAC_005", Registry, Pool());
        ProjectRoom copy = after.Rooms[^1];

        foreach (ProjectRoom room in after.Rooms.Take(after.RoomCount - 1))
        {
            int width = room.Details?.Width ?? 1;
            int height = room.Details?.Height ?? 1;
            bool overlaps = copy.X < room.X + width && room.X < copy.X + 1
                && copy.Z < room.Z + height && room.Z < copy.Z + 1;

            Assert.False(overlaps, $"{copy.Name.Text} overlaps {room.Name.Text}");
        }
    }
}
