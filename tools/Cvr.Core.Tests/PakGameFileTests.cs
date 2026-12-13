using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The game's own <c>CVR-Windows.pak</c>, read as it is. It holds engine resources only,
/// and no <c>.uasset</c>, which is why the game's own enemy table cannot come from it.
/// The game folder comes from <c>CVR_GAMES</c>, and the test fails when it is not there.
/// </summary>
public sealed class PakGameFileTests
{
    private static string PakPath => Path.Combine(
        Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR",
        "CVR", "Content", "Paks", "CVR-Windows.pak");

    [Fact]
    public void The_game_pak_holds_engine_resources_and_no_uasset()
    {
        Assert.True(File.Exists(PakPath), $"there is no pak at '{PakPath}', so this test cannot read the game's own pak.");

        PakReport pak = PakFile.Read(PakPath);

        Assert.Equal(11, pak.Version);
        Assert.Equal("../../../", pak.MountPoint);
        Assert.Equal(1573, pak.Entries.Count);
        Assert.Equal(351, pak.Entries.Count(entry => entry.Codec == "Oodle"));
        Assert.Equal(1222, pak.Entries.Count(entry => entry.Codec.Length == 0));
        Assert.DoesNotContain(pak.Entries, entry => entry.Path.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(pak.Entries, entry => entry.Path.Contains("DT_EnemyParameter", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void An_oodle_file_is_refused_with_the_codec_and_the_file_it_needs()
    {
        Assert.True(File.Exists(PakPath), $"there is no pak at '{PakPath}', so this test cannot read the game's own pak.");

        PakReport pak = PakFile.Read(PakPath);
        PakEntry registry = pak.Entries.First(entry => entry.Path == "CVR/AssetRegistry.bin");

        Assert.Equal("Oodle", registry.Codec);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => PakFile.ReadEntry(pak.Path, registry.Path, pak));

        Assert.Contains("compressed with Oodle", error.Message, StringComparison.Ordinal);
        Assert.Contains("The game keeps its Oodle decoder inside CVR-Win64-Shipping.exe and exports none of it", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Put oo2core", error.Message, StringComparison.Ordinal);
    }
}
