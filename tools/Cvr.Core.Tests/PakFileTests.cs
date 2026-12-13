using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The pak writer and reader: one pak, read back with the header version, the mount
/// point, the entry list and the bytes it was built from, and a flipped byte caught.
/// </summary>
public sealed class PakFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-pakfile-tests", Guid.NewGuid().ToString("n"));

    public PakFileTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A reader may still hold the temp folder; the system cleans it later.
        }
    }

    private string Path_ => Path.Combine(_root, "one.pak");

    [Fact]
    public void A_pak_reads_back_with_its_version_its_mount_point_and_its_entries()
    {
        byte[] table = "the edited enemy table"u8.ToArray();
        byte[] other = "a second file"u8.ToArray();

        PakReport written = PakFile.Build(Path_, new[]
        {
            new PakSource("CVR/Content/DataTable/DT_EnemyParameter.uasset", table),
            new PakSource("CVR/Content/DataTable/DT_RoomParameter.uasset", other),
        });

        Assert.Equal(PakFile.Version, written.Version);
        Assert.Equal("../../../", written.MountPoint);
        Assert.Equal(2, written.Entries.Count);

        PakReport read = PakFile.Read(Path_);

        Assert.Equal(11, read.Version);
        Assert.Equal("../../../", read.MountPoint);
        Assert.Equal(
            new[] { "CVR/Content/DataTable/DT_EnemyParameter.uasset", "CVR/Content/DataTable/DT_RoomParameter.uasset" },
            read.Entries.Select(entry => entry.Path));

        // The first file starts at offset 0, and its bytes start after the 53-byte
        // header this build writes; the second starts where the first one ends.
        PakEntry first = read.Entries[0];
        PakEntry second = read.Entries[1];

        Assert.Equal(0, first.Offset);
        Assert.Equal(53, first.PayloadOffset);
        Assert.Equal(table.Length, first.Bytes);
        Assert.Equal(53 + table.Length, second.Offset);
        Assert.Equal(table, PakFile.ReadEntry(Path_, first.Path, read));
        Assert.Equal(other, PakFile.ReadEntry(Path_, second.Path, read));
    }

    [Fact]
    public void One_flipped_byte_in_an_entry_is_caught_by_its_own_hash()
    {
        PakFile.Build(Path_, new[] { new PakSource("CVR/Content/One.uasset", "sixteen bytes!!"u8.ToArray()) });

        PakReport read = PakFile.Read(Path_);
        int at = (int)read.Entries[0].PayloadOffset + 2;
        byte[] whole = File.ReadAllBytes(Path_);
        whole[at] ^= 0xff;
        File.WriteAllBytes(Path_, whole);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => PakFile.ReadEntry(Path_, read.Entries[0].Path));

        Assert.Contains("sha1 does not match", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_path_outside_the_mount_point_is_refused_and_two_files_of_one_name_are_refused()
    {
        ArgumentException outside = Assert.Throws<ArgumentException>(() =>
            PakFile.Build(Path_, new[] { new PakSource("../Content/One.uasset", "x"u8.ToArray()) }));
        ArgumentException drive = Assert.Throws<ArgumentException>(() =>
            PakFile.Build(Path_, new[] { new PakSource("C:/Games/CVR/Content/One.uasset", "x"u8.ToArray()) }));
        ArgumentException twice = Assert.Throws<ArgumentException>(() =>
            PakFile.Build(Path_, new[]
            {
                new PakSource("CVR/Content/One.uasset", "a"u8.ToArray()),
                new PakSource("cvr/content/one.uasset", "b"u8.ToArray()),
            }));

        Assert.Contains("leaves the mount point", outside.Message, StringComparison.Ordinal);
        Assert.Contains("leaves the mount point", drive.Message, StringComparison.Ordinal);
        Assert.Contains("two files are called", twice.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path_));
    }
}
