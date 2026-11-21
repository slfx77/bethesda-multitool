using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The one banding rule of the Records and Dialogue tabs' content lists (RowBandPlan, QUEST-DIALOGUE-UI R2-3): the
///     conversation by the response number, an opened row's inner lines inside it from its own shade, so the list
///     never blinks while the arrow keys open row after row; the other lists by visible line, a section header and a
///     code surface no line.
/// </summary>
public sealed class RowBandPlanTests
{
    private static readonly bool[] FirstSixRows = [false, true, false, true, false, true];
    private static readonly bool[] UnshadedRowInner = [true, false, true];
    private static readonly bool[] ShadedRowInner = [false, true];
    private static readonly bool[] FilteredShades = [false, true, false];
    private static readonly bool[] StoredPlaceShades = [true, false, false];
    private static readonly bool[] SurfaceSkipped = [false, false, true, false];
    private static readonly bool[] TwoSections = [false, false, true, false, false, false, false, true];
    private static readonly BandLineKind[] SurfaceRows =
        [BandLineKind.Line, BandLineKind.Surface, BandLineKind.Line, BandLineKind.Line];
    private static readonly BandLineKind[] SectionRows =
    [
        BandLineKind.Header, BandLineKind.Line, BandLineKind.Line, BandLineKind.Line, BandLineKind.SameLine,
        BandLineKind.Header, BandLineKind.Line, BandLineKind.Line
    ];
    private static readonly int[] InnerCounts = [3, 2];
    private static readonly int[] ShownNumbers = [1, 2, 3];
    private static readonly int[] StoredPlaces = [2, 5, 9];

    /// <summary>
    ///     Opening row 3, with an odd and with an even number of inner lines, changes no shade of rows 4 and up: each
    ///     row's shade is its number's. Near miss: a visible-line plan fed the same rows flips rows 4, 5 and 6 when row
    ///     3 opens with three inner lines (the blink of M2).
    /// </summary>
    [Fact]
    public void Opening_row_three_changes_no_shade_of_rows_four_and_up()
    {
        foreach (var inner in InnerCounts)
        {
            var shades = Enumerable.Range(1, 6)
                .Select(number => RowBandPlan.ByNumber(number, number == 3 ? inner : 0).Row).ToArray();
            Assert.Equal(FirstSixRows, shades);
        }

        var closed = RowBandPlan.ByVisibleLine(Enumerable.Repeat(BandLineKind.Line, 6).ToArray());
        var opened = RowBandPlan.ByVisibleLine(Enumerable.Repeat(BandLineKind.Line, 9).ToArray());
        Assert.Equal(FirstSixRows, closed);
        Assert.NotEqual(closed[3..], new[] { opened[6], opened[7], opened[8] });
    }

    /// <summary>
    ///     An opened row's inner lines alternate inside it from its own shade: an unshaded row's (row 3) first inner
    ///     line is shaded; a shaded row's (row 4) first inner line is not. Near miss: inner lines starting unshaded in
    ///     row 3 would sit, unshaded, under its unshaded line.
    /// </summary>
    [Fact]
    public void Inner_lines_alternate_from_the_rows_own_shade()
    {
        var three = RowBandPlan.ByNumber(3, 3);
        var four = RowBandPlan.ByNumber(4, 2);

        Assert.False(three.Row);
        Assert.Equal(UnshadedRowInner, three.Inner);
        Assert.True(four.Row);
        Assert.Equal(ShadedRowInner, four.Inner);
    }

    /// <summary>
    ///     A filtered list (browse by speaker) numbers its shown rows 1, 2, 3, so they alternate from unshaded. Near
    ///     miss: shading by the rows' places in the whole topic (2, 5, 9) leaves two neighbors alike.
    /// </summary>
    [Fact]
    public void A_filtered_list_alternates_by_its_shown_numbers()
    {
        Assert.Equal(FilteredShades, ShownNumbers.Select(number => RowBandPlan.ByNumber(number, 0).Row));
        Assert.Equal(StoredPlaceShades, StoredPlaces.Select(number => RowBandPlan.ByNumber(number, 0).Row));
    }

    /// <summary>An empty list has no band; a row without inner lines has none either.</summary>
    [Fact]
    public void An_empty_list_has_no_band()
    {
        Assert.Empty(RowBandPlan.ByVisibleLine([]));
        Assert.Empty(RowBandPlan.ByNumber(1, 0).Inner);
        Assert.Throws<ArgumentOutOfRangeException>(() => RowBandPlan.ByNumber(1, -1));
    }

    /// <summary>
    ///     A code surface is no line: the line after it takes the next shade (F, -, T, F). Near miss: counting the
    ///     surface would shade it and give the next line the shade of the line before the surface.
    /// </summary>
    [Fact]
    public void A_code_surface_is_not_a_line()
    {
        Assert.Equal(SurfaceSkipped, RowBandPlan.ByVisibleLine(SurfaceRows));
    }

    /// <summary>
    ///     A header is never shaded and starts its section again: the Quest view's Stages (three stages, the third with
    ///     a second log entry that keeps its stage's shade) and Objectives (its first line unshaded, the next shaded).
    /// </summary>
    [Fact]
    public void A_header_starts_its_section_unshaded_and_a_row_of_the_same_line_keeps_its_shade()
    {
        Assert.Equal(TwoSections, RowBandPlan.ByVisibleLine(SectionRows));
    }
}
