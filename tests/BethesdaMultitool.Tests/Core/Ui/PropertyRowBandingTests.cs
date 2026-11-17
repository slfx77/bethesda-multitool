using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record panel's banding (PropertyRowBanding): shading alternates over the rows a reader sees in a section,
///     inner rows of an open list included, the first row under a heading unshaded.
/// </summary>
public sealed class PropertyRowBandingTests
{
    private static readonly bool[] OpenListInnerShades = [false, true, false];
    private static readonly bool[] HeadingListInnerShades = [false, true, false, true];

    /// <summary>
    ///     A row, a list of three open rows, a row: ordinals 0, 1, then inner 2, 3, 4, then 5. The rows are shaded F,
    ///     T, T; the inner rows F, T, F. Near miss: today's parity of the top-level rows alone leaves the last row
    ///     unshaded, the same shade as the open list's last inner row above it.
    /// </summary>
    [Fact]
    public void Open_list_continues_the_alternation()
    {
        var plan = PropertyRowBanding.Plan([new BandItem(true, 0), new BandItem(true, 3), new BandItem(true, 0)]);

        Assert.Equal(3, plan.Count);
        Assert.False(plan[0].OwnRowShaded);
        Assert.True(plan[1].OwnRowShaded);
        Assert.True(plan[2].OwnRowShaded);
        Assert.Equal(1, plan[0].FirstInnerOrdinal);
        Assert.Equal(2, plan[1].FirstInnerOrdinal);
        Assert.Equal(6, plan[2].FirstInnerOrdinal);
        Assert.Equal(OpenListInnerShades, Enumerable.Range(0, 3)
            .Select(k => PropertyRowBanding.IsShaded(plan[1].FirstInnerOrdinal + k)));
    }

    /// <summary>
    ///     A folded list takes no rows: three rows alternate F, T, F. Near miss: counting a folded list's three hidden
    ///     rows would shade the third row.
    /// </summary>
    [Fact]
    public void Folded_list_takes_no_rows()
    {
        var plan = PropertyRowBanding.Plan([new BandItem(true, 0), new BandItem(true, 0), new BandItem(true, 0)]);

        Assert.False(plan[0].OwnRowShaded);
        Assert.True(plan[1].OwnRowShaded);
        Assert.False(plan[2].OwnRowShaded);
    }

    /// <summary>
    ///     A heading's list has no row of its own: its first item is the section's first row, unshaded, and the row
    ///     after its four items is unshaded again (ordinal 4).
    /// </summary>
    [Fact]
    public void Heading_list_starts_unshaded()
    {
        var plan = PropertyRowBanding.Plan([new BandItem(false, 4), new BandItem(true, 0)]);

        Assert.False(plan[0].OwnRowShaded);
        Assert.Equal(0, plan[0].FirstInnerOrdinal);
        Assert.Equal(HeadingListInnerShades, Enumerable.Range(0, 4)
            .Select(k => PropertyRowBanding.IsShaded(plan[0].FirstInnerOrdinal + k)));
        Assert.False(plan[1].OwnRowShaded);
    }

    /// <summary>
    ///     A list over the panel's 1,000-row cap shows 1,000 items and a footer row, 1,001 inner rows: the footer
    ///     (inner ordinal 1,001) is shaded and the next row (1,002) is not. Near miss: the footer left out of the count
    ///     (1,000 inner rows) puts the next row at 1,001, shaded, beside an unshaded footer: two neighbors alike.
    /// </summary>
    [Fact]
    public void Footer_row_takes_its_place_in_the_alternation()
    {
        var plan = PropertyRowBanding.Plan([new BandItem(true, 1001), new BandItem(true, 0)]);

        Assert.Equal(1, plan[0].FirstInnerOrdinal);
        Assert.False(PropertyRowBanding.IsShaded(plan[0].FirstInnerOrdinal + 999));
        Assert.True(PropertyRowBanding.IsShaded(plan[0].FirstInnerOrdinal + 1000));
        Assert.False(plan[1].OwnRowShaded);
    }

    /// <summary>A negative count of inner rows is refused.</summary>
    [Fact]
    public void Negative_count_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PropertyRowBanding.Plan([new BandItem(true, -1)]));
    }
}
