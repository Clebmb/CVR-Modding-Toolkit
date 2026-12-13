using System.Text;
using Cvr.Core.Saves;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The save reader on the machine's own saves: both files read, every byte
/// round-trips, a cut or foreign file is refused with a sentence, and a type this
/// build does not know is kept and listed. The tests that need the real files step
/// aside when this machine has none.
/// </summary>
public class SaveTests
{
    [Fact]
    public void Both_real_saves_read_and_give_their_own_bytes_back()
    {
        foreach (string name in new[] { "Data0.sav", "System.sav" })
        {
            string? path = Save(name);

            if (path is null) continue;

            byte[] bytes = File.ReadAllBytes(path);
            SaveFile save = Gvas.Parse(bytes, path);

            Assert.Equal(3, save.Header.SaveVersion);
            Assert.Equal(1012, save.Header.PackageUe5);
            Assert.Equal("5.4.4", save.Header.Engine);
            Assert.False(string.IsNullOrWhiteSpace(save.Header.ClassName));
            Assert.NotEmpty(save.Properties);
            Assert.Equal(bytes, Gvas.Write(save));
        }
    }

    [Fact]
    public void Data0_reads_its_flags_counts_and_item_lists()
    {
        string? path = Save("Data0.sav");

        if (path is null) return;

        SaveFile save = Gvas.Read(path);

        Assert.Equal(28, save.Properties.Count);
        Assert.Equal("true", Property(save, "FirstTimeFlag").Value);
        Assert.Equal("5", Property(save, "DeathCount").Value);
        Assert.Equal("END_001", Property(save, "CurrentRoom").Value);

        SaveProperty events = Property(save, "EventFlags");
        Assert.True(events.Understood, events.Value);
        Assert.NotEmpty(events.Entries);

        SaveProperty consumables = Property(save, "ConsumableList");
        Assert.True(consumables.Understood, consumables.Value);
        Assert.Equal(119, consumables.Entries.Count);
        Assert.All(consumables.Entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value)));

        // A map of a struct type is kept and named, never guessed.
        Assert.Contains(save.NotRead, property => property.Name == "RandomRooms");
    }

    [Fact]
    public void System_reads_its_guide_unlocks_as_a_list()
    {
        string? path = Save("System.sav");

        if (path is null) return;

        SaveFile save = Gvas.Read(path);

        SaveProperty guides = Property(save, "GuideUnlocks");
        Assert.True(guides.Understood, guides.Value);
        Assert.Equal(4, guides.Entries.Count);
        Assert.Contains(guides.Entries, entry => entry.Value == "HiddenWalls");
    }

    [Fact]
    public void A_truncated_save_is_refused_with_a_sentence()
    {
        string? path = Save("Data0.sav");

        if (path is null) return;

        byte[] bytes = File.ReadAllBytes(path);

        SaveFormatException error = Assert.Throws<SaveFormatException>(() => Gvas.Parse(bytes[..1500], "cut.sav"));

        Assert.Contains("the save ends at offset 1500", error.Message);
    }

    [Fact]
    public void A_file_that_does_not_start_with_GVAS_is_refused_with_a_sentence()
    {
        string? path = Save("Data0.sav");

        if (path is null) return;

        byte[] bytes = File.ReadAllBytes(path);
        bytes[0] = (byte)'X';

        SaveFormatException error = Assert.Throws<SaveFormatException>(() => Gvas.Parse(bytes, "wrong-magic.sav"));

        Assert.Contains("this is not a save file", error.Message);
        Assert.Contains("'XVAS'", error.Message);
    }

    [Fact]
    public void A_save_version_this_build_does_not_know_is_refused_with_a_sentence()
    {
        string? path = Save("Data0.sav");

        if (path is null) return;

        byte[] bytes = File.ReadAllBytes(path);
        BitConverter.GetBytes(2).CopyTo(bytes, 4);

        SaveFormatException error = Assert.Throws<SaveFormatException>(() => Gvas.Parse(bytes, "old.sav"));

        Assert.Contains("save version 2", error.Message);
        Assert.Contains("this build reads version 3", error.Message);
    }

    [Fact]
    public void A_property_type_this_build_does_not_know_is_kept_and_listed()
    {
        byte[] value = { 1, 2, 3, 4 };
        byte[] bytes = Synthetic("WatProperty", value);
        SaveFile save = Gvas.Parse(bytes, "wat.sav");

        SaveProperty property = Assert.Single(save.Properties);
        Assert.Equal("Mystery", property.Name);
        Assert.Equal("WatProperty", property.Type);
        Assert.False(property.Understood);
        Assert.Contains("not read", property.Value);
        Assert.Single(save.NotRead);

        // The bytes it does not read are written back as they were.
        Assert.Equal(bytes, Gvas.Write(save));
    }

    /// <summary>A whole small save with one property whose type this build does not know.</summary>
    private static byte[] Synthetic(string type, byte[] value)
    {
        var output = new List<byte>();

        void Int32(int number) => output.AddRange(BitConverter.GetBytes(number));
        void UInt16(ushort number) => output.AddRange(BitConverter.GetBytes(number));
        void Text(string text)
        {
            byte[] letters = Encoding.ASCII.GetBytes(text);
            Int32(letters.Length + 1);
            output.AddRange(letters);
            output.Add(0);
        }

        output.AddRange(Encoding.ASCII.GetBytes("GVAS"));
        Int32(3);
        Int32(522);
        Int32(1012);
        UInt16(5);
        UInt16(4);
        UInt16(4);
        output.AddRange(BitConverter.GetBytes(0u));
        Text("++UE5+Release-5.4");
        Int32(3);
        Int32(0);
        Text("BP_TestSave_C");

        Text("Mystery");
        Text(type);
        Int32(0);
        Int32(value.Length);
        output.Add(0);
        output.AddRange(value);
        Text("None");
        output.AddRange(new byte[4]);

        return output.ToArray();
    }

    private static SaveProperty Property(SaveFile save, string name) => Assert.Single(save.Properties, property => property.Name == name);

    /// <summary>A real save on this machine, or null when there is none.</summary>
    private static string? Save(string name)
    {
        string? named = Environment.GetEnvironmentVariable("CVR_GAME");

        foreach (string? folder in new string?[] { named, @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;

            string path = Path.Combine(folder, "Saved", "SaveGames", name);

            if (File.Exists(path)) return path;
        }

        return null;
    }
}
