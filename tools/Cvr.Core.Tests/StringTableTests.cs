using System.Security.Cryptography;
using Cvr.Core.Strings;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 52: the string tables. The reader reads all three of his tables in file
/// order, a copy with no change gives the same bytes, one value is written and read
/// back, and a file whose size or header does not fit is refused.
/// </summary>
public class StringTableTests
{
    [Fact]
    public void The_three_real_tables_read_in_file_order()
    {
        string? game = Game();

        if (game is null) return;

        StringTableReport text = StringTables.Read(game, "ST_GameText");
        StringTableReport system = StringTables.Read(game, "ST_SystemText");
        StringTableReport scenario = StringTables.Read(game, "ST_ScenarioText");

        Assert.Equal("GameText", text.TableId);
        Assert.Equal(1307, text.Entries.Count);
        Assert.Equal("ItemName_QuickSlide", text.Entries[0].Key);
        Assert.False(string.IsNullOrEmpty(text.Entries[0].Value));
        Assert.Empty(text.Skipped);

        Assert.Equal("SystemText", system.TableId);
        Assert.Equal(103, system.Entries.Count);
        Assert.Equal("MenuText_Save", system.Entries[0].Key);
        Assert.Equal("Save", system.Entries[0].Value);

        Assert.Equal("ST_ScenarioText", scenario.TableId);
        Assert.Equal(2, scenario.Entries.Count);
        Assert.Equal(new[] { "IntroText_0", "IntroText_1" }, scenario.Entries.Select(entry => entry.Key).ToArray());

        Assert.All(new[] { text, system, scenario }, report => Assert.Equal(64, report.Sha256.Length));
    }

    [Fact]
    public void A_copy_with_no_change_gives_the_input_bytes()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();

        foreach (string name in StringTables.Names)
        {
            StringTableReport before = StringTables.Read(game, name);
            string output = Path.Combine(folder.Path, name + ".uasset");
            StringWriteResult result = StringTables.Set(game, name, before.Entries[0].Key, before.Entries[0].Value, output);

            Assert.True(result.Proved, result.Summary);
            Assert.Equal(before.Sha256, result.Sha256);

            StringTableReport after = StringTables.ReadFile(name, output);
            Assert.Equal(before.Entries, after.Entries);
            Assert.Equal(before.TableId, after.TableId);
        }
    }

    [Fact]
    public void One_value_is_written_and_read_back_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        StringTableReport before = StringTables.Read(game, "ST_SystemText");
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "ST_SystemText.uasset");
        StringWriteResult result = StringTables.Set(game, "ST_SystemText", "MenuText_Save", "Continue", output);

        Assert.True(result.Proved, result.Summary);

        StringTableReport copy = StringTables.ReadFile("ST_SystemText", output);
        Assert.Equal(103, copy.Entries.Count);
        Assert.Equal("Continue", copy.Entries[0].Value);
        Assert.Equal(before.Entries.Skip(1).ToArray(), copy.Entries.Skip(1).ToArray());

        StringTableReport real = StringTables.Read(game, "ST_SystemText");
        Assert.Equal(before.Sha256, real.Sha256);
        Assert.Equal("Save", real.Entries[0].Value);
    }

    [Fact]
    public void A_long_text_with_a_line_break_is_written_and_read_back()
    {
        string? game = Game();

        if (game is null) return;

        string longText = "A line that runs past the width of one row, so the panel has to wrap it.\nA second line after the break, and the writer must keep it.";
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "ST_ScenarioText.uasset");
        StringWriteResult result = StringTables.Set(game, "ST_ScenarioText", "IntroText_0", longText, output);

        Assert.True(result.Proved, result.Summary);

        StringTableReport copy = StringTables.ReadFile("ST_ScenarioText", output);
        Assert.Equal(longText, copy.Entries.Single(entry => entry.Key == "IntroText_0").Value);
        Assert.Equal(2, copy.Entries.Count);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "ST_SystemText.uasset");
        StringWriteResult result = StringTables.Set(game, "ST_SystemText", "MenuText_Save", "Continue", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void A_short_file_and_a_wrong_header_are_refused_with_a_sentence()
    {
        string? game = Game();

        if (game is null) return;

        string source = StringTables.PathOf(game, "ST_ScenarioText");
        using var folder = new TempFolder();

        // A file cut inside the payload, and a file whose key count runs past the end.
        byte[] cut = File.ReadAllBytes(source).Take(1700).ToArray();
        string shortPath = Path.Combine(folder.Path, "short.uasset");
        File.WriteAllBytes(shortPath, cut);

        StringTableException error = Assert.Throws<StringTableException>(() => StringTables.ReadFile("ST_ScenarioText", shortPath));
        Assert.Contains("this build", error.Message, StringComparison.Ordinal);

        byte[] counted = File.ReadAllBytes(source);
        counted[1580 + 13 + 20] = 99;
        counted[1580 + 13 + 21] = 99;
        string countedPath = Path.Combine(folder.Path, "counted.uasset");
        File.WriteAllBytes(countedPath, counted);

        StringTableException size = Assert.Throws<StringTableException>(() => StringTables.ReadFile("ST_ScenarioText", countedPath));
        Assert.Contains("does not match", size.Message, StringComparison.Ordinal);

        byte[] odd = File.ReadAllBytes(source);
        odd[1580] = 9;
        string oddPath = Path.Combine(folder.Path, "odd.uasset");
        File.WriteAllBytes(oddPath, odd);

        StringTableException header = Assert.Throws<StringTableException>(() => StringTables.ReadFile("ST_ScenarioText", oddPath));
        Assert.Contains("header this build does not read", header.Message, StringComparison.Ordinal);

        StringTableException key = Assert.Throws<StringTableException>(() =>
            StringTables.Set(game, "ST_SystemText", "NoSuchKey", "x", Path.Combine(folder.Path, "none.uasset")));
        Assert.Contains("no key named 'NoSuchKey'", key.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_a_table_names_and_the_string_table_does_not_hold_fails_the_gate()
    {
        GameFacts missing = Facts("NoSuchKey", new[] { "MenuText_Save" });
        Finding error = GameValidator.Validate(missing).Findings.Single(finding => finding.Code == FindingCodes.StringKeyMissing);

        Assert.True(error.IsError);
        Assert.Equal("DT_GuideParameter.uasset", error.File);
        Assert.Equal("NoSuchKey", error.Field);
        Assert.Contains("the string tables do not hold", error.Message, StringComparison.Ordinal);

        GameFacts held = Facts("MenuText_Save", new[] { "MenuText_Save" });
        Assert.DoesNotContain(GameValidator.Validate(held).Findings, finding => finding.Code == FindingCodes.StringKeyMissing);

        GameFacts noReader = Facts("MenuText_Save", Array.Empty<string>());
        Assert.Contains(GameValidator.Validate(noReader).Findings, finding => finding.Code == FindingCodes.StringKeyMissing && finding.IsUnproven);
    }

    private static GameFacts Facts(string key, string[] known) => new(
        "fixture",
        Array.Empty<GameRow>(),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<DropReference>(),
        Array.Empty<SaveItemReference>(),
        Array.Empty<ChestFlagReference>(),
        Array.Empty<TextureFact>(),
        Array.Empty<RequirementReference>(),
        new[] { new StringKeyReference("DT_GuideParameter.uasset", key) },
        known.ToHashSet(StringComparer.Ordinal),
        Array.Empty<RoomSize>(),
        Array.Empty<AssetReference>());

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR", @"C:\Games\CVR\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "Content", "StringTable", "ST_GameText.uasset"))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-strings-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
