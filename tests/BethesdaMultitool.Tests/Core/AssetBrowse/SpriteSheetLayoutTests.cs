using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the sprite-sheet grid: equal cells sized to the widest and tallest frame, the column count chosen for
///     the viewport by the largest whole magnification, the fill-the-width fallback, the gutter arithmetic and the
///     pixel ceiling. Every expected layout below was worked out by hand from the rules, not read back from the code.
/// </summary>
public sealed class SpriteSheetLayoutTests
{
    /// <summary>Eight 16x16 frames, the shape of one Fallout FRM direction; reused by the viewport cases.</summary>
    private static readonly (int Width, int Height)[] EightSquares = Enumerable.Repeat((16, 16), 8).ToArray();

    /// <summary>One frame is one cell of its own size, magnified by the whole factor the viewport allows.</summary>
    [Fact]
    public void ForViewport_OneFrameIsOneCellOfItsOwnSize()
    {
        var layout = SpriteSheetLayout.ForViewport([(24, 16)], 100, 100, 1)!;

        Assert.Equal(new SpriteSheetLayout(1, 24, 16, 1, 1, 1, 4), layout);
        Assert.Equal(24, layout.Width);
        Assert.Equal(16, layout.Height);
    }

    /// <summary>The cell is the widest width by the tallest height, which here is neither frame's own size.</summary>
    [Fact]
    public void ForViewport_TheCellIsTheWidestWidthByTheTallestHeight()
    {
        var layout = SpriteSheetLayout.ForViewport([(10, 40), (30, 20)], 0, 0, 0)!;

        Assert.Equal(30, layout.CellWidth);
        Assert.Equal(40, layout.CellHeight);
    }

    /// <summary>
    ///     A wide pane: one row of eight fits at 3x, two rows of four at 6x (64x32 in 400x200), three rows at 4x,
    ///     four rows at 3x, one column at 1x. Two rows of four win.
    /// </summary>
    [Fact]
    public void ForViewport_AWidePaneTakesTheLargestWholeMagnification()
    {
        var layout = SpriteSheetLayout.ForViewport(EightSquares, 400, 200, 0)!;

        Assert.Equal(4, layout.Columns);
        Assert.Equal(2, layout.Rows);
        Assert.Equal(6, layout.WholeScale);
    }

    /// <summary>
    ///     A tall pane: two columns (32x64) and one column (16x128) both fit at exactly 3.125x in 100x400; the tie
    ///     goes to fewer rows, so two columns.
    /// </summary>
    [Fact]
    public void ForViewport_ATallPaneTakesFewerColumnsAndBreaksTiesTowardFewerRows()
    {
        var layout = SpriteSheetLayout.ForViewport(EightSquares, 100, 400, 0)!;

        Assert.Equal(2, layout.Columns);
        Assert.Equal(4, layout.Rows);
        Assert.Equal(3, layout.WholeScale);
    }

    /// <summary>
    ///     The grid follows the pane width: at 64x64 every arrangement that fits does so at 1x and three columns
    ///     fit best (4/3); widened to 256x64 one row of eight fits at 2x, tying two rows of four, and fewer rows win.
    /// </summary>
    [Fact]
    public void ForViewport_FlowsAgainWhenThePaneWidens()
    {
        var narrow = SpriteSheetLayout.ForViewport(EightSquares, 64, 64, 0)!;
        var wide = SpriteSheetLayout.ForViewport(EightSquares, 256, 64, 0)!;

        Assert.Equal((3, 1), (narrow.Columns, narrow.WholeScale));
        Assert.Equal((8, 2), (wide.Columns, wide.WholeScale));
    }

    /// <summary>
    ///     A hundred 64x64 frames cannot fit a 300x200 pane at 1:1 in any arrangement (409,600 pixels against
    ///     60,000), so the columns fill the width at 1:1 (four) and the rows run below.
    /// </summary>
    [Fact]
    public void ForViewport_FillsTheWidthAtOneToOneWhenNothingFits()
    {
        var frames = Enumerable.Repeat((64, 64), 100).ToArray();

        var layout = SpriteSheetLayout.ForViewport(frames, 300, 200, 0)!;

        Assert.Equal(new SpriteSheetLayout(100, 64, 64, 4, 25, 0, 0), layout);
    }

    /// <summary>
    ///     The gutter counts: four 10x10 frames with a 2-pixel gutter make a 22x22 sheet that fits 22x22 exactly;
    ///     one pixel narrower, two columns plus their gutter no longer fit and the fallback takes one column.
    /// </summary>
    [Fact]
    public void ForViewport_CountsTheGutterBetweenCellsButNotAroundThem()
    {
        var frames = Enumerable.Repeat((10, 10), 4).ToArray();

        var exact = SpriteSheetLayout.ForViewport(frames, 22, 22, 2)!;
        var narrower = SpriteSheetLayout.ForViewport(frames, 21, 22, 2)!;

        Assert.Equal((2, 2, 22, 22, 1), (exact.Columns, exact.Rows, exact.Width, exact.Height, exact.WholeScale));
        Assert.Equal((1, 4, 0), (narrower.Columns, narrower.Rows, narrower.WholeScale));
        Assert.Equal(46, narrower.Height);
    }

    /// <summary>Before the pane is measured (zero, negative or not a number) the grid is near-square: ten frames, four columns.</summary>
    [Theory]
    [InlineData(0d, 0d)]
    [InlineData(-1d, 300d)]
    [InlineData(double.NaN, 300d)]
    [InlineData(300d, double.PositiveInfinity)]
    public void ForViewport_AnUnmeasuredPaneGetsANearSquareGrid(double width, double height)
    {
        var frames = Enumerable.Repeat((8, 8), 10).ToArray();

        var layout = SpriteSheetLayout.ForViewport(frames, width, height, 1)!;

        Assert.Equal((4, 3, 0), (layout.Columns, layout.Rows, layout.WholeScale));
    }

    /// <summary>
    ///     Two 4096x4096 frames make an 8192x4096 sheet of 33,554,432 pixels: declined under the default ceiling
    ///     (one frame's 16,777,216), admitted when the ceiling is exactly that size.
    /// </summary>
    [Fact]
    public void ForViewport_DeclinesASheetAboveThePixelCeiling()
    {
        (int, int)[] frames = [(4096, 4096), (4096, 4096)];

        Assert.Null(SpriteSheetLayout.ForViewport(frames, 0, 0, 0));
        var admitted = SpriteSheetLayout.ForViewport(frames, 0, 0, 0, 33_554_432);
        Assert.NotNull(admitted);
        Assert.Equal((8192, 4096), (admitted.Width, admitted.Height));
        Assert.Equal(16_777_216L, SpriteSheetLayout.MaximumPixels);
    }

    /// <summary>No frames, a frame with no area, a negative gutter or a non-positive ceiling is refused.</summary>
    [Fact]
    public void ForViewport_RefusesDegenerateInput()
    {
        Assert.Throws<ArgumentException>(() => SpriteSheetLayout.ForViewport([], 100, 100, 0));
        Assert.Throws<ArgumentException>(() => SpriteSheetLayout.ForViewport([(0, 5)], 100, 100, 0));
        Assert.Throws<ArgumentException>(() => SpriteSheetLayout.ForViewport([(5, -1)], 100, 100, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpriteSheetLayout.ForViewport([(5, 5)], 100, 100, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpriteSheetLayout.ForViewport([(5, 5)], 100, 100, 0, 0));
        Assert.Throws<ArgumentNullException>(() => SpriteSheetLayout.ForViewport(null!, 100, 100, 0));
    }

    /// <summary>Cells fill rows left to right with the gutter between them; a smaller frame is centered, rounding up and left.</summary>
    [Fact]
    public void FrameOrigin_CentersEachFrameInItsReadingOrderCell()
    {
        var layout = new SpriteSheetLayout(3, 5, 4, 2, 2, 1, 0);

        Assert.Equal((11, 9), (layout.Width, layout.Height));
        Assert.Equal((0, 0), layout.CellOrigin(0));
        Assert.Equal((6, 0), layout.CellOrigin(1));
        Assert.Equal((0, 5), layout.CellOrigin(2));
        Assert.Equal((7, 0), layout.FrameOrigin(1, 2, 3));
        Assert.Equal((0, 5), layout.FrameOrigin(2, 5, 4));
    }

    /// <summary>An index outside the frames, or a frame larger than the cell, has no origin.</summary>
    [Fact]
    public void FrameOrigin_RefusesUnknownFramesAndFramesLargerThanTheCell()
    {
        var layout = new SpriteSheetLayout(3, 5, 4, 2, 2, 1, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => layout.CellOrigin(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.CellOrigin(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.FrameOrigin(0, 6, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.FrameOrigin(0, 5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.FrameOrigin(0, 0, 4));
    }
}
