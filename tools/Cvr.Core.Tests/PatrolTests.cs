using Cvr.Core.Patrol;
using Xunit;

namespace Cvr.Core.Tests;

public class PatrolTests
{
    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    [Fact]
    public void The_game_trees_hold_their_patrol_tasks()
    {
        PatrolReport report = PatrolTrees.Read(Game);

        Assert.NotEmpty(report.Trees);
        PatrolTree flea = Assert.Single(report.Trees, tree => tree.Name == "BT_FleaMan");
        Assert.Equal(1, flea.PatrolTasks);
        Assert.Contains(flea.PatrolNodes, node => node.Class == "BTT_FleaManPatrol_C");
    }

    [Fact]
    public void A_patrol_task_gives_its_numbers_from_its_own_blueprint()
    {
        PatrolReport report = PatrolTrees.Read(Game);
        PatrolNode node = Assert.Single(
            Assert.Single(report.Trees, tree => tree.Name == "BT_FleaMan").PatrolNodes,
            item => item.Class == "BTT_FleaManPatrol_C");

        Assert.Contains(node.Values, value => value.Name == "HighJumpRate" && value.Value == "0.3");
        Assert.Contains(node.Values, value => value.Name == "HighForwardRate" && value.Value == "0.7");
        Assert.Contains(node.Values, value => value.Name == "LowJumpRange1" && value.Value.Contains(" to ", StringComparison.Ordinal));
        Assert.Equal("task", node.Kind);
    }

    [Fact]
    public void A_folder_without_trees_says_so_instead_of_guessing()
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cvr-patrol-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(folder, "Content"));

        try
        {
            PatrolReport report = PatrolTrees.Read(folder);

            Assert.Empty(report.Trees);
            Assert.Empty(report.Notes);
        }
        finally
        {
            System.IO.Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_game_with_no_content_folder_is_refused_with_a_sentence()
    {
        PatrolException error = Assert.Throws<PatrolException>(() => PatrolTrees.Read(@"C:\no\such\folder"));

        Assert.Contains("no Content folder", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_leaves_the_tree_on_disk_unchanged()
    {
        string path = System.IO.Path.Combine(Game, "Content", "Character", "Enemy", "FleaMan", "AI", "BT_FleaMan.uasset");
        string before = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

        PatrolTrees.Read(Game);

        string after = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

        Assert.Equal(before, after);
    }

    [Fact]
    public void A_shared_patrol_task_is_found_outside_the_tree_folder()
    {
        PatrolReport report = PatrolTrees.Read(Game);
        PatrolNode task = Assert.Single(Assert.Single(report.Trees, tree => tree.Name == "BT_BlackPanther").PatrolNodes);

        Assert.Equal("BTT_MoveForward_C", task.Class);
        Assert.Contains(task.Values, value => value.Name == "MovementRate" && value.Value == "1");
        Assert.Empty(task.Parent.Length == 0 ? new[] { "no parent" } : Array.Empty<string>());
    }

    [Fact]
    public void The_tree_links_each_node_to_its_parent()
    {
        PatrolReport report = PatrolTrees.Read(Game);
        PatrolNode patrol = Assert.Single(Assert.Single(report.Trees, tree => tree.Name == "BT_FleaMan").PatrolNodes);

        Assert.False(string.IsNullOrEmpty(patrol.Parent));
    }
}
