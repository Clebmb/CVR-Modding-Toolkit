using Cvr.Core.Mods;
using Cvr.Core.Saves;
using Cvr.Core.Tables;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// A flag, an item and a progression entry change the length of the save. Every test
/// writes a copy in the temp folder, reads the whole file back, and compares every
/// property: the one written, and all the others.
/// </summary>
public sealed class SaveSpliceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-splice-" + Guid.NewGuid().ToString("n"));

    private static string Save => @"C:\Users\User\Documents\CVR\Saved\SaveGames\Data0.sav";
    private static string Game => @"C:\Users\User\Documents\CVR";
    private static bool Ready => File.Exists(Save) && File.Exists(Path.Combine(Game, "Content", "DataTable", "DT_ItemParameter.uasset"));

    private string Output(string name) => Path.Combine(_root, name);

    private static SaveFile Read(string path) => Gvas.Read(path);

    private static string[] Names(SaveFile save, string property) =>
        save.Properties.Single(item => item.Name == property).Entries.Select(entry => entry.Value).ToArray();

    [Fact]
    public void The_whole_event_flag_set_written_back_gives_the_same_bytes()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditReport report = SaveSplice.SameValue(Save, Output("flags-same.sav"), "EventFlags");

        Assert.Equal(report.Sha256Before, report.Sha256After);
        Assert.Equal(report.BytesBefore, report.BytesAfter);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(Output("flags-same.sav"))));
    }

    [Fact]
    public void The_whole_consumable_array_written_back_gives_the_same_bytes()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditReport report = SaveSplice.SameValue(Save, Output("items-same.sav"), "ConsumableList");

        Assert.Equal(101292, report.BytesBefore);
        Assert.Equal(report.Sha256Before, report.Sha256After);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(Output("items-same.sav"))));
    }

    [Fact]
    public void A_flag_added_and_then_cleared_gives_the_bytes_of_his_save()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        string added = Output("flag-added.sav");
        SaveEditReport report = SaveSplice.SetFlag(Save, added, "TEST_56_FLAG", true);

        Assert.Equal(101292, report.BytesBefore);
        Assert.Equal(report.BytesBefore + 4 + "TEST_56_FLAG".Length + 1, report.BytesAfter);
        Assert.Equal(4, Read(added).Properties.Single(item => item.Name == "EventFlags").Entries.Count());
        Assert.Equal("5", Read(added).Properties.Single(item => item.Name == "DeathCount").Value);

        string cleared = Output("flag-cleared.sav");
        SaveSplice.SetFlag(added, cleared, "TEST_56_FLAG", false);

        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(cleared)));
    }

    [Fact]
    public void A_real_item_row_not_in_the_list_is_added_and_every_other_property_is_unchanged()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveFile save = Read(Save);
        string[] held = Names(save, "ConsumableList");
        GameTableReport table = GameTables.Read(Game, "DT_ItemParameter");
        string name = table.Rows.Select(row => row.Name).First(item => !held.Contains(item));

        string output = Output("item-added.sav");
        SaveEditReport report = SaveSplice.SetListItem(Save, output, "ConsumableList", name, true, Game);

        SaveFile check = Read(output);
        Assert.Equal(120, check.Properties.Single(item => item.Name == "ConsumableList").Entries.Count());
        Assert.Contains(name, Names(check, "ConsumableList"));
        Assert.Equal(check.Properties.Single(item => item.Name == "DeathCount").Value, save.Properties.Single(item => item.Name == "DeathCount").Value);
        Assert.Equal(save.Properties.Single(item => item.Name == "ProgressionList").ValueBytes, check.Properties.Single(item => item.Name == "ProgressionList").ValueBytes);
        Assert.Equal(save.Properties.Single(item => item.Name == "EventFlags").ValueBytes, check.Properties.Single(item => item.Name == "EventFlags").ValueBytes);
        Assert.Equal(report.BytesAfter, new FileInfo(output).Length);

        string back = Output("item-back.sav");
        SaveSplice.SetListItem(output, back, "ConsumableList", name, false, Game);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(back)));
    }

    [Fact]
    public void A_progression_entry_is_added_and_then_removed_to_the_same_bytes()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveFile save = Read(Save);
        string[] held = Names(save, "ProgressionList");
        GameTableReport table = GameTables.Read(Game, "DT_ItemParameter");
        string name = table.Rows.Select(row => row.Name).First(item => !held.Contains(item));

        string added = Output("progress-added.sav");
        SaveSplice.SetListItem(Save, added, "ProgressionList", name, true, Game);
        Assert.Equal(11, Read(added).Properties.Single(item => item.Name == "ProgressionList").Entries.Count());

        string removed = Output("progress-removed.sav");
        SaveSplice.SetListItem(added, removed, "ProgressionList", name, false, Game);
        Assert.Equal(ModPack.Hash(File.ReadAllBytes(Save)), ModPack.Hash(File.ReadAllBytes(removed)));
    }

    [Fact]
    public void A_flag_already_set_is_refused_in_its_own_sentence()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetFlag(Save, Output("x.sav"), "STR_000_Intro", true));

        Assert.Contains("the flag 'STR_000_Intro' is already set", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Output("x.sav")));
    }

    [Fact]
    public void A_flag_that_is_not_there_to_clear_is_refused_and_the_three_it_holds_are_named()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetFlag(Save, Output("x.sav"), "NOT_A_FLAG", false));

        Assert.Contains("'NOT_A_FLAG' is not set", error.Message, StringComparison.Ordinal);
        Assert.Contains("STR_000_Intro", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Output("x.sav")));
    }

    [Fact]
    public void An_item_already_in_the_list_is_refused_in_its_own_sentence()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        string held = Names(Read(Save), "ConsumableList")[0];
        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetListItem(Save, Output("x.sav"), "ConsumableList", held, true, Game));

        Assert.Contains($"'{held}' is already in ConsumableList", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Output("x.sav")));
    }

    [Fact]
    public void An_item_that_is_not_there_to_remove_is_refused_in_its_own_sentence()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetListItem(Save, Output("x.sav"), "ConsumableList", "NOT_A_REAL_ROW", false, Game));

        Assert.Contains("'NOT_A_REAL_ROW' is not in ConsumableList", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Output("x.sav")));
    }

    [Fact]
    public void A_name_that_is_not_a_row_of_the_item_table_is_refused_with_the_row_count()
    {
        Assert.True(Ready, $"this test needs his save and his game folder at {Game}, and one is not there");

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetListItem(Save, Output("x.sav"), "ConsumableList", "NOT_A_REAL_ROW", true, Game));

        Assert.Contains("'NOT_A_REAL_ROW' is not a row of DT_ItemParameter", error.Message, StringComparison.Ordinal);
        Assert.Contains("745 row(s)", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Output("x.sav")));
    }


    [Fact]
    public void A_list_entry_this_build_cannot_end_gives_a_sentence_not_an_index_error()
    {
        Assert.True(Ready, "this test needs his save");

        Directory.CreateDirectory(_root);
        byte[] bytes = File.ReadAllBytes(Save);
        int at = -1;

        for (int i = 0; i + 9 < bytes.Length; i++)
        {
            if (bytes[i] == 0x05 && bytes[i + 1] == 0 && bytes[i + 2] == 0 && bytes[i + 3] == 0 && bytes[i + 4] == 0x4E && bytes[i + 5] == 0x6F && bytes[i + 6] == 0x6E && bytes[i + 7] == 0x65)
            {
                at = i;
                break;
            }
        }

        Assert.True(at > 0, "the save must hold a list end marker");
        for (int i = 0; i + 9 < bytes.Length; i++)
        {
            if (bytes[i] == 0x05 && bytes[i + 1] == 0 && bytes[i + 2] == 0 && bytes[i + 3] == 0 && bytes[i + 4] == 0x4E && bytes[i + 5] == 0x6F && bytes[i + 6] == 0x6E && bytes[i + 7] == 0x65 && bytes[i + 8] == 0x00) bytes[i + 8] = 0x01;
        }
        string broken = Path.Combine(_root, "broken.sav");
        File.WriteAllBytes(broken, bytes);

        SaveEditException error = Assert.Throws<SaveEditException>(() => SaveSplice.SetListItem(broken, Output("x.sav"), "ConsumableList", "Potion", false, Game));
        Assert.True(error.Message.Contains("could not be read to its end", StringComparison.Ordinal) || error.Message.Contains("no end marker", StringComparison.Ordinal), error.Message);
        Assert.False(File.Exists(Output("x.sav")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
