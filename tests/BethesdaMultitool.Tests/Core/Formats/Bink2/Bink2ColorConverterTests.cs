// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 14.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using BethesdaMultitool.Core.Formats.Bink2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>Converts small planes whose colors are worked out by hand.</summary>
public sealed class Bink2ColorConverterTests
{
    /// <summary>
    ///     A color comes out as the matrix of its range gives it, in the 16 pixels converted together and in the rest
    ///     of the row alike. Near misses: Cr and Cb exchanged, blue first, and the other matrix.
    /// </summary>
    /// <remarks>
    ///     Full range with Y 100, Cr 128 + 50 and Cb 128 - 20: red 100 + 70.1 = 170.1, green 100 - 35.707 + 6.8828 =
    ///     71.1758, blue 100 - 35.44 = 64.56. Limited range: 1.164124 x 84 = 97.7864; red + 79.7898 = 177.576, green
    ///     - 40.6739 + 7.8290 = 64.9415, blue - 40.3564 = 57.43.
    /// </remarks>
    [Theory]
    [InlineData(true, 170, 71, 65)]
    [InlineData(false, 178, 65, 57)]
    public void ToRgba_OneColor_FollowsTheMatrix(bool fullRange, int red, int green, int blue)
    {
        const int Width = 19;
        const int Height = 3;
        var luma = Enumerable.Repeat((byte)100, Width * Height).ToArray();
        var cr = Enumerable.Repeat((byte)178, 10 * 2).ToArray();
        var cb = Enumerable.Repeat((byte)108, 10 * 2).ToArray();
        var rgba = new byte[(Width * Height * 4) + 1];

        Bink2ColorConverter.ToRgba(luma, Width, cr, cb, 10, Width, Height, fullRange, rgba);

        for (var i = 0; i < Width * Height; i++)
        {
            Assert.Equal(
                (red, green, blue, 255), (rgba[4 * i], rgba[(4 * i) + 1], rgba[(4 * i) + 2], rgba[(4 * i) + 3]));
        }

        Assert.Equal(0, rgba[^1]);
    }

    /// <summary>
    ///     Each chroma sample covers two pixels in two rows, and colors beyond the range are limited. Near misses: a
    ///     chroma sample for each pixel, and values that wrap around.
    /// </summary>
    /// <remarks>
    ///     With Y 250 the Cr samples 128 and 255 give red 250 and 250 + 178.05, so 255; green 250 and 250 - 90.696 =
    ///     159.304.
    /// </remarks>
    [Fact]
    public void ToRgba_ChromaSample_CoversTwoByTwoPixels()
    {
        const int Width = 20;
        var luma = Enumerable.Repeat((byte)250, Width * 2).ToArray();
        var cr = Enumerable.Range(0, Width / 2).Select(i => (byte)(i % 2 == 0 ? 128 : 255)).ToArray();
        var cb = Enumerable.Repeat((byte)128, Width / 2).ToArray();
        var rgba = new byte[Width * 2 * 4];

        Bink2ColorConverter.ToRgba(luma, Width, cr, cb, Width / 2, Width, 2, true, rgba);

        for (var i = 0; i < Width * 2; i++)
        {
            var isRed = i % Width / 2 % 2 != 0;
            Assert.Equal(isRed ? (255, 159) : (250, 250), (rgba[4 * i], rgba[(4 * i) + 1]));
        }
    }
}
