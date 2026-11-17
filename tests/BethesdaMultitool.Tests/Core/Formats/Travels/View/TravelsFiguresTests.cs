using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     <see cref="TravelsFigures" />: the part loop the view pass and a figure drawn alone share, the crop to the opaque
///     rectangle and the cut at the game's view area.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Worked out by hand from the copy rule (<see cref="TravelsPictureCopy" />: screen
///         column <c>x + k</c> shows picture column <c>start + k</c>, or <c>start - k</c> mirrored) and the pattern of
///         <see cref="TravelsObjectTestPictures.Opaque" />: pixel (u, v) of a picture is (u, v, tag, 255). None was
///         computed by the code under test. That the view pass draws as before is guarded by the committed
///         <c>TravelsViewObjectPassTests</c>, <c>TravelsScreenWorldTests</c> and <c>TravelsScreenCommandTests</c>, which
///         run through the moved loop; a comparison of the two here would compare the loop with itself.
///     </para>
/// </remarks>
public sealed class TravelsFiguresTests
{
    private const int CanvasWidth = 20;
    private const int CanvasHeight = 10;

    private static readonly byte[] Transparent = [0, 0, 0, 0];

    /// <summary>
    ///     A picture 6 x 2 cut into 3 frames of 2 columns; frame 1 drawn at (10, 5): screen (10, 5) shows picture column
    ///     2, (11, 6) column 3 row 1; (9, 5) and (12, 5) stay transparent. Control: frame 0 (column 0 at (10, 5)).
    /// </summary>
    [Fact]
    public void DrawParts_CutsTheFrame()
    {
        var pictures = new TravelsObjectPictures([TravelsObjectTestPictures.Opaque("strip.cus", 6, 2, 40)]);
        var canvas = new byte[CanvasWidth * CanvasHeight * 4];

        TravelsFigures.DrawParts(canvas, CanvasWidth, CanvasHeight,
            [new TravelsObjectPart("strip.cus", 1, 3, 10, 5, false, false)], pictures);

        Assert.Equal(TravelsObjectTestPictures.Expected(2, 0, 40), Pixel(canvas, 10, 5));
        Assert.Equal(TravelsObjectTestPictures.Expected(3, 1, 40), Pixel(canvas, 11, 6));
        Assert.Equal(Transparent, Pixel(canvas, 9, 5));
        Assert.Equal(Transparent, Pixel(canvas, 12, 5));
    }

    /// <summary>
    ///     A picture 4 x 2, frame 0 of 1 at x 1, mirrored and offset by the picture's width: it starts at 1 + 4 = 5 and
    ///     reads columns 3, 2, 1, 0 to x 5 to 8, row 1 at y 1 (two rows, so a turn by 180 degrees would differ). Controls:
    ///     not mirrored (x 5 shows column 0); not offset (x 1 shows column 3, x 5 stays transparent).
    /// </summary>
    [Fact]
    public void DrawParts_MirrorsBesideTheWholePicture()
    {
        var pictures = new TravelsObjectPictures([TravelsObjectTestPictures.Opaque("half.cus", 4, 2, 41)]);
        var canvas = new byte[CanvasWidth * CanvasHeight * 4];

        TravelsFigures.DrawParts(canvas, CanvasWidth, CanvasHeight,
            [new TravelsObjectPart("half.cus", 0, 1, 1, 0, true, true)], pictures);

        Assert.Equal(TravelsObjectTestPictures.Expected(3, 0, 41), Pixel(canvas, 5, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 1, 41), Pixel(canvas, 8, 1));
        Assert.Equal(Transparent, Pixel(canvas, 1, 0));
        Assert.Equal(Transparent, Pixel(canvas, 9, 0));
    }

    /// <summary>
    ///     Two 1 x 1 pictures at (3, 4) and (6, 8): the figure is the rectangle x 3 to 6, y 4 to 8: Left 3, Top 4, Width
    ///     4, Height 5; its (0, 0) is the first picture, its (3, 4) the second, its (1, 1) transparent; nothing reaches
    ///     past the view area. Controls: an off-by-one crop (Width 3); a crop that keeps the canvas (Width 176).
    /// </summary>
    [Fact]
    public void Compose_CropsToTheOpaqueRectangle()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("a.cus", 1, 1, 42),
            TravelsObjectTestPictures.Opaque("b.cus", 1, 1, 43)
        ]);

        var figure = TravelsFigures.Compose(
            [new TravelsObjectPart("a.cus", 0, 1, 3, 4, false, false), new TravelsObjectPart("b.cus", 0, 1, 6, 8, false, false)],
            pictures);

        Assert.NotNull(figure);
        Assert.Equal((3, 4, 4, 5), (figure.Left, figure.Top, figure.Width, figure.Height));
        Assert.Equal(4 * 5 * 4, figure.Rgba.Length);
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 42), Pixel(figure.Rgba, figure.Width, 0, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 43), Pixel(figure.Rgba, figure.Width, 3, 4));
        Assert.Equal(Transparent, Pixel(figure.Rgba, figure.Width, 1, 1));
        Assert.False(figure.ReachesPastView);
    }

    /// <summary>
    ///     A part whose picture holds no opaque pixel gives no figure; a crop of an all-transparent canvas gives none.
    ///     Control: a figure of the whole canvas.
    /// </summary>
    [Fact]
    public void Compose_GivesNoFigureWithoutAnOpaquePixel()
    {
        var pictures = new TravelsObjectPictures([new TravelsPicture("clear.cus", 3, 2, new byte[3 * 2 * 4])]);

        Assert.Null(TravelsFigures.Compose([new TravelsObjectPart("clear.cus", 0, 1, 10, 10, false, false)], pictures));
        Assert.Null(TravelsFigures.Crop(new byte[CanvasWidth * CanvasHeight * 4], CanvasWidth, CanvasHeight));
    }

    /// <summary>
    ///     Stormhold's type 39 (family 3, parts A and C; TravelsObjectArt's tables): <c>undeadbodyf3.cus</c> 2 x 2 at
    ///     (31, 32), <c>undeadleftarm1.cus</c> 1 x 1 at (74, 76), <c>undeadrightarm1.cus</c> 6 x 1 at (-5, 41). Of the
    ///     right arm only column 5 lands, at x 0. The figure is x 0 to 74, y 32 to 76: Left 0, Top 32, Width 75, Height
    ///     45, and it reaches past the view area. Its (0, 9) is view (0, 41), the arm's (5, 0); its (31, 0) the body's
    ///     (0, 0); its (74, 44) the left arm's (0, 0). Control: a canvas without the view area's bound (Left -5, Width 80,
    ///     and (0, 9) the arm's (0, 0)).
    /// </summary>
    [Fact]
    public void Compose_CutsAPartAtTheViewArea()
    {
        var parts = TravelsObjectArt.Stormhold.NearMonster(39, -1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("undeadbodyf3.cus", 2, 2, 62),
            TravelsObjectTestPictures.Opaque("undeadleftarm1.cus", 1, 1, 63),
            TravelsObjectTestPictures.Opaque("undeadrightarm1.cus", 6, 1, 64)
        ]);

        var figure = TravelsFigures.Compose(parts, pictures);

        Assert.Equal(3, parts.Length);
        Assert.NotNull(figure);
        Assert.Equal((0, 32, 75, 45), (figure.Left, figure.Top, figure.Width, figure.Height));
        Assert.True(figure.ReachesPastView);
        Assert.Equal(TravelsObjectTestPictures.Expected(5, 0, 64), Pixel(figure.Rgba, figure.Width, 0, 9));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 62), Pixel(figure.Rgba, figure.Width, 31, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 63), Pixel(figure.Rgba, figure.Width, 74, 44));
    }

    /// <summary>The four bytes of pixel (x, y) of a canvas <see cref="CanvasWidth" /> wide.</summary>
    private static byte[] Pixel(byte[] canvas, int x, int y)
    {
        return Pixel(canvas, CanvasWidth, x, y);
    }

    /// <summary>The four bytes of pixel (x, y) of RGBA pixels of a width.</summary>
    private static byte[] Pixel(byte[] rgba, int width, int x, int y)
    {
        var at = 4 * (y * width + x);
        return rgba[at..(at + 4)];
    }
}
