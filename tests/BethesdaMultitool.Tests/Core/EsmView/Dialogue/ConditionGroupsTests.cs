using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name (as in
// DialogueRecordDetailBuilderTests).
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: the code's combination rule (OR joins the next condition, groups are ANDed) and
///     its three-valued truth tables, in full.
/// </summary>
public sealed class ConditionGroupsTests
{
    private static readonly (int Start, int Count)[] ExpectedGroups = [(0, 2), (2, 3), (5, 1)];

    /// <summary>
    ///     OR flags on conditions 0, 2 and 3 give the groups [0, 1], [2, 3, 4], [5]; a trailing OR closes the last
    ///     group. Near miss: OR read as joining the previous condition ([0], [1, 2], ...).
    /// </summary>
    [Fact]
    public void Or_joins_the_next_condition()
    {
        DialogueCondition[] conditions =
        [
            new() { Type = 0x01 },
            new() { Type = 0x00 },
            new() { Type = 0x01 },
            new() { Type = 0x01 },
            new() { Type = 0x00 },
            new() { Type = 0x01 }
        ];
        Assert.Equal(ExpectedGroups, ConditionGroups.Split(conditions));
        Assert.Empty(ConditionGroups.Split([]));
    }

    /// <summary>
    ///     An OR group, every pair of the three values. Near miss: Unknown absorbing True (T or U would be U), or
    ///     False absorbing Unknown (F or U would be F).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 2, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 2)]
    [InlineData(2, 0, 0)]
    [InlineData(2, 1, 2)]
    [InlineData(2, 2, 2)]
    public void Or_group_truth_table(int left, int right, int expected)
    {
        Assert.Equal((ConditionTruth)expected, ConditionGroups.Any([(ConditionTruth)left, (ConditionTruth)right]));
    }

    /// <summary>
    ///     Groups ANDed, every pair of the three values, and no group at all (True). Near miss: Unknown absorbing
    ///     False (F and U would be U), or True absorbing Unknown (T and U would be T).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 1)]
    [InlineData(0, 2, 2)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(2, 0, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(2, 2, 2)]
    public void And_of_groups_truth_table(int left, int right, int expected)
    {
        Assert.Equal((ConditionTruth)expected, ConditionGroups.All([(ConditionTruth)left, (ConditionTruth)right]));
        Assert.Equal(ConditionTruth.True, ConditionGroups.All([]));
    }

    /// <summary>The enum's order the two tables above index (True 0, False 1, Unknown 2).</summary>
    [Fact]
    public void Truth_values_are_numbered_as_the_tables_assume()
    {
        Assert.Equal(0, (int)ConditionTruth.True);
        Assert.Equal(1, (int)ConditionTruth.False);
        Assert.Equal(2, (int)ConditionTruth.Unknown);
    }
}
