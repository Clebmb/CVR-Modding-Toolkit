using Cvr.Core.Deploy;
using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The install into a source project, on a temp copy: a real pack of three files, a
/// .bak beside every file it replaces, and an undo that leaves the folder with the
/// hashes it had before.
/// </summary>
public sealed class SourceInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-install-" + Guid.NewGuid().ToString("n"));

    [Fact]
    public void A_pack_goes_in_with_a_backup_beside_every_file_it_replaces_and_the_undo_restores_every_hash()
    {
        var (project, pack) = Fixture();
        Dictionary<string, string> before = Prints(project);

        InstallReport install = SourceInstall.Install(project, pack);

        Assert.Equal(2, install.Replaced);
        Assert.Equal(1, install.Added);
        Assert.Equal(3, install.Verified);
        Assert.True(File.Exists(Path.Combine(project, "Maps", "MAP_000.cvr.bak")));
        Assert.True(File.Exists(Path.Combine(project, "Content", "DataTable", "DT_RoomParameter.uasset.bak")));
        Assert.Equal("a new room", File.ReadAllText(Path.Combine(project, "Maps", "MAP_900.cvr")));

        Dictionary<string, string> installed = Prints(project);
        Assert.Equal("a new room", File.ReadAllText(Path.Combine(project, "Maps", "MAP_900.cvr")));
        Assert.NotEqual(before["Maps/MAP_000.cvr"], installed["Maps/MAP_000.cvr"]);

        UndoReport undo = SourceInstall.Undo(project);

        Assert.True(undo.Ok);
        Assert.Equal(2, undo.Restored);
        Assert.Equal(1, undo.Removed);
        Assert.Equal(before, Prints(project));
        Assert.False(File.Exists(Path.Combine(project, "install.json")));
    }

    [Fact]
    public void A_backup_that_is_gone_is_named_in_its_own_sentence()
    {
        var (project, pack) = Fixture();
        SourceInstall.Install(project, pack);
        File.Delete(Path.Combine(project, "Maps", "MAP_000.cvr.bak"));

        UndoReport undo = SourceInstall.Undo(project);

        Assert.False(undo.Ok);
        UndoEntry failure = Assert.Single(undo.Failures);
        Assert.Equal("no-backup", failure.Status);
        Assert.Contains("its .bak is gone", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_added_file_that_is_gone_is_named_in_its_own_sentence()
    {
        var (project, pack) = Fixture();
        SourceInstall.Install(project, pack);
        File.Delete(Path.Combine(project, "Maps", "MAP_900.cvr"));

        UndoReport undo = SourceInstall.Undo(project);

        UndoEntry failure = Assert.Single(undo.Failures);
        Assert.Equal("gone", failure.Status);
        Assert.Contains("no longer there", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_backup_whose_bytes_changed_is_named_in_its_own_sentence()
    {
        var (project, pack) = Fixture();
        SourceInstall.Install(project, pack);
        File.WriteAllText(Path.Combine(project, "Maps", "MAP_000.cvr.bak"), "not the old room");

        UndoReport undo = SourceInstall.Undo(project);

        UndoEntry failure = Assert.Single(undo.Failures);
        Assert.Equal("backup-changed", failure.Status);
        Assert.Contains("the journal says", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_undo_with_no_journal_is_refused_with_a_sentence()
    {
        string project = Path.Combine(_root, "plain");
        Directory.CreateDirectory(project);

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => SourceInstall.Undo(project));

        Assert.Contains("there is no install to undo", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pack_that_names_a_path_outside_the_project_is_refused()
    {
        var (project, _) = Fixture();
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "Escaped.cvr"), "escaped");

        string folder = Path.Combine(_root, "mod-escape");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Escaped.cvr"), "escaped");
        File.WriteAllText(Path.Combine(folder, ModPack.ManifestName),
            "{\"name\":\"Escape\",\"version\":\"1\",\"files\":[{\"path\":\"../outside/Escaped.cvr\"}]}");
        File.WriteAllText(Path.Combine(folder, PackV2.PartsName),
            "{\"parts\":[{\"kind\":\"layout\",\"name\":\"Escaped\",\"path\":\"../outside/Escaped.cvr\"}]}");
        string pack = PackV2.Pack(folder, Path.Combine(_root, "escape")).Path;

        ArgumentException error = Assert.Throws<ArgumentException>(() => SourceInstall.Install(project, pack));

        Assert.Contains("is outside", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A temp source project with three cooked files, and a pack of three.</summary>
    private (string Project, string Pack) Fixture()
    {
        string project = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(project, "Maps"));
        Directory.CreateDirectory(Path.Combine(project, "Content", "DataTable"));
        File.WriteAllText(Path.Combine(project, "Maps", "MAP_000.cvr"), "the room as shipped");
        File.WriteAllText(Path.Combine(project, "Content", "DataTable", "DT_RoomParameter.uasset"), "the table as shipped");
        File.WriteAllText(Path.Combine(project, "Maps", "MAP_001.cvr"), "a room no mod touches");

        string folder = Path.Combine(_root, "mod");
        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        Directory.CreateDirectory(Path.Combine(folder, "Content", "DataTable"));
        File.WriteAllText(Path.Combine(folder, "Maps", "MAP_000.cvr"), "the room with a chest");
        File.WriteAllText(Path.Combine(folder, "Maps", "MAP_900.cvr"), "a new room");
        File.WriteAllText(Path.Combine(folder, "Content", "DataTable", "DT_RoomParameter.uasset"), "the table with a new row");

        File.WriteAllText(Path.Combine(folder, ModPack.ManifestName),
            "{\"name\":\"InstallFixture\",\"version\":\"1.0.0\",\"author\":\"tests\",\"description\":\"a small pack\",\"loadOrder\":1,\"files\":[{\"path\":\"Maps/MAP_000.cvr\"},{\"path\":\"Maps/MAP_900.cvr\"},{\"path\":\"Content/DataTable/DT_RoomParameter.uasset\"}]}");
        File.WriteAllText(Path.Combine(folder, PackV2.PartsName),
            "{\"parts\":[{\"kind\":\"layout\",\"name\":\"Room 000\",\"path\":\"Maps/MAP_000.cvr\"},{\"kind\":\"layout\",\"name\":\"Room 900\",\"path\":\"Maps/MAP_900.cvr\"},{\"kind\":\"table\",\"name\":\"STR_900\",\"path\":\"Content/DataTable/DT_RoomParameter.uasset\"}]}");

        string pack = PackV2.Pack(folder, Path.Combine(_root, "packs", "install-fixture")).Path;

        return (project, pack);
    }

    /// <summary>The name and hash of every file, without any .bak or journal.</summary>
    private static Dictionary<string, string> Prints(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(path).Equals(SourceInstall.JournalName, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(
                path => Path.GetRelativePath(folder, path).Replace('\\', '/'),
                path => ModPack.Hash(File.ReadAllBytes(path)));
}
