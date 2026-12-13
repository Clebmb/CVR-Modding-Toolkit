using System.Text.Json;
using Cvr.Core.Items;
using Cvr.Core.Tables;
using Cvr.Server;
using Xunit;

namespace Cvr.Server.Tests;

/// <summary>
/// The panel's row count and the status bar's count are one read. The tests run against a
/// fixture folder made from the table, not against his game folder, and a missing table
/// fails the test with a sentence instead of passing it.
/// </summary>
public sealed class SaveEditorCountTests
{
    private static readonly string Game = TableTests.GameFolder;

    private static JsonElement State(string gameFolder)
    {
        object state = SaveEditorApi.State(gameFolder, null);
        string json = JsonSerializer.Serialize(state);

        return JsonDocument.Parse(json).RootElement.Clone();
    }

    /// <summary>A folder that holds the item table at the path the resolver finds.</summary>
    private static string Fixture()
    {
        string root = Path.Combine(Path.GetTempPath(), "cvr-itemfixture-" + Guid.NewGuid().ToString("n"));
        // The fixture is a copy of the table folder, so every table the item card reads is there.
        Copy(Path.Combine(Game, "Content", "DataTable"), Path.Combine(root, "Content", "DataTable"));

        return root;
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (string file in Directory.EnumerateFiles(from, "*.uasset")) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));

        foreach (string folder in Directory.EnumerateDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    [Fact]
    public void The_panel_and_the_status_bar_show_the_same_row_count_from_one_function()
    {
        string folder = Fixture();

        try
        {
            JsonElement state = State(folder);
            int rows = state.GetProperty("rows").GetArrayLength();
            ItemReport report = ItemGraph.Read(folder, "Potion");

            Assert.True(rows > 0, $"the fixture holds the item table at '{ItemGraph.RowPath(folder)}', so the panel must show its rows, and it shows {rows}");
            Assert.Equal(ItemGraph.RowNames(folder).Count, rows);
            Assert.Equal(ItemGraph.RowNames(Game).Count, rows);
            Assert.Contains($"holds {rows} row(s)", report.Sum, StringComparison.Ordinal);
            Assert.Equal(JsonValueKind.Null, state.GetProperty("tableNote").ValueKind);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_read_of_zero_rows_is_a_sentence_not_a_silent_zero()
    {
        string empty = Path.Combine(Path.GetTempPath(), "cvr-norows-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(empty);

        try
        {
            JsonElement state = State(empty);
            string note = state.GetProperty("tableNote").GetString() ?? string.Empty;

            Assert.Equal(0, state.GetProperty("rows").GetArrayLength());
            Assert.False(string.IsNullOrWhiteSpace(note), "a folder with no item table must give a sentence, not a zero");
            Assert.Contains("could not be read from", note, StringComparison.Ordinal);
            Assert.Contains("names the save holds", note, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(empty, true);
        }
    }
}

/// <summary>The game folder every table test reads. A missing install fails, and says so.</summary>
internal static class TableTests
{
    public static string GameFolder
    {
        get
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CVR");

            if (!File.Exists(Path.Combine(folder, "Content", "DataTable", "DT_ItemParameter.uasset")))
            {
                Assert.Fail($"this test needs the item table at '{folder}\\Content\\DataTable\\DT_ItemParameter.uasset', and it is not there");
            }

            return folder;
        }
    }
}
