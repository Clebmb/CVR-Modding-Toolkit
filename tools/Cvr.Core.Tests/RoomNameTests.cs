using Cvr.Core.Content;
using Cvr.Core.Model;
using Xunit;

namespace Cvr.Core.Tests;

public class RoomNameTests
{
    private static readonly AreaRegistry Registry = TestData.Areas();

    [Theory]
    [InlineData("STR_000", "STR", 0)]
    [InlineData("DAC_027", "DAC", 27)]
    [InlineData("MET_999", "MET", 999)]
    [InlineData("Transition.5", "Transition", 5)]
    [InlineData("Transition.12", "Transition", 12)]
    public void Names_that_follow_the_grammar_parse(string text, string area, int index)
    {
        Assert.True(RoomName.TryParse(text, Registry, out RoomName? name, out string? problem), problem);
        Assert.NotNull(name);
        Assert.Equal(area, name!.Area);
        Assert.Equal(index, name.Index);
        Assert.Equal(text, name.Text);
    }

    [Fact]
    public void The_bare_transition_room_parses()
    {
        Assert.True(RoomName.TryParse("Transition", Registry, out RoomName? name, out _));

        Assert.Equal(RoomNameKind.BareTransition, name!.Kind);
        Assert.Equal(0, name.Index);
        Assert.Equal("Transition", name.Text);
    }

    [Fact]
    public void Every_area_code_in_the_builder_data_is_accepted()
    {
        Assert.Equal(14, Registry.Areas.Count);

        foreach (AreaDefinition area in Registry.Areas)
        {
            string text = $"{area.Code}_007";

            Assert.True(RoomName.TryParse(text, Registry, out RoomName? name, out string? problem), $"{text}: {problem}");
            Assert.Equal(area.Code, name!.Area);
            Assert.Equal(7, name.Index);
            Assert.Equal(text, name.Text);
        }
    }

    [Theory]
    [InlineData("dac_000", "three capital letters")]
    [InlineData("ABC_000", "not in the area list")]
    [InlineData("DAC_1", "must be 3 digits")]
    [InlineData("DAC_0000", "must be 3 digits")]
    [InlineData("DAC_00X", "must be 3 digits")]
    [InlineData("DAC", "<AREA>_<index>")]
    [InlineData("", "empty")]
    [InlineData("transition.1", "<AREA>_<index>")]
    [InlineData("Transition.0", "bare name")]
    [InlineData("Transition.01", "leading zero")]
    [InlineData("Transition.x", "one to three digits")]
    public void Names_that_break_the_grammar_are_rejected_with_a_reason(string text, string expected)
    {
        Assert.False(RoomName.TryParse(text, Registry, out RoomName? name, out string? problem));

        Assert.Null(name);
        Assert.NotNull(problem);
        Assert.Contains(expected, problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_next_index_of_the_shipped_pool_is_the_first_free_number()
    {
        RoomPool pool = TestData.Pool(Registry);

        Assert.Equal(1, pool.NextIndex("STR"));
        Assert.Equal(27, pool.NextIndex("DAC"));
        Assert.Equal(32, pool.NextIndex("UMZ"));
        Assert.Equal(49, pool.NextIndex("MET"));
        Assert.Equal(3, pool.NextIndex("END"));
        Assert.Equal(7, pool.NextIndex("Transition"));
        Assert.Equal(0, pool.NextIndex("GDN"));
    }

    [Fact]
    public void A_gap_in_the_numbering_is_used_before_a_new_number()
    {
        RoomPool pool = RoomPool.Create(BaseMapJson(("DAC_000", 0, 0), ("DAC_002", 2, 0), ("DAC_003", 3, 0)), Registry);

        Assert.Equal(1, pool.NextIndex("DAC"));
    }

    private static string BaseMapJson(params (string Name, int X, int Z)[] rooms)
    {
        IEnumerable<string> entries = rooms.Select(room => $$"""
            {"Name":"{{room.Name}}","RoomOffsetX":{{room.X}},"RoomOffsetZ":{{room.Z}},"RoomWidth":1,"RoomHeight":1,"RoomType":"Normal","DoorList":[],"MusicId":"None","TimeLimit":0,"IsSaveRoom":false,"NoGimmicks":false,"IsEndgame":false}
            """);

        return "[" + string.Join(",", entries) + "]";
    }
}
