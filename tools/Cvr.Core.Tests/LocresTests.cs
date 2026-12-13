using Cvr.Core.Locres;
using Cvr.Core.Validation;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// Phase 53: the locres file. His file reads, a copy with no change gives the same
/// bytes, one text is written and read back, a text two keys share is split, and a
/// file that is cut, has no magic, has another version or has a wrong name hash is
/// refused with a sentence.
/// </summary>
public class LocresTests
{
    [Fact]
    public void The_real_file_reads_with_its_namespaces_and_keys()
    {
        string? game = Game();

        if (game is null) return;

        LocresReport report = LocresFile.Read(game);

        Assert.Equal(3, report.Version);
        Assert.Equal(1412, report.EntryCount);
        Assert.Equal(3, report.NamespaceCount);
        Assert.Equal(new[] { "GameText", "ST_ScenarioText", "SystemText" }, report.Namespaces);
        Assert.Equal(1412, report.Entries.Count);
        Assert.Equal(51227, report.TextTableOffset);

        LocresEntry first = report.Entries[0];
        Assert.Equal("GameText", first.Namespace);
        Assert.Equal("ItemName_ThousandYearEgg", first.Key);
        Assert.False(string.IsNullOrEmpty(first.Value));
        Assert.Equal(0, first.TextIndex);

        Assert.All(report.Namespaces, name => Assert.Contains(report.Entries, entry => entry.Namespace == name));
        Assert.Contains(report.Texts, text => text.References > 1);
    }

    [Fact]
    public void A_copy_with_no_change_gives_the_input_bytes()
    {
        string? game = Game();

        if (game is null) return;

        LocresReport before = LocresFile.Read(game);
        LocresEntry entry = before.Entries[0];
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "Game.locres");
        LocresWriteResult result = LocresFile.Set(game, entry.Namespace, entry.Key, entry.Value, output);

        Assert.True(result.Proved, result.Summary);
        Assert.Equal(before.Sha256, result.Sha256);
        Assert.Equal(before.Bytes, result.BytesAfter);
        Assert.Equal(before.Entries, LocresFile.ReadFile(output).Entries);
    }

    [Fact]
    public void One_text_is_written_and_read_back_and_the_game_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        LocresReport before = LocresFile.Read(game);
        LocresEntry entry = before.Entries[0];
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "Game.locres");
        LocresWriteResult result = LocresFile.Set(game, entry.Namespace, entry.Key, "Thousand Year Egg", output);

        Assert.True(result.Proved, result.Summary);

        LocresReport copy = LocresFile.ReadFile(output);
        Assert.Equal(1412, copy.Entries.Count);
        Assert.Equal("Thousand Year Egg", copy.Entries[0].Value);
        Assert.Equal(before.Entries.Skip(1).ToArray(), copy.Entries.Skip(1).ToArray());

        LocresReport real = LocresFile.Read(game);
        Assert.Equal(before.Sha256, real.Sha256);
    }

    [Fact]
    public void A_text_two_keys_share_is_split_so_the_other_key_keeps_its_own()
    {
        string? game = Game();

        if (game is null) return;

        LocresReport before = LocresFile.Read(game);
        LocresText shared = before.Texts.First(text => text.References > 1);
        LocresEntry owner = before.Entries.First(entry => entry.TextIndex == shared.Index);
        LocresEntry sibling = before.Entries.First(entry => entry.TextIndex == shared.Index && entry != owner);

        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "Game.locres");
        LocresWriteResult result = LocresFile.Set(game, owner.Namespace, owner.Key, "Only this one", output);

        Assert.True(result.Proved, result.Summary);
        Assert.True(result.Shared);

        LocresReport copy = LocresFile.ReadFile(output);
        Assert.Equal(1412, copy.Entries.Count);

        LocresEntry changed = copy.Entries.Single(entry => entry.Namespace == owner.Namespace && entry.Key == owner.Key);
        LocresEntry kept = copy.Entries.Single(entry => entry.Namespace == sibling.Namespace && entry.Key == sibling.Key);

        Assert.Equal("Only this one", changed.Value);
        Assert.Equal(shared.Value, kept.Value);
        Assert.NotEqual(changed.TextIndex, kept.TextIndex);
        Assert.Equal(shared.References - 1, copy.Texts[shared.Index].References);
    }

    [Fact]
    public void A_long_text_with_a_line_break_is_written_and_read_back()
    {
        string? game = Game();

        if (game is null) return;

        string longText = "The gate is shut, and the hall is cold.\nThis line is after the break, so the file keeps it.";
        LocresEntry entry = LocresFile.Read(game).Entries[0];
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "Game.locres");
        LocresWriteResult result = LocresFile.Set(game, entry.Namespace, entry.Key, longText, output);

        Assert.True(result.Proved, result.Summary);
        Assert.Equal(longText, LocresFile.ReadFile(output).Entries[0].Value);
    }

    [Fact]
    public void A_dry_run_keeps_nothing()
    {
        string? game = Game();

        if (game is null) return;

        LocresEntry entry = LocresFile.Read(game).Entries[0];
        using var folder = new TempFolder();
        string output = Path.Combine(folder.Path, "Game.locres");
        LocresWriteResult result = LocresFile.Set(game, entry.Namespace, entry.Key, "Checked", output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("nothing was written", result.Summary, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void A_cut_file_no_magic_another_version_and_a_wrong_hash_are_refused()
    {
        string? game = Game();

        if (game is null) return;

        string source = LocresFile.PathOf(game);
        byte[] file = File.ReadAllBytes(source);
        using var folder = new TempFolder();

        LocresException cut = Assert.Throws<LocresException>(() => Read(folder, file.Take(40_000).ToArray()));
        Assert.Contains("its size does not match", cut.Message, StringComparison.Ordinal);

        byte[] magic = (byte[])file.Clone();
        magic[0] = 0x77;
        LocresException wrongMagic = Assert.Throws<LocresException>(() => Read(folder, magic));
        Assert.Contains("does not start with the locres magic", wrongMagic.Message, StringComparison.Ordinal);

        byte[] version = (byte[])file.Clone();
        version[16] = 2;
        LocresException wrongVersion = Assert.Throws<LocresException>(() => Read(folder, version));
        Assert.Contains("version 2, which this build does not read", wrongVersion.Message, StringComparison.Ordinal);

        byte[] hash = (byte[])file.Clone();
        hash[33] = (byte)(hash[33] ^ 0x01);
        LocresException wrongHash = Assert.Throws<LocresException>(() => Read(folder, hash));
        Assert.Contains("the name does not match its hash", wrongHash.Message, StringComparison.Ordinal);

        LocresException missing = Assert.Throws<LocresException>(() =>
            LocresFile.Set(game, "GameText", "NoSuchKey", "x", Path.Combine(folder.Path, "none.locres")));
        Assert.Contains("no key named 'NoSuchKey'", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_that_reads_two_ways_fails_the_gate_and_the_real_file_has_none()
    {
        GameFacts differs = Facts(new[] { new LocresDiff("GameText", "ItemName_BrassKnuckles", "Brass Knuckles", "Brass Knuckle") });

        Finding warning = GameValidator.Validate(differs).Findings.Single(finding => finding.Code == FindingCodes.LocresDiffers);

        Assert.Equal(FindingLevel.Warning, warning.Level);
        Assert.Equal("Game.locres", warning.File);
        Assert.Contains("change both", warning.Message, StringComparison.Ordinal);

        GameFacts agrees = Facts(Array.Empty<LocresDiff>());
        Assert.DoesNotContain(GameValidator.Validate(agrees).Findings, finding => finding.Code == FindingCodes.LocresDiffers);

        string? game = Game();

        if (game is null) return;

        LocresReport report = LocresFile.Read(game);
        Assert.Equal(1412, report.EntryCount);
        Assert.DoesNotContain(GameValidator.Validate(GameFactsLoader.Load(game)).Findings, finding => finding.Code == FindingCodes.LocresDiffers);
    }

    private static GameFacts Facts(LocresDiff[] diffs) => new(
        "fixture",
        Array.Empty<GameRow>(),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<DropReference>(),
        Array.Empty<SaveItemReference>(),
        Array.Empty<ChestFlagReference>(),
        Array.Empty<TextureFact>(),
        Array.Empty<RequirementReference>(),
        Array.Empty<StringKeyReference>(),
        new HashSet<string>(StringComparer.Ordinal),
        Array.Empty<RoomSize>(),
        Array.Empty<AssetReference>())
    {
        LocresDiffs = diffs,
        LocresCompared = 1412,
    };

    private static LocresReport Read(TempFolder folder, byte[] bytes)
    {
        string path = Path.Combine(folder.Path, "Game.locres");
        File.WriteAllBytes(path, bytes);

        return LocresFile.ReadFile(path);
    }

    private static string? Game()
    {
        foreach (string? folder in new string?[] { Environment.GetEnvironmentVariable("CVR_GAME"), @"C:\Users\User\Documents\CVR" })
        {
            if (!string.IsNullOrWhiteSpace(folder) && File.Exists(LocresFile.PathOf(folder))) return folder;
        }

        return null;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-locres-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
