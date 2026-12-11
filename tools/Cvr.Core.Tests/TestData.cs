using Cvr.Core.Content;

namespace Cvr.Core.Tests;

internal static class TestData
{
    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    public static string DataFile(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);

    public static AreaRegistry Areas() => AreaRegistry.Load(DataFile("area_color.json"), DataFile("shipped-areas.json"));

    public static RoomPool Pool(AreaRegistry registry) => RoomPool.Load(DataFile("base_map.json"), registry);
}
