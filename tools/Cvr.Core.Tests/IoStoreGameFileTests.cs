using Cvr.Core.Formats;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The game's own <c>CVR-Windows.utoc</c>: the container that holds the cooked content.
/// The reader takes the header, the chunk records, the compression blocks, the method
/// table and the directory index, and no block is decoded. The sizes below are the game's
/// and not this build's, so the test reads the installed file and fails when it is absent.
/// </summary>
public sealed class IoStoreGameFileTests
{
    private static string GameFolder => Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR";

    private static string TocPath => Path.Combine(GameFolder, "CVR", "Content", "Paks", "CVR-Windows.utoc");

    private static IoStoreReport Read()
    {
        Assert.True(File.Exists(TocPath), $"there is no container table at '{TocPath}', so this test cannot read the game's own container.");

        return IoStore.Read(TocPath);
    }

    [Fact]
    public void The_container_counts_its_chunks_blocks_and_one_method()
    {
        IoStoreReport report = Read();

        Assert.Equal(6, report.Version);
        Assert.Equal("../../../", report.MountPoint);
        Assert.Equal(13844, report.Chunks);
        Assert.Equal(32786, report.Blocks);
        Assert.Equal(new[] { "Oodle" }, report.MethodNames);
        Assert.Equal(617695360, report.ContainerBytes);
    }

    [Fact]
    public void Every_file_has_one_size_and_they_add_up_to_the_blocks()
    {
        IoStoreReport report = Read();

        Assert.Equal(12053, report.Entries.Count);
        Assert.Equal(12053, report.Entries.Select(entry => entry.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(report.Entries, entry => Assert.True(entry.Length > 0, $"'{entry.Path}' has no size."));

        // The 13,844 chunk lengths and the 32,786 blocks' uncompressed sizes are two separate
        // records of the same number, and they agree to the byte. The 12,053 files of the
        // directory index are fewer, because some chunks are not files.
        Assert.Equal(1350831474, report.TotalUncompressed);
        Assert.True(
            report.Entries.Sum(entry => entry.Length) < report.TotalUncompressed,
            "the files' sizes are as large as every chunk's, which means the file list is not the shorter one.");
    }

    [Fact]
    public void The_enemy_table_is_listed_with_its_own_size()
    {
        IoStoreReport report = Read();

        IoStoreEntry table = Assert.Single(report.Entries, entry => entry.Path == "CVR/Content/DataTable/DT_EnemyParameter.uasset");
        IoStoreEntry row = Assert.Single(report.Entries, entry => entry.Path == "CVR/Content/System/Struct/Table/SEnemyParameter.uasset");

        Assert.Equal(18847, table.Length);
        Assert.Equal(3422, row.Length);
    }

    [Fact]
    public void A_read_refuses_the_bytes_because_the_place_is_not_one()
    {
        IoStoreReport report = Read();

        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => IoStore.ReadFile(report, "CVR/Content/DataTable/DT_EnemyParameter.uasset"));

        Assert.Contains("18847 bytes", error.Message, StringComparison.Ordinal);
        Assert.Contains("does not address the .ucas", error.Message, StringComparison.Ordinal);
        Assert.Contains("The size is known; the bytes are not read.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_container_declares_one_partition_and_no_second_data_file()
    {
        IoStoreReport report = Read();

        Assert.True(File.Exists(report.ContainerPath), $"there is no .ucas at '{report.ContainerPath}'.");
        Assert.False(
            File.Exists(Path.ChangeExtension(report.Path, "_s1.ucas")),
            "a second data file exists, so this container is split and its place numbers could be relative to a partition.");
    }
}
