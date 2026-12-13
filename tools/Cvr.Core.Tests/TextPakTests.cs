using Cvr.Core.Deploy;
using Cvr.Core.Locres;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// One string of the game's text, in a pak that mounts after the game's own. The project
/// comes from <c>CVR_GAME</c>, and the tests fail when it is not there.
/// </summary>
public sealed class TextPakTests
{
    private static string Project =>
        Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    private static string Work()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-text-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void The_locres_holds_the_menu_text_it_should()
    {
        LocresEntry entry = Assert.Single(TextPak.Find(Project, "MenuText_Intro"));

        Assert.Equal("SystemText", entry.Namespace);
        Assert.Equal("MenuText_Intro", entry.Key);
        Assert.Equal("Press any button", entry.Value);
    }

    [Fact]
    public void One_text_becomes_a_pak_with_one_entry_that_reads_back_as_the_file()
    {
        string work = Work();

        try
        {
            string pak = Path.Combine(work, "ZZZ_cvr_text_P.pak");

            TextPakReport report = TextPak.Override(Project, "SystemText.MenuText_Intro", "MOD WORKS - PRESS A BUTTON", pak);

            Assert.True(report.Proven, report.Summary);
            Assert.Equal("Press any button", report.OldValue);
            Assert.Equal("MOD WORKS - PRESS A BUTTON", report.NewValue);
            Assert.Equal("../../../", report.MountPoint);
            Assert.Equal(TextPak.EntryPath, report.EntryPath);
            Assert.Equal(1, report.PakEntries);
            Assert.True(report.EntryMatches);

            // The entry is the locres file itself, byte for byte.
            byte[] entry = PakFile.ReadEntry(pak, TextPak.EntryPath);
            Assert.Equal(File.ReadAllBytes(report.LocresOut), entry);

            // The pak is a version 11 pak, and its one entry is stored, not compressed.
            PakReport read = PakFile.Read(pak);
            Assert.Equal(11, read.Version);
            PakEntry stored = Assert.Single(read.Entries);
            Assert.Equal(string.Empty, stored.Codec);
            Assert.True(report.LocresBytesAfter > report.LocresBytesBefore);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact]
    public void A_key_that_is_not_there_is_refused_and_no_pak_is_written()
    {
        string work = Work();

        try
        {
            string pak = Path.Combine(work, "ZZZ_cvr_text_P.pak");

            LocresException error = Assert.Throws<LocresException>(
                () => TextPak.Override(Project, "SystemText.NoSuchKey", "x", pak));

            Assert.Contains("no key named", error.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(pak));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact]
    public void A_pak_that_is_installed_is_named_so_it_mounts_after_the_game()
    {
        // Z sorts after C, and the suffix is the patch marker the game mounts last.
        Assert.Equal("ZZZ_toolkit_cvr_text_P.pak", PakInstall.TargetName("cvr_text.pak"));
        Assert.True(string.CompareOrdinal(PakInstall.TargetName("cvr_text.pak"), "CVR-Windows.pak") > 0);
    }

    [Fact]
    public void A_name_that_already_carries_the_marks_keeps_each_of_them_once()
    {
        // The installer adds its prefix and its patch marker, and never twice.
        Assert.Equal("ZZZ_toolkit_cvr_text_P.pak", PakInstall.TargetName("ZZZ_cvr_text_P.pak"));
        Assert.Equal("ZZZ_toolkit_cvr_text_P.pak", PakInstall.TargetName("ZZZ_toolkit_cvr_text_P.pak"));
        Assert.Equal("ZZZ_toolkit_cvr_text_P.pak", PakInstall.TargetName("ZZZ_toolkit_ZZZ_cvr_text_P_P.pak"));
    }
}
