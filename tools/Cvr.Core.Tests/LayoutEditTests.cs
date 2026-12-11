using Cvr.Core.Content;
using Cvr.Core.Editing;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutEditTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    private static RoomPool Pool() => TestData.Pool(Registry);

    private static Project Map000()
    {
        Layout layout = CvrLayoutReader.Read(TestData.Fixture("MAP_000.cvr"));
        return ProjectConverter.FromLayout(layout, Registry, Pool()).Project;
    }

    [Fact]
    public void Move_puts_one_room_on_a_new_cell_and_leaves_the_rest()
    {
        Project before = Map000();
        Project after = LayoutEditor.Move(before, "STR_000", 4, 0);

        Assert.Equal(0, LayoutEditor.Find(before, "STR_000").X);
        Assert.Equal(4, LayoutEditor.Find(after, "STR_000").X);
        Assert.Equal(before.RoomCount, after.RoomCount);

        for (int index = 0; index < before.RoomCount; index++)
        {
            if (string.Equals(before.Rooms[index].Name.Text, "STR_000", StringComparison.Ordinal)) continue;

            Assert.Equal(before.Rooms[index], after.Rooms[index]);
        }
    }

    [Fact]
    public void Move_to_a_cell_another_room_owns_shows_up_in_validation()
    {
        Project before = Map000();
        ProjectRoom occupied = LayoutEditor.Find(before, "UMZ_017");
        Project after = LayoutEditor.Move(before, "STR_000", occupied.X, occupied.Z);

        ValidationReport report = LayoutValidator.Validate(ValidationInput.FromProject(after), Registry, Pool());

        Assert.True(report.HasErrors);
        Assert.Contains(report.Findings, finding => finding.Code is FindingCodes.RoomOverlap or FindingCodes.DuplicateCell);
    }

    [Fact]
    public void Move_of_a_missing_room_is_refused()
    {
        LayoutEditException error = Assert.Throws<LayoutEditException>(() => LayoutEditor.Move(Map000(), "DAC_900", 0, 0));

        Assert.Contains("DAC_900", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Add_takes_the_first_free_index()
    {
        Project before = Map000();
        Project after = LayoutEditor.Add(before, "DAC", 30, 30, Registry, Pool());

        ProjectRoom added = after.Rooms[^1];
        Assert.Equal("DAC_027", added.Name.Text);
        Assert.Equal((30, 30), (added.X, added.Z));
        Assert.Null(added.Details);
        Assert.False(added.Save);
        Assert.Equal(before.RoomCount + 1, after.RoomCount);
    }

    [Fact]
    public void Add_reuses_an_index_that_was_freed_and_fills_base_map_details()
    {
        Project removed = LayoutEditor.Remove(Map000(), "DAC_005");
        Project added = LayoutEditor.Add(removed, "DAC", 30, 30, Registry, Pool());

        ProjectRoom room = added.Rooms[^1];
        Assert.Equal("DAC_005", room.Name.Text);
        Assert.NotNull(room.Details);
    }

    [Fact]
    public void Add_refuses_an_area_code_that_does_not_exist()
    {
        LayoutEditException error = Assert.Throws<LayoutEditException>(() => LayoutEditor.Add(Map000(), "XYZ", 0, 0, Registry, Pool()));

        Assert.Contains("not an area code", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Remove_drops_one_room()
    {
        Project before = Map000();
        Project after = LayoutEditor.Remove(before, "DAC_005");

        Assert.Equal(before.RoomCount - 1, after.RoomCount);
        Assert.DoesNotContain(after.Rooms, room => string.Equals(room.Name.Text, "DAC_005", StringComparison.Ordinal));
    }

    [Fact]
    public void Save_sets_and_clears_the_flag()
    {
        Project set = LayoutEditor.SetSave(Map000(), "DAC_005", true);
        Assert.True(LayoutEditor.Find(set, "DAC_005").Save);

        Project cleared = LayoutEditor.SetSave(set, "DAC_005", false);
        Assert.False(LayoutEditor.Find(cleared, "DAC_005").Save);
    }

    [Fact]
    public void A_moved_project_is_written_and_reads_back_the_same()
    {
        Project after = LayoutEditor.Move(Map000(), "STR_000", 4, 0);
        Layout expected = ProjectConverter.ToLayout(after);

        string path = Path.Combine(Path.GetTempPath(), "cvr-edit-" + Guid.NewGuid().ToString("n") + ".cvr");

        try
        {
            CvrLayoutWriter.Write(expected, path);
            Layout actual = CvrLayoutReader.Read(path);

            Assert.Equal(2040, actual.ByteLength);
            Assert.Equal(expected.RoomCount, actual.RoomCount);
            Assert.Equal((4, 0), (actual.FirstRoom!.X, actual.FirstRoom.Z));

            for (int index = 0; index < expected.RoomCount; index++)
            {
                Assert.Equal(expected.Rooms[index].Name, actual.Rooms[index].Name);
                Assert.Equal(expected.Rooms[index].X, actual.Rooms[index].X);
                Assert.Equal(expected.Rooms[index].Z, actual.Rooms[index].Z);
                Assert.Equal(expected.Rooms[index].SaveRoom, actual.Rooms[index].SaveRoom);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void An_unchanged_project_writes_the_shipped_bytes()
    {
        Layout layout = ProjectConverter.ToLayout(Map000());
        string path = Path.Combine(Path.GetTempPath(), "cvr-golden-" + Guid.NewGuid().ToString("n") + ".cvr");

        try
        {
            CvrLayoutWriter.Write(layout, path);

            Assert.Equal(File.ReadAllBytes(TestData.Fixture("MAP_000.cvr")), File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_backup_holds_the_bytes_that_were_there()
    {
        string path = Path.Combine(Path.GetTempPath(), "cvr-backup-" + Guid.NewGuid().ToString("n") + ".cvr");
        byte[] original = { 1, 2, 3, 4, 5 };

        try
        {
            File.WriteAllBytes(path, original);
            BackupRecord? backup = FileBackup.Create(path);

            Assert.NotNull(backup);
            Assert.Equal(path + ".bak", backup!.Path);
            Assert.Equal(original, File.ReadAllBytes(backup.Path));
            Assert.Equal(FileBackup.HashBytes(original), backup.Sha256);

            File.Delete(path);
            Assert.Null(FileBackup.Create(path));
        }
        finally
        {
            foreach (string file in new[] { path, path + ".bak" })
            {
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }
}
