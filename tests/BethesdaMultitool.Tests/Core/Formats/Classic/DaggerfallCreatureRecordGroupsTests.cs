using BethesdaMultitool.Core.Formats.Classic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>The actor view's grouping of a creature archive's records: whole runs of five, then single records.</summary>
public sealed class DaggerfallCreatureRecordGroupsTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 0, 4)]
    [InlineData(5, 1, 0)]
    [InlineData(15, 3, 0)]
    [InlineData(20, 4, 0)]
    [InlineData(24, 4, 4)]
    [InlineData(25, 5, 0)]
    public void WholeRunsOfFiveThenSingles(int records, int runs, int singles)
    {
        var groups = DaggerfallCreatureRecordGroups.For(records);

        Assert.Equal(runs,
            groups.Count(static group => group.RecordCount == DaggerfallCreatureRecordGroups.ViewsPerGroup));
        Assert.Equal(singles, groups.Count(static group => group.RecordCount == 1));
        // Every record is in exactly one group, in record order.
        var covered = groups.SelectMany(static group => Enumerable.Range(group.FirstRecord, group.RecordCount));
        Assert.Equal(Enumerable.Range(0, records), covered);
    }

    [Fact]
    public void TheSeducersTailIsFourSingleRecords()
    {
        var tail = DaggerfallCreatureRecordGroups.For(24).Skip(4).ToArray();

        Assert.Equal(new DaggerfallCreatureRecordGroup(20, 1), tail[0]);
        Assert.Equal(new DaggerfallCreatureRecordGroup(23, 1), tail[^1]);
    }

    [Fact]
    public void RefusesANegativeCount() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallCreatureRecordGroups.For(-1));
}
