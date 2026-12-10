using Slfx77.Multitool.Core.Layouts;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Layouts;

/// <summary>
///     The page a layout shows and where Previous page and Next page may go (LayoutPageCursor), on the numbers of a
///     17 page book and of documents with one page and none.
/// </summary>
public sealed class LayoutPageCursorTests
{
    /// <summary>
    ///     The first page of 17 is "Page 1 of 17" with Next only; the last is "Page 17 of 17" with Previous only.
    ///     Near miss: a Next enabled up to the page count shows a page 18 of 17; a Previous enabled on page 1 a page 0.
    /// </summary>
    [Fact]
    public void The_first_and_the_last_page_each_have_one_way_to_go()
    {
        var first = LayoutPageCursor.At(0, 17);
        var last = LayoutPageCursor.At(16, 17);

        Assert.Equal(1, first.Number);
        Assert.Equal(17, first.PageCount);
        Assert.False(first.CanGoPrevious);
        Assert.True(first.CanGoNext);
        Assert.Equal(17, last.Number);
        Assert.True(last.CanGoPrevious);
        Assert.False(last.CanGoNext);
    }

    /// <summary>
    ///     A step inside the document moves one page and keeps the page count; a step off either end is refused.
    ///     Near miss: a step that clamps instead of refusing redraws the same page on every press at an end; one that
    ///     wraps turns the last page to the first.
    /// </summary>
    [Fact]
    public void A_step_stays_inside_the_document()
    {
        var first = LayoutPageCursor.At(0, 3);

        Assert.Null(first.Step(-1));
        Assert.Equal((1, 3), Coordinates(first.Step(1)));
        Assert.Equal((2, 3), Coordinates(first.Step(1)?.Step(1)));
        Assert.Null(first.Step(1)?.Step(1)?.Step(1));
        Assert.Equal((1, 3), Coordinates(LayoutPageCursor.At(2, 3).Step(-1)));
        Assert.Null(first.Step(int.MaxValue));
    }

    /// <summary>
    ///     A requested page the document does not have lands on its nearest page: past the end on the last, before the
    ///     start on the first.
    ///     Near miss: a restore that keeps page 40 of a 17 page book asks the drawing for a page that is not there.
    /// </summary>
    [Theory]
    [InlineData(40, 17, 16)]
    [InlineData(17, 17, 16)]
    [InlineData(-3, 17, 0)]
    [InlineData(5, 17, 5)]
    public void A_requested_page_lands_inside_the_document(int requested, int pageCount, int expected)
    {
        Assert.Equal((expected, pageCount), Coordinates(LayoutPageCursor.At(requested, pageCount)));
    }

    /// <summary>
    ///     A document of one page has no Previous and no Next; one without pages has neither and stays on page zero,
    ///     and a negative page count counts as none.
    ///     Near miss: a Next enabled while the page is below the page count turns the only page to a page 2 of 1; a
    ///     cursor left on the requested page 5 of an empty document asks the drawing for a page that is not there.
    /// </summary>
    [Fact]
    public void One_page_and_no_page_have_nowhere_to_go()
    {
        var single = LayoutPageCursor.At(0, 1);
        var empty = LayoutPageCursor.At(5, 0);

        Assert.False(single.CanGoPrevious);
        Assert.False(single.CanGoNext);
        Assert.Null(single.Step(1));
        Assert.Null(single.Step(-1));
        Assert.Equal((0, 0), Coordinates(empty));
        Assert.False(empty.CanGoPrevious);
        Assert.False(empty.CanGoNext);
        Assert.Null(empty.Step(1));
        Assert.Null(empty.Step(-1));
        Assert.Equal((0, 0), Coordinates(LayoutPageCursor.At(2, -4)));
    }

    private static (int Page, int Count) Coordinates(LayoutPageCursor? cursor) =>
        (cursor!.Value.Page, cursor.Value.PageCount);
}
