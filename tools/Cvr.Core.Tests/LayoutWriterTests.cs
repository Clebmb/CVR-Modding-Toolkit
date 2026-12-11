using System.Security.Cryptography;
using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;
using Xunit.Abstractions;

namespace Cvr.Core.Tests;

public class LayoutWriterTests
{
    private readonly ITestOutputHelper _output;

    public LayoutWriterTests(ITestOutputHelper output) => _output = output;

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Theory]
    [InlineData("MAP_000.cvr")]
    [InlineData("MAP_001.cvr")]
    [InlineData("MAP_Base.cvr")]
    public void Round_trip_keeps_every_byte(string file)
    {
        byte[] original = File.ReadAllBytes(Fixture(file));
        Layout layout = CvrLayoutReader.Read(original, file);

        byte[] written = CvrLayoutWriter.Write(layout);

        _output.WriteLine($"{file}: {original.Length} bytes, sha256 {Sha256(original)}");

        Assert.Equal(original.Length, written.Length);
        Assert.True(original.AsSpan().SequenceEqual(written), $"{file} changed during the round trip");
        Assert.Equal(Sha256(original), Sha256(written));
    }

    [Fact]
    public void A_moved_room_changes_only_the_bytes_of_its_x()
    {
        byte[] original = File.ReadAllBytes(Fixture("MAP_000.cvr"));
        Layout layout = CvrLayoutReader.Read(original, "MAP_000.cvr");
        Room before = layout.Rooms.Single(room => room.Name == "DAC_001");

        Room[] rooms = layout.Rooms
            .Select(room => ReferenceEquals(room, before)
                ? new Room(room.Name, room.X + 1, room.Z, room.SaveRoom, room.OffsetInFile)
                : room)
            .ToArray();
        var edited = new Layout("edited", layout.ByteLength, rooms);

        byte[] written = CvrLayoutWriter.Write(edited);
        int[] different = Enumerable.Range(0, original.Length)
            .Where(offset => original[offset] != written[offset])
            .ToArray();
        int xStart = before.OffsetInFile + 1 + before.Name.Length;

        _output.WriteLine(
            $"{before.Name} ({before.X}, {before.Z}) -> ({before.X + 1}, {before.Z}); " +
            $"x field at offsets {xStart}..{xStart + 3}; differing offsets: {string.Join(", ", different)}");

        Assert.Equal(original.Length, written.Length);
        Assert.NotEmpty(different);
        Assert.All(different, offset => Assert.InRange(offset, xStart, xStart + 3));

        Layout reread = CvrLayoutReader.Read(written, "written");
        Assert.Equal(layout.RoomCount, reread.RoomCount);
        Assert.Equal(before.X + 1, reread.Rooms.Single(room => room.Name == "DAC_001").X);
        Assert.Equal(before.Z, reread.Rooms.Single(room => room.Name == "DAC_001").Z);
    }

    [Fact]
    public void A_name_of_255_bytes_can_be_written_and_read_back()
    {
        string name = new string('A', CvrLayoutWriter.MaxNameBytes);
        var layout = new Layout("memory", 0, new[] { new Room(name, -3, 9, true, 0) });

        byte[] bytes = CvrLayoutWriter.Write(layout);

        Assert.Equal(CvrLayoutReader.HeaderLength + CvrLayoutWriter.RecordLength(name.Length), bytes.Length);

        Layout reread = CvrLayoutReader.Read(bytes, "memory");
        Assert.Equal(name, Assert.Single(reread.Rooms).Name);
        Assert.True(reread.Rooms[0].SaveRoom);
    }

    [Fact]
    public void A_name_of_256_bytes_is_rejected()
    {
        string name = new string('A', CvrLayoutWriter.MaxNameBytes + 1);
        var layout = new Layout("memory", 0, new[] { new Room(name, 0, 0, false, 0) });

        LayoutWriteException error = Assert.Throws<LayoutWriteException>(() => CvrLayoutWriter.Write(layout));

        Assert.Equal(0, error.RoomIndex);
        Assert.Contains("256", error.Message, StringComparison.Ordinal);
        Assert.Contains("255", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_ascii_name_is_rejected()
    {
        var layout = new Layout("memory", 0, new[] { new Room("DAC_00\u00E9", 0, 0, false, 0) });

        LayoutWriteException error = Assert.Throws<LayoutWriteException>(() => CvrLayoutWriter.Write(layout));

        Assert.Equal(0, error.RoomIndex);
        Assert.Contains("ASCII", error.Message, StringComparison.Ordinal);
        Assert.Contains("00E9", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Writing_to_a_path_creates_that_file_and_nothing_else()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            byte[] original = File.ReadAllBytes(Fixture("MAP_000.cvr"));
            Layout layout = CvrLayoutReader.Read(original, "MAP_000.cvr");
            string output = Path.Combine(folder, "copy.cvr");

            CvrLayoutWriter.Write(layout, output);

            Assert.True(File.Exists(output));
            Assert.True(original.AsSpan().SequenceEqual(File.ReadAllBytes(output)));
            Assert.False(File.Exists(output + ".bak"));
            Assert.Single(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
