using Cvr.Core.Content;
using Cvr.Core.Model;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

public class ContentIndexTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    [Fact]
    public void Reads_rooms_areas_and_packages_that_are_not_rooms()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/DAC/DAC_000.umap");
        game.AddMap("Content/Level/DAC/DAC_001.umap");
        game.AddMap("Content/Level/Transition/Transition.umap");
        game.AddMap("Content/Level/Title/Title.umap");
        game.AddMap("Content/Level/PersistentLevel.umap");
        game.AddAsset("Content/DataTable/DT_RoomParameter.uasset");
        game.AddAsset("Content/System/Struct/Table/S_Room.uasset");
        game.AddAsset("Content/Sound/Music/MS_Song.uasset");
        game.WriteConfig("ProjectVersion=9.9.9");
        game.WriteProject("5.4");

        ContentIndex index = ContentIndexBuilder.Build(game.Root);

        Assert.Equal(3, index.Rooms.Count);
        Assert.Equal(2, index.AreaRooms("DAC"));
        Assert.Equal(1, index.AreaRooms("Transition"));
        Assert.Equal(5, index.PackageCount);
        Assert.Equal(new[] { "Content/Level/PersistentLevel.umap", "Content/Level/Title/Title.umap" }, index.UnusedPackages);
        Assert.Equal("9.9.9", index.BuildStamp);
        Assert.Equal("5.4", index.EngineVersion);
        Assert.Equal(new[] { "DT_RoomParameter" }, index.DataTables);
        Assert.Equal(new[] { "S_Room" }, index.Structs);
        Assert.Equal(new[] { "MS_Song" }, index.Music);
        Assert.Equal(5, index.Assets.Single(asset => asset.Kind == "map").Count);
    }

    [Fact]
    public void A_room_package_is_named_after_its_area_and_three_digits()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/MET/MET_007.umap");
        game.AddMap("Content/Level/MET/MET_07.umap");
        game.AddMap("Content/Level/MET/MET_00X.umap");

        ContentIndex index = ContentIndexBuilder.Build(game.Root);

        Assert.Equal(new[] { "MET_007" }, index.Rooms.Select(room => room.Name));
        Assert.Equal(2, index.UnusedPackages.Count);
    }

    [Fact]
    public void Every_transition_room_uses_the_one_transition_package()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/Transition/Transition.umap");

        ContentIndex index = ContentIndexBuilder.Build(game.Root);

        Assert.True(index.HasPackageFor(RoomName.Bare));
        Assert.True(index.HasPackageFor(RoomName.ForTransition(6)));
        Assert.Equal(ContentIndex.TransitionPackage, index.PackagePathFor(RoomName.ForTransition(3)));
        Assert.False(index.HasPackageFor(RoomName.ForArea("DAC", 0)));
    }

    [Fact]
    public void The_document_round_trips()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/STR/STR_000.umap");
        game.AddAsset("Content/Sound/Music/MS_Song.uasset");

        ContentIndex index = ContentIndexBuilder.Build(game.Root);
        ContentIndex copy = ContentIndex.ReadText(index.ToJson(), "memory");

        Assert.Equal(index.ToJson(), copy.ToJson());
        Assert.True(copy.HasPackageFor(RoomName.ForArea("STR", 0)));
        Assert.Equal("Content/Level/STR/STR_000.umap", copy.FindPackage(RoomName.ForArea("STR", 0))!.Package);
        Assert.Equal(index.Fingerprint, copy.Fingerprint);
    }

    [Fact]
    public void Two_runs_on_one_folder_give_the_same_document()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/UMZ/UMZ_000.umap");
        game.AddMap("Content/Level/UMZ/UMZ_001.umap");
        game.AddAsset("Content/DataTable/DT_B.uasset");
        game.AddAsset("Content/DataTable/DT_A.uasset");

        string first = ContentIndexBuilder.Build(game.Root).ToJson();
        string second = ContentIndexBuilder.Build(game.Root).ToJson();

        Assert.Equal(first, second);
    }

    [Fact]
    public void The_fingerprint_changes_when_a_package_is_added()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/END/END_000.umap");

        string before = ContentIndexBuilder.Fingerprint(game.Root);
        game.AddMap("Content/Level/END/END_001.umap");
        string after = ContentIndexBuilder.Fingerprint(game.Root);

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void The_cache_is_reused_then_rebuilt_when_a_package_is_added()
    {
        using var game = new GameFolder();
        using var cache = new GameFolder();
        game.AddMap("Content/Level/END/END_000.umap");

        CachedIndex first = ContentIndexCache.LoadOrBuild(game.Root, cacheFolder: cache.Root);
        CachedIndex second = ContentIndexCache.LoadOrBuild(game.Root, cacheFolder: cache.Root);

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(1, second.Index.PackageCount);

        game.AddMap("Content/Level/END/END_001.umap");

        CachedIndex third = ContentIndexCache.LoadOrBuild(game.Root, cacheFolder: cache.Root);

        Assert.False(third.FromCache);
        Assert.Equal(2, third.Index.PackageCount);
        Assert.True(File.Exists(first.CachePath));
    }

    [Fact]
    public void A_refresh_builds_again_even_when_the_cache_matches()
    {
        using var game = new GameFolder();
        using var cache = new GameFolder();
        game.AddMap("Content/Level/STR/STR_000.umap");

        ContentIndexCache.LoadOrBuild(game.Root, cacheFolder: cache.Root);
        CachedIndex again = ContentIndexCache.LoadOrBuild(game.Root, refresh: true, cacheFolder: cache.Root);

        Assert.False(again.FromCache);
    }

    [Fact]
    public void A_folder_without_a_level_folder_is_rejected()
    {
        using var game = new GameFolder();

        DirectoryNotFoundException error = Assert.Throws<DirectoryNotFoundException>(() => ContentIndexBuilder.Build(game.Root));

        Assert.Contains("Content/Level", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_layout_room_with_no_package_is_an_error()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/DAC/DAC_000.umap");
        game.AddMap("Content/Level/STR/STR_000.umap");
        ContentIndex index = ContentIndexBuilder.Build(game.Root);

        var experience = new[]
        {
            new ValidationRoom("STR_000", 40, 40, false, null, null),
            new ValidationRoom("DAC_000", 0, 0, false, null, null),
            new ValidationRoom("DAC_001", 2, 0, false, null, null),
        };

        ValidationReport report = LayoutValidator.Validate(new ValidationInput("test.cvr", experience), Registry, pool: null, content: index);

        Finding finding = Assert.Single(report.WithCode(FindingCodes.RoomPackageMissing));
        Assert.True(finding.IsError);
        Assert.Equal("DAC_001", finding.RoomName);
        Assert.Contains("Content/Level/DAC/DAC_001.umap", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_transition_room_is_covered_by_the_transition_package()
    {
        using var game = new GameFolder();
        game.AddMap("Content/Level/Transition/Transition.umap");
        game.AddMap("Content/Level/STR/STR_000.umap");
        ContentIndex index = ContentIndexBuilder.Build(game.Root);

        var rooms = new[]
        {
            new ValidationRoom("STR_000", 40, 40, false, null, null),
            new ValidationRoom("Transition.3", 0, 0, false, null, null),
        };

        ValidationReport report = LayoutValidator.Validate(new ValidationInput("test.cvr", rooms), Registry, pool: null, content: index);

        Assert.Empty(report.WithCode(FindingCodes.RoomPackageMissing));
    }

    [Fact]
    public void Without_a_game_folder_packages_are_not_checked()
    {
        ValidationReport report = LayoutValidator.Validate(
            new ValidationInput("test.cvr", new[] { new ValidationRoom("GDN_000", 0, 0, false, null, null) }),
            Registry);

        Assert.Empty(report.WithCode(FindingCodes.RoomPackageMissing));
    }

    /// <summary>A throwaway game folder in the system temp folder.</summary>
    private sealed class GameFolder : IDisposable
    {
        public GameFolder()
        {
            Root = Path.Combine(Path.GetTempPath(), "cvr-index-" + Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void AddMap(string relative) => AddFile(relative, 64);

        public void AddAsset(string relative) => AddFile(relative, 32);

        public void WriteConfig(string line)
        {
            string path = Path.Combine(Root, "Config", "DefaultGame.ini");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, line + "\n");
        }

        public void WriteProject(string engine)
        {
            File.WriteAllText(Path.Combine(Root, "CVR.uproject"), $"{{\n  \"FileVersion\": 3,\n  \"EngineAssociation\": \"{engine}\",\n  \"Modules\": []\n}}\n");
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A temp folder that stays behind is not worth failing a test for.
            }
        }

        private void AddFile(string relative, int bytes)
        {
            string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[bytes]);
        }
    }
}
