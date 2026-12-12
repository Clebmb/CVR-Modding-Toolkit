using Cvr.Core.Rooms;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The property editor without Unreal: the labels are read from the game's own
/// names, and one value of one actor is written to a copy and read back. The
/// package comes from the machine's game folder when there is one, so the tests
/// that need it step aside when there is none.
/// </summary>
public class ActorPropertyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-props-" + Guid.NewGuid().ToString("n"));

    public ActorPropertyTests()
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
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public void A_label_is_the_name_in_plain_words()
    {
        Assert.Equal("Place", ActorProperties.Label("RelativeLocation"));
        Assert.Equal("Facing", ActorProperties.Label("RelativeRotation"));
        Assert.Equal("Facing left", ActorProperties.Label("IsFacingLeft"));
        Assert.Equal("Net addressable", ActorProperties.Label("bNetAddressable"));
        Assert.Equal("Maximum health", ActorProperties.Label("MaxHealth"));
        Assert.Equal("Spawn weight", ActorProperties.Label("DefaultWeight"));
        Assert.Equal("Toggle marker", ActorProperties.Label("ToggleMarker"));
    }

    [Fact]
    public void A_label_of_a_name_it_does_not_know_is_still_readable()
    {
        Assert.Equal("Some new value", ActorProperties.Label("SomeNewValue"));
        Assert.Equal("Unknown", ActorProperties.Label("Unknown"));
    }

    [Fact]
    public void A_property_of_a_package_that_is_not_there_says_so()
    {
        Assert.Throws<FileNotFoundException>(() => ActorProperties.Read("DAC_000", Path.Combine(_root, "none.umap"), "Any"));
    }

    [Fact]
    public void An_actor_that_is_not_there_is_refused()
    {
        string? package = Copy();

        if (package is null) return;

        RoomEditException error = Assert.Throws<RoomEditException>(() => ActorProperties.Read("DAC_000", package, "NoSuchActor"));

        Assert.Contains("no actor named 'NoSuchActor'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chest_lists_the_properties_the_game_has_for_it()
    {
        string? package = Copy();

        if (package is null) return;

        ActorPropertyReport report = ActorProperties.Read("DAC_000", package, "BP_ItemChest_C_1");

        Assert.Equal("BP_ItemChest_C", report.Class);
        Assert.True(report.Rows.Count >= 20, $"only {report.Rows.Count} properties were listed");

        ActorPropertyRow flag = Assert.Single(report.Rows, row => row.Name == "EventFlag");
        Assert.Equal("Chest event flag", flag.Label);
        Assert.True(flag.Editable);
        Assert.StartsWith("DAC_000_", flag.Value, StringComparison.Ordinal);

        ActorPropertyRow facing = Assert.Single(report.Rows, row => row.Name == "IsFacingLeft");
        Assert.Equal("bool", facing.Kind);

        // The place is three values of the root part, each one writable.
        Assert.Equal(3, report.Rows.Count(row => row.Name == "RelativeLocation"));
        Assert.All(report.Rows.Where(row => row.Name == "RelativeLocation"), row => Assert.True(row.Editable));
    }

    [Fact]
    public void A_value_written_to_a_copy_reads_back_and_leaves_every_other_actor_alone()
    {
        string? package = Copy();

        if (package is null) return;

        string output = Path.Combine(_root, "edited.umap");
        ActorPropertyReport before = ActorProperties.Read("DAC_000", package, "BP_EnemyPlaceholder_C_6");
        ActorPropertyRow weight = Assert.Single(before.Rows, row => row.Name == "DefaultWeight");
        Assert.True(weight.Editable);

        RoomEditResult result = RoomEditor.SetProperty(
            "DAC_000",
            package,
            "BP_EnemyPlaceholder_C_6",
            weight.Owner,
            weight.Name,
            weight.Part,
            "9",
            output);

        Assert.Equal("set", result.Kind);
        Assert.True(result.ActorsMatch);
        Assert.True(result.OthersUnchanged);
        Assert.True(result.Parses);
        Assert.True(File.Exists(output));

        // The copy holds the new value; the package that was read does not.
        ActorPropertyReport after = ActorProperties.Read("DAC_000", output, "BP_EnemyPlaceholder_C_6");
        Assert.Equal("9", Assert.Single(after.Rows, row => row.Name == "DefaultWeight").Value);
        Assert.Equal(weight.Value, Assert.Single(ActorProperties.Read("DAC_000", package, "BP_EnemyPlaceholder_C_6").Rows, row => row.Name == "DefaultWeight").Value);
    }

    [Fact]
    public void A_value_a_property_cannot_hold_is_refused_and_nothing_is_written()
    {
        string? package = Copy();

        if (package is null) return;

        string output = Path.Combine(_root, "refused.umap");

        RoomEditException error = Assert.Throws<RoomEditException>(() =>
            RoomEditor.SetProperty("DAC_000", package, "BP_EnemyPlaceholder_C_6", "actor", "DefaultWeight", string.Empty, "many", output));

        Assert.Contains("is not a value", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_property_this_build_only_reads_is_refused_with_its_name()
    {
        string? package = Copy();

        if (package is null) return;

        ActorPropertyReport report = ActorProperties.Read("DAC_000", package, "BP_ItemChest_C_1");
        ActorPropertyRow? readOnly = report.Rows.FirstOrDefault(row => !row.Editable && row.Kind is "struct" or "array" or "object");

        if (readOnly is null) return;

        RoomEditException error = Assert.Throws<RoomEditException>(() =>
            RoomEditor.SetProperty("DAC_000", package, "BP_ItemChest_C_1", readOnly.Owner, readOnly.Name, readOnly.Part, "x", Path.Combine(_root, "no.umap")));

        Assert.Contains("nothing was written", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Copy the game's own DAC_000 package into the test folder, when there is one.</summary>
    private string? Copy()
    {
        string? source = Find();

        if (source is null) return null;

        string copy = Path.Combine(_root, "DAC_000.umap");
        File.Copy(source, copy, overwrite: true);

        return copy;
    }

    private static string? Find()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_ROOM_PACKAGE");

        if (named is not null && File.Exists(named)) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR\Content\Level\DAC\DAC_000.umap",
            @"C:\Games\CVR\CVR\Content\Level\DAC\DAC_000.umap",
        })
        {
            if (File.Exists(folder)) return folder;
        }

        return null;
    }
}
