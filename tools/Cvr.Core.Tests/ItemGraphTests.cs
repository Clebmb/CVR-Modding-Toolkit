using Cvr.Core.Items;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The item graph: one real item with everything that points at it, one weapon with the
/// class it names, and the fault rule on its own.
/// </summary>
public sealed class ItemGraphTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-items-" + Guid.NewGuid().ToString("n"));

    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    private static bool HasData => File.Exists(Path.Combine(Game, "Content", "DataTable", "DT_ItemParameter.uasset"));

    [Fact]
    public void One_item_answers_what_it_is_and_what_uses_it()
    {
        if (!HasData) return;

        ItemReport report = ItemGraph.Read(Game, "Potion");
        ItemCard card = report.Card;

        Assert.True(card.HasRow);
        Assert.Equal(745, report.Rows);

        // What it is: a base row with a limit, and its kind row with the value it adds.
        Assert.Contains(card.Base, field => field.Name == "ItemLimit" && field.Value == "9");
        ItemKind kind = Assert.Single(card.Kinds);
        Assert.Equal("Item/DT_ConsumableParameter", kind.Table);
        Assert.Contains(kind.Fields, field => field.Name == "EffectValue");

        // Where it drops: the enemy pool holds its name as a row.
        ItemDrop drop = Assert.Single(card.Drops);
        Assert.Equal(ItemGraph.PoolTable, drop.Pool);
        Assert.Equal("27", drop.Ratio);
        Assert.Equal(23.7, drop.Share);

        // Which save list holds it.
        ItemHolder holder = Assert.Single(card.Lists);
        Assert.Equal("ConsumableList", holder.List);

        Assert.Empty(card.Faults);
    }

    [Fact]
    public void A_weapon_names_the_class_its_use_spawns_and_the_package_is_there()
    {
        if (!HasData) return;

        ItemCard card = ItemGraph.Read(Game, "Knife").Card;
        ItemPoint point = Assert.Single(card.Points);

        Assert.Equal("SpawnClass", point.Field);
        Assert.Equal("BP_Knife_C", point.Class);
        Assert.Equal("/Game/Character/Player/Soma/Weapon/Knife/BP_Knife", point.Asset);
        Assert.True(point.Found);
        Assert.Empty(card.Faults);
    }

    [Fact]
    public void No_name_a_pool_or_a_save_list_holds_is_without_a_row()
    {
        if (!HasData) return;

        ItemReport report = ItemGraph.Read(Game, "Potion");

        Assert.Empty(report.Missing);
        Assert.Empty(report.BrokenPoints);
        Assert.Equal(0, report.MissingRows);
        Assert.Contains("Every class a kind row names has a package", report.Sum, StringComparison.Ordinal);
        Assert.Contains("no name uses a row that does not exist", report.Sum, StringComparison.Ordinal);
    }

    [Fact]
    public void A_candle_drop_is_a_pickup_and_not_an_item()
    {
        if (!HasData) return;

        ItemReport report = ItemGraph.Read(Game, "HeartSmall");

        Assert.False(report.Card.HasRow);
        Assert.Empty(report.Card.Drops);
        Assert.Contains(report.Notes, note => note.Contains("is a candle drop, not an item", StringComparison.Ordinal));
    }

    [Fact]
    public void A_name_nothing_refers_to_is_a_card_with_no_fault()
    {
        if (!HasData) return;

        ItemCard card = ItemGraph.Read(Game, "NoSuchItemName").Card;

        Assert.False(card.HasRow);
        Assert.Empty(card.Base);
        Assert.Empty(card.Kinds);
        Assert.Empty(card.Points);
        Assert.Empty(card.Drops);
        Assert.Empty(card.Lists);
        Assert.Empty(card.Faults);
    }

    [Fact]
    public void The_fault_rule_names_a_reference_with_no_row()
    {
        IReadOnlyList<string> missing = ItemFaults.Names(
            new[] { "Potion", "GhostItem", "", "HeartSmall" },
            new[] { "Potion", "HeartSmall", "Knife" });

        Assert.Equal(new[] { "GhostItem" }, missing.ToArray());
    }

    [Fact]
    public void A_game_with_no_tables_is_refused_with_a_sentence()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Content"));

        ItemException error = Assert.Throws<ItemException>(() => ItemGraph.Read(game, "Potion"));

        Assert.Contains("the item graph needs DT_ItemParameter", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_with_no_content_is_refused_with_a_sentence()
    {
        string game = Path.Combine(_root, "bare");
        Directory.CreateDirectory(game);

        ItemException error = Assert.Throws<ItemException>(() => ItemGraph.Read(game, "Potion"));

        Assert.Contains("no Content folder", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
