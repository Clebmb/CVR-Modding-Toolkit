using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Pack v2 on a temp folder: a layout, a table row, a string and a piece of art, packed
/// and read back with the file list compared. Nothing is written outside the temp folder.
/// </summary>
public sealed class PackV2Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-pack2-" + Guid.NewGuid().ToString("n"));

    [Fact]
    public void A_pack_holds_every_part_and_reads_back_with_the_same_file_list()
    {
        string folder = Mod(out string manifestName, out int files);

        string output = Path.Combine(_root, "out", "chests-v2");
        PackV2Result pack = PackV2.Pack(folder, output);

        Assert.EndsWith(".cvrmod", pack.Path, StringComparison.Ordinal);
        Assert.Equal(manifestName, pack.Manifest.Name);
        Assert.Equal(files, pack.Manifest.Files.Count);
        Assert.Equal(4, pack.Parts.Count);
        Assert.Equal(new[] { "art", "layout", "string", "table" }, pack.Parts.Select(part => part.Kind).OrderBy(kind => kind, StringComparer.Ordinal).ToArray());

        // Every part names a file the manifest lists, with the size and the hash of the folder.
        foreach (PackPart part in pack.Parts)
        {
            ModFile file = pack.Manifest.Files.Single(item => item.Path == part.Path);
            Assert.Equal(file.Bytes, part.Bytes);
            Assert.Equal(file.Sha256, part.Sha256);
        }

        PackV2Result read = PackV2.Read(pack.Path);

        Assert.True(PackV2.SameFiles(pack, read));
        Assert.Equal(pack.Sha256, read.Sha256);
    }

    [Fact]
    public void A_changed_byte_in_a_part_is_named_when_the_pack_is_checked()
    {
        string folder = Mod(out _, out _);
        string output = Path.Combine(_root, "out", "changed.cvrmod");
        PackV2Result pack = PackV2.Pack(folder, output);

        // A byte of the layout turns over inside the archive, and the hash no longer matches.
        string changed = Path.Combine(_root, "out", "changed-copy.cvrmod");
        File.Copy(pack.Path, changed);

        using (var archive = System.IO.Compression.ZipFile.Open(changed, System.IO.Compression.ZipArchiveMode.Update))
        {
            System.IO.Compression.ZipArchiveEntry entry = archive.GetEntry("Maps/MAP_900.cvr")!;
            using Stream stream = entry.Open();
            stream.WriteByte(0x7f);
        }

        ModCheckResult check = ModPack.Check(changed);

        Assert.False(check.Ok);
        Assert.Contains(check.Entries, item => item.Path == "Maps/MAP_900.cvr" && item.Status == "changed");
    }

    [Fact]
    public void A_part_kind_that_is_not_known_is_refused_with_a_sentence()
    {
        string folder = Mod(out _, out _, parts: "[{\"kind\":\"music\",\"name\":\"Theme\",\"path\":\"Maps/MAP_900.cvr\"}]");

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => PackV2.Pack(folder, Path.Combine(_root, "out", "bad-kind.cvrmod")));

        Assert.Contains("'music' is not a part kind", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_that_names_a_file_the_manifest_does_not_list_is_refused()
    {
        string folder = Mod(out _, out _, parts: "[{\"kind\":\"layout\",\"name\":\"Room\",\"path\":\"Maps/Elsewhere.cvr\"}]");

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => PackV2.Pack(folder, Path.Combine(_root, "out", "unknown.cvrmod")));

        Assert.Contains("does not list that file", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pack_with_no_parts_file_is_refused_with_a_sentence()
    {
        string folder = Mod(out _, out _, parts: null);

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => PackV2.Pack(folder, Path.Combine(_root, "out", "no-parts.cvrmod")));

        Assert.Contains("holds no parts.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pack_that_is_not_there_is_refused_with_a_sentence()
    {
        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => PackV2.Read(Path.Combine(_root, "nothing.cvrmod")));

        Assert.Contains("there is no pack at", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A temp mod folder with four files and their parts.</summary>
    private string Mod(out string name, out int files, string? parts = "full")
    {
        name = "ChestsV2";
        files = 4;
        string folder = Path.Combine(_root, "mod");

        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        Directory.CreateDirectory(Path.Combine(folder, "Tables"));
        Directory.CreateDirectory(Path.Combine(folder, "Strings"));
        Directory.CreateDirectory(Path.Combine(folder, "Art"));

        File.WriteAllBytes(Path.Combine(folder, "Maps", "MAP_900.cvr"), new byte[] { 1, 2, 3, 4 });
        File.WriteAllText(Path.Combine(folder, "Tables", "DT_RoomParameter.json"), "{\"row\":\"STR_900\"}");
        File.WriteAllBytes(Path.Combine(folder, "Strings", "ST_GameText.locres"), new byte[] { 9, 8, 7 });
        File.WriteAllBytes(Path.Combine(folder, "Art", "TEX_Chest.png"), new byte[] { 0x89, 0x50, 0x4e, 0x47 });

        var filesJson = string.Join(",", new[]
        {
            "\"Maps/MAP_900.cvr\"", "\"Tables/DT_RoomParameter.json\"", "\"Strings/ST_GameText.locres\"", "\"Art/TEX_Chest.png\"",
        }.Select(path => $"{{\"path\":{path}}}"));

        File.WriteAllText(
            Path.Combine(folder, ModPack.ManifestName),
            $"{{\"name\":\"{name}\",\"version\":\"2.0.0\",\"author\":\"tests\",\"description\":\"a pack v2 fixture\",\"loadOrder\":1,\"files\":[{filesJson}]}}");

        string body = parts == "full" ? "[{\"kind\":\"layout\",\"name\":\"Room 900\",\"path\":\"Maps/MAP_900.cvr\"},{\"kind\":\"table\",\"name\":\"STR_900\",\"path\":\"Tables/DT_RoomParameter.json\"},{\"kind\":\"string\",\"name\":\"MenuText_Save\",\"path\":\"Strings/ST_GameText.locres\"},{\"kind\":\"art\",\"name\":\"TEX_Chest\",\"path\":\"Art/TEX_Chest.png\"}]" : parts!;

        if (parts is not null)
        {
            File.WriteAllText(Path.Combine(folder, PackV2.PartsName), "{\"parts\":" + body + "}");
        }

        return folder;
    }
}
