using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The writer, tested on the game's own two layout files. The folder comes from
/// <c>CVR_GAMES</c> and the tests fail when it is not there.
/// </summary>
public class LayoutWriteTests
{
    private static string Maps =>
        Path.Combine(Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR", "CVR", "Maps");

    private static string Real(string name)
    {
        string path = Path.Combine(Maps, name);
        Assert.True(File.Exists(path), $"the game's own layout is not there: {path}");
        return path;
    }

    [Theory]
    [InlineData("MAP_000.cvr", 118, 2040)]
    [InlineData("MAP_001.cvr", 122, 2128)]
    public void A_real_layout_writes_back_byte_for_byte(string name, int rooms, int bytes)
    {
        byte[] source = File.ReadAllBytes(Real(name));
        Layout layout = CvrLayoutReader.Read(source, name);

        byte[] written = CvrLayoutWriter.Write(layout);

        Assert.Equal(rooms, layout.RoomCount);
        Assert.Equal(bytes, source.Length);
        Assert.Equal(source, written);
    }

    [Fact]
    public void Moving_one_room_changes_only_that_record()
    {
        byte[] source = File.ReadAllBytes(Real("MAP_000.cvr"));
        Layout layout = CvrLayoutReader.Read(source, "MAP_000.cvr");
        Room before = Assert.Single(layout.Rooms, room => room.Name == "DAC_000");

        Layout moved = CvrLayoutWriter.Move(layout, "DAC_000", 5, 5);
        byte[] written = CvrLayoutWriter.Write(moved);

        Room after = Assert.Single(moved.Rooms, room => room.Name == "DAC_000");
        int start = before.OffsetInFile;
        int length = CvrLayoutWriter.RecordLength("DAC_000".Length);

        Assert.Equal(source.Length, written.Length);
        Assert.Equal(source.AsSpan(0, start).ToArray(), written.AsSpan(0, start).ToArray());
        Assert.Equal(source.AsSpan(start + length).ToArray(), written.AsSpan(start + length).ToArray());

        // Inside the record: the same name, the same save flag, a new X and Z.
        Assert.Equal(source[start], written[start]);
        Assert.Equal(source.AsSpan(start + 1, 7).ToArray(), written.AsSpan(start + 1, 7).ToArray());
        Assert.Equal(5, after.X);
        Assert.Equal(5, after.Z);
        Assert.Equal(before.SaveRoom, after.SaveRoom);
        Assert.Equal(start, after.OffsetInFile);
        Assert.Equal(layout.Rooms.Select(room => room.OffsetInFile), moved.Rooms.Select(room => room.OffsetInFile));
    }

    [Fact]
    public void The_written_copy_reads_back_with_the_room_in_its_new_place()
    {
        byte[] source = File.ReadAllBytes(Real("MAP_000.cvr"));
        Layout layout = CvrLayoutReader.Read(source, "MAP_000.cvr");

        byte[] written = CvrLayoutWriter.Write(CvrLayoutWriter.Move(layout, "DAC_000", 5, 5));
        Layout back = CvrLayoutReader.Read(written, "the copy");

        Assert.Equal(118, back.RoomCount);
        Room placed = Assert.Single(back.Rooms, room => room.Name == "DAC_000");
        Assert.Equal(5, placed.X);
        Assert.Equal(5, placed.Z);

        Assert.Equal(
            layout.Rooms.Where(room => room.Name != "DAC_000").Select(room => (room.Name, room.X, room.Z, room.SaveRoom)),
            back.Rooms.Where(room => room.Name != "DAC_000").Select(room => (room.Name, room.X, room.Z, room.SaveRoom)));
    }

    [Fact]
    public void A_room_that_is_not_there_is_refused_with_a_sentence()
    {
        Layout layout = CvrLayoutReader.Read(Real("MAP_000.cvr"));

        LayoutWriteException error = Assert.Throws<LayoutWriteException>(() => CvrLayoutWriter.Move(layout, "NOPE_000", 1, 1));

        Assert.Contains("NOPE_000", error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was moved", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_with_no_name_is_refused()
    {
        LayoutWriteException error = Assert.Throws<LayoutWriteException>(
            () => CvrLayoutWriter.Write(Layout("")));

        Assert.Contains("no name", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_is_not_ascii_is_refused()
    {
        LayoutWriteException error = Assert.Throws<LayoutWriteException>(
            () => CvrLayoutWriter.Write(Layout("DAC_000\u00e9")));

        Assert.Contains("ASCII", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_longer_than_the_format_holds_is_refused()
    {
        LayoutWriteException error = Assert.Throws<LayoutWriteException>(
            () => CvrLayoutWriter.Write(Layout(new string('A', CvrLayoutWriter.MaxNameBytes + 1))));

        Assert.Contains("255", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_rooms_with_one_name_are_refused()
    {
        LayoutWriteException error = Assert.Throws<LayoutWriteException>(
            () => CvrLayoutWriter.Write(Layout("DAC_000", "DAC_000")));

        Assert.Contains("already holds that name", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cut_short_file_is_refused_before_it_is_written()
    {
        byte[] source = File.ReadAllBytes(Real("MAP_000.cvr"));
        byte[] cut = source[..^3];

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(cut, "cut.cvr"));

        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A layout of the given room names, all at the origin.</summary>
    private static Layout Layout(params string[] names)
    {
        var rooms = new List<Room>(names.Length);
        int offset = CvrLayoutReader.HeaderLength;

        foreach (string name in names)
        {
            rooms.Add(new Room(name, 0, 0, false, offset));
            offset += CvrLayoutWriter.RecordLength(name.Length);
        }

        return new Layout("test", offset, rooms);
    }
}
