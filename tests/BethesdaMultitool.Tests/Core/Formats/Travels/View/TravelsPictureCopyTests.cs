using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The clipped column copy (TRAVELS-3D S6 7.2), by hand: a 4 x 2 picture whose pixel (u, v) is (u, v, 9, 255) but
///     (1, 0) transparent, copied into a 5 x 3 canvas of grey (200, 200, 200, 255).
/// </summary>
public sealed class TravelsPictureCopyTests
{
    private const int CanvasWidth = 5;
    private const int CanvasHeight = 3;

    /// <summary>
    ///     Destination 3, three columns, top 1, start 0: (3, 1) = (0, 0); (4, 1) stays grey (transparent); (3, 2) = (0, 1);
    ///     (4, 2) = (1, 1); every other pixel grey, (0, 2) included. Control: no clip at the canvas width writes (0, 2)
    ///     from k = 2; transparency ignored changes (4, 1).
    /// </summary>
    [Fact]
    public void Copy_ClipsAndKeepsTransparentPixels()
    {
        var canvas = Grey();
        TravelsPictureCopy.CopyColumns(canvas, CanvasWidth, CanvasHeight, Picture(), 3, 3, 1, 0, false);
        var expected = Grey();
        Set(expected, 3, 1, 0, 0);
        Set(expected, 3, 2, 0, 1);
        Set(expected, 4, 2, 1, 1);
        Assert.Equal(expected, canvas);
    }

    /// <summary>
    ///     Destination 0, four columns, top 1, start 3, mirrored: row 1 is (3, 0), (2, 0), grey, (0, 0); row 2 is (3, 1),
    ///     (2, 1), (1, 1), (0, 1). Control (mutation 26, u = start + k): (1, 1) stays grey instead of (2, 0); mutation 34
    ///     (start one off): (0, 1) grey.
    /// </summary>
    [Fact]
    public void MirroredCopy_RunsRightToLeft()
    {
        var canvas = Grey();
        TravelsPictureCopy.CopyColumns(canvas, CanvasWidth, CanvasHeight, Picture(), 0, 4, 1, 3, true);
        var expected = Grey();
        Set(expected, 0, 1, 3, 0);
        Set(expected, 1, 1, 2, 0);
        Set(expected, 3, 1, 0, 0);
        Set(expected, 0, 2, 3, 1);
        Set(expected, 1, 2, 2, 1);
        Set(expected, 2, 2, 1, 1);
        Set(expected, 3, 2, 0, 1);
        Assert.Equal(expected, canvas);
    }

    /// <summary>A start of 10 lies outside the picture: nothing is copied. Control: a copy that clamps u.</summary>
    [Fact]
    public void ASourceOutsideThePicture_CopiesNothing()
    {
        var canvas = Grey();
        TravelsPictureCopy.CopyColumns(canvas, CanvasWidth, CanvasHeight, Picture(), 0, 4, 0, 10, false);
        Assert.Equal(Grey(), canvas);
    }

    /// <summary>The 4 x 2 picture: (u, v, 9, 255), (1, 0) transparent.</summary>
    private static TravelsPicture Picture()
    {
        var rgba = new byte[4 * 2 * 4];
        for (var v = 0; v < 2; v++)
        {
            for (var u = 0; u < 4; u++)
            {
                var at = 4 * (v * 4 + u);
                rgba[at] = (byte)u;
                rgba[at + 1] = (byte)v;
                rgba[at + 2] = 9;
                rgba[at + 3] = 255;
            }
        }

        rgba[4 * 1 + 3] = 0;
        return new TravelsPicture("test.png", 4, 2, rgba);
    }

    /// <summary>A grey canvas.</summary>
    private static byte[] Grey()
    {
        var canvas = new byte[CanvasWidth * CanvasHeight * 4];
        for (var i = 0; i < canvas.Length; i += 4)
        {
            canvas[i] = 200;
            canvas[i + 1] = 200;
            canvas[i + 2] = 200;
            canvas[i + 3] = 255;
        }

        return canvas;
    }

    /// <summary>Sets canvas pixel (x, y) to the picture's pixel (u, v).</summary>
    private static void Set(byte[] canvas, int x, int y, int u, int v)
    {
        var at = 4 * (y * CanvasWidth + x);
        canvas[at] = (byte)u;
        canvas[at + 1] = (byte)v;
        canvas[at + 2] = 9;
        canvas[at + 3] = 255;
    }
}
