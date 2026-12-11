using Cvr.Core.Formats;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutRoundTripPropertyTests
{
    private static readonly string[] Areas = { "STR", "DAC", "UMZ", "MET", "END" };

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void Random_valid_layouts_survive_read_and_write(int seed)
    {
        var random = new Random(seed);

        for (int iteration = 0; iteration < 40; iteration++)
        {
            int count = random.Next(0, 120);
            var rooms = new Room[count];

            for (int index = 0; index < count; index++)
            {
                string name = random.Next(8) == 0
                    ? $"{RoomNames.Transition}.{index}"
                    : $"{Areas[random.Next(Areas.Length)]}_{index:D3}";

                rooms[index] = new Room(name, random.Next(-99, 99), random.Next(-99, 99), random.Next(5) == 0, 0);
            }

            var layout = new Layout("memory", 0, rooms);
            byte[] bytes = CvrLayoutWriter.Write(layout);
            Layout read = CvrLayoutReader.Read(bytes, "memory");

            Assert.Equal(layout.RoomCount, read.RoomCount);

            for (int index = 0; index < count; index++)
            {
                Assert.Equal(rooms[index].Name, read.Rooms[index].Name);
                Assert.Equal(rooms[index].X, read.Rooms[index].X);
                Assert.Equal(rooms[index].Z, read.Rooms[index].Z);
                Assert.Equal(rooms[index].SaveRoom, read.Rooms[index].SaveRoom);
            }

            Assert.True(bytes.AsSpan().SequenceEqual(CvrLayoutWriter.Write(read)), $"seed {seed}, iteration {iteration} did not round-trip");
        }
    }
}
