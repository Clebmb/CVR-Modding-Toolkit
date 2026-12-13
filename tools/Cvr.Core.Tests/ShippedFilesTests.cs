using Cvr.Core.Deploy;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The shipped build's own file list. The install folder comes from <c>CVR_GAMES</c>,
/// and the tests fail when the manifest is not there.
/// </summary>
public sealed class ShippedFilesTests
{
    private static string Install =>
        Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR";

    [Fact]
    public void The_manifest_splits_into_cooked_packages_and_stored_files()
    {
        ShippedInventory inventory = ShippedFiles.Scan(Install);

        Assert.Equal(24_563, inventory.Files.Count);
        Assert.Equal(22_985, inventory.Cooked.Count);
        Assert.Equal(1_578, inventory.Stored.Count);
        Assert.Equal(inventory.Files.Count, inventory.Cooked.Count + inventory.Stored.Count);
    }

    [Fact]
    public void The_text_table_is_stored_and_a_blueprint_is_cooked()
    {
        ShippedInventory inventory = ShippedFiles.Scan(Install);

        ShippedFile locres = Assert.Single(
            inventory.Files, file => file.Path == "CVR/Content/Localization/Game/en/Game.locres");
        Assert.False(locres.Cooked);

        ShippedFile blueprint = Assert.Single(
            inventory.Files, file => file.Path == "CVR/Content/Character/BP_Enemy.uasset");
        Assert.True(blueprint.Cooked);
    }

    [Fact]
    public void The_game_itself_stores_no_picture_and_no_font_of_its_own()
    {
        ShippedInventory inventory = ShippedFiles.Scan(Install);

        // Every stored picture and font belongs to the Engine's editor, not to the game.
        Assert.DoesNotContain(inventory.Stored, file => file.Path.StartsWith("CVR/", StringComparison.Ordinal)
            && file.Kind is "png" or "svg" or "ttf" or "otf");

        // The game's own fonts are cooked font faces, eight of them.
        Assert.Equal(8, inventory.Files.Count(file => file.Path.StartsWith("CVR/Content/Text/Font/", StringComparison.Ordinal)
            && file.Kind == "ufont"));
        Assert.Equal(14, inventory.Stored.Count(file => file.Kind == "ufont"));
        Assert.Equal(15, inventory.Stored.Count(file => file.Kind == "ttf"));
        Assert.All(inventory.Files.Where(file => file.Kind == "ufont"), file => Assert.False(file.Cooked));
    }

    [Fact]
    public void The_counts_by_kind_add_up_to_the_file_count()
    {
        ShippedInventory inventory = ShippedFiles.Scan(Install);

        Assert.Equal(inventory.Files.Count, inventory.ByKind.Values.Sum());
        Assert.Equal(4, inventory.StoredWith("locres"));
        Assert.Equal(421, inventory.StoredWith("png"));
        Assert.Equal(266, inventory.StoredWith("svg"));
        Assert.Equal(29, inventory.StoredWith("ttf") + inventory.StoredWith("ufont"));
    }
}
