using System.IO.Compression;
using System.Text;
using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

public sealed class ModPackTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-mod-tests", Guid.NewGuid().ToString("n"));

    public ModPackTests()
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

    private string Folder(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private string ModFolder(string name, string target, int loadOrder = 0, string version = "1.0.0")
    {
        string folder = Folder("mod-" + name);
        string relative = target.Replace('/', Path.DirectorySeparatorChar);
        string file = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "layout " + name);

        string manifest = $$"""
        {
          "name": "{{name}}",
          "version": "{{version}}",
          "author": "tests",
          "description": "a test mod",
          "loadOrder": {{loadOrder}},
          "files": [ { "path": "{{target}}" } ]
        }
        """;

        File.WriteAllText(Path.Combine(folder, ModPack.ManifestName), manifest);
        return folder;
    }

    private string Game()
    {
        string game = Folder("game");
        Directory.CreateDirectory(Path.Combine(game, "Maps"));
        Directory.CreateDirectory(Path.Combine(game, "Content"));
        return game;
    }

    [Fact]
    public void Pack_writes_a_manifest_with_a_hash_for_every_file()
    {
        string folder = ModFolder("example", "Maps/EXAMPLE.cvr");
        string archive = Path.Combine(_root, "example.cvrmod");

        ModPackResult packed = ModPack.Pack(folder, archive);

        Assert.True(File.Exists(archive));
        Assert.EndsWith(".cvrmod", packed.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("example", packed.Manifest.Name);
        Assert.Single(packed.Manifest.Files);
        Assert.Equal(64, packed.Manifest.Files[0].Sha256.Length);
        Assert.True(packed.Manifest.Files[0].Bytes > 0);

        ModCheckResult check = ModPack.Check(archive);

        Assert.True(check.Ok);
        Assert.Equal(0, check.Bad);
        Assert.Equal("ok", check.Entries[0].Status);
    }

    [Fact]
    public void Verify_names_a_file_whose_bytes_changed()
    {
        string folder = ModFolder("changed", "Maps/CHANGED.cvr");
        string archive = Path.Combine(_root, "changed.cvrmod");

        ModPack.Pack(folder, archive);

        // Rewrite the entry, the way a bad copy would.
        using (var stream = new FileStream(archive, FileMode.Open, FileAccess.ReadWrite))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update))
        {
            ZipArchiveEntry entry = zip.GetEntry("Maps/CHANGED.cvr")!;
            entry.Delete();

            ZipArchiveEntry fresh = zip.CreateEntry("Maps/CHANGED.cvr");
            using Stream write = fresh.Open();
            byte[] bytes = Encoding.UTF8.GetBytes("not the packed bytes");
            write.Write(bytes);
        }

        ModCheckResult check = ModPack.Check(archive);

        Assert.False(check.Ok);
        Assert.Equal(1, check.Bad);
        Assert.Equal("changed", check.Entries[0].Status);
        Assert.NotEqual(check.Entries[0].Expected, check.Entries[0].Actual);
    }

    [Fact]
    public void Install_puts_the_layout_in_Maps_lists_it_and_uninstall_restores_what_was_there()
    {
        string game = Game();
        string maps = Path.Combine(game, "Maps");
        File.WriteAllText(Path.Combine(maps, "EXAMPLE.cvr"), "the file that was there");

        string folder = ModFolder("example", "Maps/EXAMPLE.cvr", loadOrder: 3);
        string archive = Path.Combine(_root, "example.cvrmod");
        ModPack.Pack(folder, archive);

        ModInstallReport report = ModInstall.Install(archive, game, force: false);

        Assert.False(report.Unchanged);
        Assert.Contains(report.Changes, change => change.Action == "replaced");
        Assert.Contains(report.Changes, change => change.Action == "kept");
        Assert.Equal("layout example", File.ReadAllText(Path.Combine(maps, "EXAMPLE.cvr")));
        Assert.True(File.Exists(Path.Combine(maps, "EXAMPLE.cvr.bak")));

        IReadOnlyList<InstalledMod> mods = ModInstall.List(game);

        Assert.Single(mods);
        Assert.Equal("example", mods[0].Manifest.Name);
        Assert.Equal(3, mods[0].Manifest.LoadOrder);

        // The same archive again changes nothing.
        Assert.True(ModInstall.Install(archive, game, force: false).Unchanged);

        IReadOnlyList<ModChange> removed = ModInstall.Remove(game, "example");

        Assert.Contains(removed, change => change.Action == "restored");
        Assert.Equal("the file that was there", File.ReadAllText(Path.Combine(maps, "EXAMPLE.cvr")));
        Assert.False(File.Exists(Path.Combine(maps, "EXAMPLE.cvr.bak")));
        Assert.Empty(ModInstall.List(game));
    }

    [Fact]
    public void A_mod_may_write_only_a_cvr_in_Maps()
    {
        Assert.Equal("Maps/OK.cvr", ModInstall.CheckTarget("Maps/OK.cvr"));

        Assert.Throws<InvalidDataException>(() => ModInstall.CheckTarget("Content/OK.uasset"));
        Assert.Throws<InvalidDataException>(() => ModInstall.CheckTarget("Maps/../Content/OK.uasset"));
        Assert.Throws<InvalidDataException>(() => ModInstall.CheckTarget("C:/Windows/OK.cvr"));
        Assert.Throws<InvalidDataException>(() => ModInstall.CheckTarget("Maps/deep/OK.cvr"));
        Assert.Throws<ArgumentException>(() => ModInstall.CheckTarget("Maps/not-a-layout.uasset"));
    }

    [Fact]
    public void A_second_version_needs_force()
    {
        string game = Game();
        string first = Path.Combine(_root, "first.cvrmod");
        string second = Path.Combine(_root, "second.cvrmod");

        ModPack.Pack(ModFolder("twice", "Maps/TWICE.cvr", version: "1.0.0"), first);
        ModPack.Pack(ModFolder("twice", "Maps/TWICE.cvr", version: "2.0.0"), second);

        ModInstall.Install(first, game, force: false);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ModInstall.Install(second, game, force: false));
        Assert.Contains("already installed", error.Message, StringComparison.Ordinal);

        ModInstallReport replaced = ModInstall.Install(second, game, force: true);
        Assert.Equal("2.0.0", replaced.Manifest.Version);
    }

    [Fact]
    public void A_manifest_without_files_is_refused()
    {
        string folder = Folder("empty");
        File.WriteAllText(Path.Combine(folder, ModPack.ManifestName), """{ "name": "empty", "version": "1.0.0", "files": [] }""");

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => ModPack.Pack(folder, Path.Combine(_root, "empty.cvrmod")));
        Assert.Contains("names no files", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mod_name_may_not_hold_a_path()
    {
        Assert.Equal("My Mod", ModPack.CheckName("My Mod"));
        Assert.Throws<ArgumentException>(() => ModPack.CheckName("../escape"));
        Assert.Throws<ArgumentException>(() => ModPack.CheckName("a/b"));
        Assert.Throws<ArgumentException>(() => ModPack.CheckName(".."));
    }

    /// <summary>
    /// The real proof: the game's own layout, packed, checked, installed into a
    /// copy of a game folder, and taken out again. The game folder itself is only
    /// read. Set CVR_GAME to run it.
    /// </summary>
    [Fact]
    public void A_real_layout_packs_and_installs_without_changing_the_game_folder()
    {
        string? game = Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            return;
        }

        string real = Path.Combine(game, "Maps", "MAP_000.cvr");

        if (!File.Exists(real))
        {
            return;
        }

        string before = ModPack.Hash(File.ReadAllBytes(real));
        string source = Folder("real-mod");
        Directory.CreateDirectory(Path.Combine(source, "Maps"));
        File.Copy(real, Path.Combine(source, "Maps", "REAL_000.cvr"));

        File.WriteAllText(Path.Combine(source, ModPack.ManifestName), """
        { "name": "real-proof", "version": "1.0.0", "loadOrder": 1, "files": [ { "path": "Maps/REAL_000.cvr" } ] }
        """);

        string archive = Path.Combine(_root, "real-proof.cvrmod");
        ModPackResult packed = ModPack.Pack(source, archive);

        Assert.Equal(new FileInfo(real).Length, packed.Manifest.Files[0].Bytes);
        Assert.True(ModPack.Check(archive).Ok);

        // A copy of a game folder, so the real one keeps its bytes.
        string copy = Game();
        ModInstallReport installed = ModInstall.Install(archive, copy, force: false);

        Assert.False(installed.Unchanged);
        Assert.Equal(new FileInfo(real).Length, new FileInfo(Path.Combine(copy, "Maps", "REAL_000.cvr")).Length);
        Assert.Single(ModInstall.List(copy));

        ModInstall.Remove(copy, "real-proof");
        Assert.False(File.Exists(Path.Combine(copy, "Maps", "REAL_000.cvr")));
        Assert.Empty(ModInstall.List(copy));

        // The game's own file still holds the bytes it had.
        Assert.Equal(before, ModPack.Hash(File.ReadAllBytes(real)));
    }
}
