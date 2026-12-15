using BethesdaMultitool.Core.Formats.Mpeg2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mpeg2;

/// <summary>
///     Pins the BT.601 studio-range conversion to values worked out by hand from the standard's equations.
/// </summary>
public sealed class Mpeg2ColorConverterTests
{
    /// <summary>
    ///     R = 1.164383 (Y - 16) + 1.596027 (Cr - 128), G = 1.164383 (Y - 16) - 0.391762 (Cb - 128) - 0.812968 (Cr -
    ///     128), B = 1.164383 (Y - 16) + 2.017232 (Cb - 128), rounded and clamped. The near miss, BT.709's weights,
    ///     would give the red row (255, 24, 0) and the green one (0, 216, 0).
    /// </summary>
    /// <param name="y">The luma of every pixel.</param>
    /// <param name="cb">The blue difference.</param>
    /// <param name="cr">The red difference.</param>
    /// <param name="red">The expected red.</param>
    /// <param name="green">The expected green.</param>
    /// <param name="blue">The expected blue.</param>
    [Theory]
    [InlineData(16, 128, 128, 0, 0, 0)]
    [InlineData(235, 128, 128, 255, 255, 255)]
    [InlineData(128, 128, 128, 130, 130, 130)]
    [InlineData(81, 90, 240, 254, 0, 0)]
    [InlineData(145, 54, 34, 0, 255, 1)]
    [InlineData(41, 240, 110, 0, 0, 255)]
    [InlineData(100, 100, 150, 133, 91, 41)]
    [InlineData(0, 128, 128, 0, 0, 0)]
    [InlineData(255, 128, 128, 255, 255, 255)]
    public void AFlatPictureTakesTheStandardsColor(byte y, byte cb, byte cr, byte red, byte green, byte blue)
    {
        byte[] planar = [y, y, y, y, cb, cr];
        var rgba = new byte[16];

        Mpeg2ColorConverter.ToRgba(planar, 2, 2, rgba);

        byte[] pixel = [red, green, blue, 255];
        Assert.Equal([.. pixel, .. pixel, .. pixel, .. pixel], rgba);
    }

    /// <summary>
    ///     Each chroma sample covers its own 2 x 2 block and no more; an odd size keeps a half-used sample at its edge.
    /// </summary>
    [Fact]
    public void AChromaSampleIsRepeatedOverItsBlock()
    {
        // 3 x 3 pixels of mid gray luma; the four chroma samples differ in Cr alone, so red tells which one a pixel
        // took.
        byte[] planar = [.. Enumerable.Repeat((byte)128, 9), 128, 128, 128, 128, 128, 138, 148, 158];
        var rgba = new byte[3 * 3 * 4];

        Mpeg2ColorConverter.ToRgba(planar, 3, 3, rgba);

        Assert.Equal([130, 130, 146, 130, 130, 146, 162, 162, 178],
            Enumerable.Range(0, 9).Select(pixel => (int)rgba[pixel * 4]));
        Assert.Equal(9 + (2 * 4), Mpeg2ColorConverter.PlanarBytes(3, 3));
    }

    /// <summary>A plane or a destination of another size is refused before a pixel is written.</summary>
    [Fact]
    public void AnotherSizeIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Mpeg2ColorConverter.ToRgba(new byte[5], 2, 2, new byte[16]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mpeg2ColorConverter.ToRgba(new byte[6], 2, 2, new byte[15]));
    }
}
