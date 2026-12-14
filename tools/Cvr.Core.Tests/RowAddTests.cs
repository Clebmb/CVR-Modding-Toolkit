using Cvr.Core.Tables;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// A new row in a real table, without Unreal: the row starts as a copy of one that
/// is there, the values asked for are written on top, and the copy is read back. The
/// tables come from the machine's source project when there is one, so the tests
/// that need them step aside when there is none.
/// </summary>
public class RowAddTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-rows-" + Guid.NewGuid().ToString("n"));

    public RowAddTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Fact]
    public void A_template_that_is_not_there_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "no-template.uasset");

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.AddRow(game, "DT_EnemyParameter", "NoSuchRow", "MyEnemy", new Dictionary<string, string>(), output));

        Assert.Contains("no row named 'NoSuchRow'", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_name_the_table_already_holds_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        string output = Path.Combine(_root, "same-name.uasset");
        string first = GameTables.Read(game, "DT_EnemyParameter").Rows[0].Name;

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.AddRow(game, "DT_EnemyParameter", first, first, new Dictionary<string, string>(), output));

        Assert.Contains("already holds a row named", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_value_this_build_does_not_write_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        string template = GameTables.Read(game, "DT_EnemyParameter").Rows[0].Name;
        string output = Path.Combine(_root, "read-only.uasset");

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.AddRow(game, "DT_EnemyParameter", template, "MyEnemy", new Dictionary<string, string> { ["SpawnClass"] = "/Game/Nope" }, output));

        Assert.Contains("does not write", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_new_enemy_row_reads_back_and_every_other_row_is_the_same()
    {
        string? game = Game();

        if (game is null) return;

        GameTableReport before = GameTables.Read(game, "DT_EnemyParameter");
        GameTableRow template = before.Rows[0];
        GameTableField? health = template.Fields.FirstOrDefault(field => field.Name == "MinHealth" && field.Editable);

        if (health is null) return;

        int was = int.TryParse(health.Value, out int number) ? number : 0;
        string output = Path.Combine(_root, "DT_EnemyParameter.uasset");

        TableAddResult result = GameTables.AddRow(
            game,
            "DT_EnemyParameter",
            template.Name,
            "MyEnemy",
            new Dictionary<string, string> { ["MinHealth"] = (was + 7).ToString() },
            output);

        Assert.True(result.OtherRowsUnchanged);
        Assert.Equal(before.Rows.Count + 1, result.RowsAfter);
        Assert.True(File.Exists(output));
        Assert.Contains("was added from", result.Summary, StringComparison.Ordinal);

        GameTableReport after = GameTables.ReadFile(output, "DT_EnemyParameter");
        GameTableRow made = Assert.Single(after.Rows, row => row.Name == "MyEnemy");

        Assert.Equal((was + 7).ToString(), made.Fields.Single(field => field.Name == "MinHealth").Value);

        // The row keeps the template's class, so it names a class the game already has.
        Assert.Equal(
            template.Fields.Single(field => field.Name == template.Fields.First(item => item.Kind == "asset").Name).Value,
            made.Fields.Single(field => field.Kind == "asset").Value);

        // Every other row is exactly as it was.
        foreach (GameTableRow row in before.Rows)
        {
            GameTableRow now = after.Rows.Single(item => item.Name == row.Name);
            Assert.Equal(row.Fields.Select(field => field.Value), now.Fields.Select(field => field.Value));
        }
    }

    [Fact]
    public void A_dry_run_adds_nothing_and_names_what_it_would_do()
    {
        string? game = Game();

        if (game is null) return;

        string template = GameTables.Read(game, "DT_EnemyParameter").Rows[0].Name;
        string output = Path.Combine(_root, "dry.uasset");

        TableAddResult result = GameTables.AddRow(game, "DT_EnemyParameter", template, "MyDryEnemy", new Dictionary<string, string>(), output, dryRun: true);

        Assert.True(result.DryRun);
        Assert.Contains("dry run", result.Summary, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_write_into_the_game_table_folder_is_refused()
    {
        string? game = Game();

        if (game is null) return;

        string template = GameTables.Read(game, "DT_EnemyParameter").Rows[0].Name;
        string inside = Path.Combine(game, "Content", "DataTable", "DT_EnemyParameter.uasset");

        TableException error = Assert.Throws<TableException>(() =>
            GameTables.AddRow(game, "DT_EnemyParameter", template, "MyEnemy", new Dictionary<string, string>(), inside));

        Assert.Contains("game's own table folder", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The source project this machine has, when it has one.</summary>
    private static string? Game()
    {
        string? named = Environment.GetEnvironmentVariable("CVR_GAME");

        if (named is not null && Directory.Exists(Path.Combine(named, "Content", "DataTable"))) return named;

        foreach (string folder in new[]
        {
            @"C:\Users\User\Documents\CVR",
            @"C:\Games\CVR\CVR",
        })
        {
            if (Directory.Exists(Path.Combine(folder, "Content", "DataTable"))) return folder;
        }

        return null;
    }
}
