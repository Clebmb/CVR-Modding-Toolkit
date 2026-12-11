using System.Text;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutReaderTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    private static Dictionary<string, int> AreaCounts(Layout layout) =>
        layout.Areas.ToDictionary(area => area.Area, area => area.Rooms);

    [Fact]
    public void Map000_holds_118_rooms()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_000.cvr"));

        Assert.Equal(118, layout.RoomCount);
        Assert.Equal(2040, layout.ByteLength);
    }

    [Fact]
    public void Map000_area_counts_match_the_pool()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_000.cvr"));

        Dictionary<string, int> counts = AreaCounts(layout);
        Assert.Equal(6, counts.Count);
        Assert.Equal(1, counts["STR"]);
        Assert.Equal(27, counts["DAC"]);
        Assert.Equal(32, counts["UMZ"]);
        Assert.Equal(49, counts["MET"]);
        Assert.Equal(3, counts["END"]);
        Assert.Equal(6, counts[RoomNames.Transition]);
        Assert.Equal(layout.RoomCount, counts.Values.Sum());
    }

    [Fact]
    public void Map000_starts_at_the_origin_and_ends_with_a_transition_room()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_000.cvr"));

        Room first = Assert.IsType<Room>(layout.FirstRoom);
        Assert.Equal("STR_000", first.Name);
        Assert.Equal(0, first.X);
        Assert.Equal(0, first.Z);
        Assert.False(first.SaveRoom);

        Room last = Assert.IsType<Room>(layout.LastRoom);
        Assert.Equal("Transition.5", last.Name);
        Assert.Equal(-13, last.X);
        Assert.Equal(-5, last.Z);
    }

    [Fact]
    public void Map000_has_11_save_rooms()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_000.cvr"));

        Assert.Equal(11, layout.SaveRoomCount);
        Assert.All(layout.Rooms.Where(room => room.SaveRoom), room => Assert.True(room.Area != RoomNames.Transition));
    }

    [Fact]
    public void Map001_holds_122_rooms_with_ten_transition_rooms()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_001.cvr"));

        Assert.Equal(122, layout.RoomCount);
        Assert.Equal(2128, layout.ByteLength);
        Assert.Equal(11, layout.SaveRoomCount);

        Dictionary<string, int> counts = AreaCounts(layout);
        Assert.Equal(10, counts[RoomNames.Transition]);
        Assert.Equal(1, counts["STR"]);
        Assert.Equal(27, counts["DAC"]);
        Assert.Equal(32, counts["UMZ"]);
        Assert.Equal(49, counts["MET"]);
        Assert.Equal(3, counts["END"]);

        Room last = Assert.IsType<Room>(layout.LastRoom);
        Assert.Equal("Transition.9", last.Name);
        Assert.Equal(-2, last.X);
        Assert.Equal(20, last.Z);
    }

    [Fact]
    public void MapBase_is_a_header_with_no_rooms()
    {
        Layout layout = CvrLayoutReader.Read(Fixture("MAP_Base.cvr"));

        Assert.Equal(0, layout.RoomCount);
        Assert.Equal(6, layout.ByteLength);
        Assert.Empty(layout.Areas);
        Assert.Null(layout.FirstRoom);
        Assert.Null(layout.LastRoom);
    }

    [Fact]
    public void Bad_header_fails_with_a_clear_message()
    {
        byte[] bytes = Encoding.ASCII.GetBytes("NOTMAP");
        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "evil.cvr"));

        Assert.Equal(0, error.Offset);
        Assert.Contains("evil.cvr", error.Message, StringComparison.Ordinal);
        Assert.Contains("CVRMAP", error.Message, StringComparison.Ordinal);
        Assert.Contains("NOTMAP", error.Message, StringComparison.Ordinal);
    }
}
