using Cvr.Core.Drops;
using Xunit;

namespace Cvr.Core.Tests;

public class DropPoolTests
{
    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    [Fact]
    public void The_enemy_pool_holds_its_ratios_and_their_total()
    {
        DropPoolReport report = EnemyDropPool.Read(Game);

        Assert.Equal(13, report.Rows);
        Assert.Equal(10, report.WithRatio);
        Assert.Equal(114, report.Total);
        Assert.Equal(new[] { "GreatElixir", "MiracleCure", "MedicineJar" }, report.WithoutRatio.ToArray());
        Assert.Equal("27", report.Items.First(item => item.Item == "Potion").Ratio);
    }

    [Fact]
    public void Each_item_holds_its_share_of_the_total_and_it_is_not_a_percent()
    {
        DropPoolReport report = EnemyDropPool.Read(Game);

        Assert.Equal(23.7, report.Items.First(item => item.Item == "Potion").Share);
        Assert.Equal(2.6, report.Items.First(item => item.Item == "PotionSuper").Share);
        Assert.True(report.Total > 100, "the ratios add up past 100, so a ratio is a weight and not a percent");
    }

    [Fact]
    public void The_enemy_blueprint_holds_the_two_drop_rates()
    {
        DropPoolReport report = EnemyDropPool.Read(Game);

        Assert.Equal(0.05, report.BaseItemDropRate, 3);
        Assert.Equal(0.5, report.GoldenItemDropRate, 3);
        Assert.Empty(report.RatesNote);
    }

    [Fact]
    public void The_candle_groups_hold_a_ratio_of_two_hundred()
    {
        DropPoolReport report = EnemyDropPool.Read(Game);

        Assert.Equal(6, report.CandleGroups);
        Assert.True(report.CandleTotal >= 200);
    }

    [Fact]
    public void A_game_with_no_pool_is_refused_with_a_sentence()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-pool-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            DropPoolException error = Assert.Throws<DropPoolException>(() => EnemyDropPool.Read(folder));

            Assert.Contains(EnemyDropPool.TableName, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
