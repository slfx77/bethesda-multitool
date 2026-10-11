using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>
///     The per-pixel luma difference of two same-sized RGBA8 images, in exact integer arithmetic (the classic capture
///     parity gate, plan slice B15).
/// </summary>
/// <remarks>
///     <para>
///         A pixel's luma numerator is 2,126 R + 7,152 G + 722 B: the Rec. 709 weights scaled to sum to
///         <see cref="Scale" />, applied to the stored sRGB bytes as a capture holds them (luma, not linear luminance). One
///         unit of the 0..255 luma scale is therefore <see cref="Scale" /> numerator units, and every statistic below is
///         exact: the sum and the percentile are integers, and the mean is one correctly rounded division.
///     </para>
///     <para>
///         The 99th percentile is the nearest rank (the smallest delta that at least 99% of the pixels do not exceed),
///         read from a histogram with one bin per numerator value. A pixel counts above the threshold only when its delta
///         is strictly greater. Alpha takes no part in luma; a pixel whose alpha differs is counted on its own.
///     </para>
/// </remarks>
internal static class LuminanceDelta
{
    /// <summary>Numerator units per unit of the 0..255 luma scale: the three weights sum to it.</summary>
    internal const int Scale = 10_000;

    /// <summary>The red weight (Rec. 709, 0.2126).</summary>
    internal const int RedWeight = 2_126;

    /// <summary>The green weight (Rec. 709, 0.7152).</summary>
    internal const int GreenWeight = 7_152;

    /// <summary>The blue weight (Rec. 709, 0.0722).</summary>
    internal const int BlueWeight = 722;

    /// <summary>The largest luma numerator (white), and so the largest delta.</summary>
    internal const int MaximumNumerator = 255 * Scale;

    private const int BytesPerPixel = 4;

    /// <summary>The luma numerator of one pixel.</summary>
    /// <param name="red">The stored red byte.</param>
    /// <param name="green">The stored green byte.</param>
    /// <param name="blue">The stored blue byte.</param>
    /// <returns>2,126 R + 7,152 G + 722 B, from 0 to <see cref="MaximumNumerator" />.</returns>
    internal static int Numerator(byte red, byte green, byte blue)
    {
        return RedWeight * red + GreenWeight * green + BlueWeight * blue;
    }

    /// <summary>Scores one image against another of the same size, pixel by pixel.</summary>
    /// <param name="width">The width both images share, in pixels.</param>
    /// <param name="height">The height both images share, in pixels.</param>
    /// <param name="expected">The first image, RGBA8 row-major from the top-left corner.</param>
    /// <param name="actual">The second image, in the same layout.</param>
    /// <param name="thresholdNumerator">The delta, in numerator units, above which a pixel is counted.</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size or the threshold is out of range.</exception>
    /// <exception cref="ArgumentException">A buffer does not hold exactly width x height RGBA8 pixels.</exception>
    internal static LuminanceDeltaStatistics Compare(int width, int height, ReadOnlySpan<byte> expected,
        ReadOnlySpan<byte> actual, int thresholdNumerator)
    {
        Validate(width, height, expected.Length, nameof(expected), thresholdNumerator);
        Validate(width, height, actual.Length, nameof(actual), thresholdNumerator);
        return Score(width, height, expected, actual, false, thresholdNumerator);
    }

    /// <summary>
    ///     Scores an image against its own horizontal mirror: pixel (x, y) against pixel (width - 1 - x, y). This is the
    ///     chirality control: a capture drawn mirror-imaged scores exactly this against the accepted one.
    /// </summary>
    /// <param name="width">The image width, in pixels.</param>
    /// <param name="height">The image height, in pixels.</param>
    /// <param name="image">The image, RGBA8 row-major from the top-left corner.</param>
    /// <param name="thresholdNumerator">The delta, in numerator units, above which a pixel is counted.</param>
    /// <returns>The statistics; every mirrored pair is counted from both of its pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size or the threshold is out of range.</exception>
    /// <exception cref="ArgumentException">The buffer does not hold exactly width x height RGBA8 pixels.</exception>
    internal static LuminanceDeltaStatistics CompareWithMirror(int width, int height, ReadOnlySpan<byte> image,
        int thresholdNumerator)
    {
        Validate(width, height, image.Length, nameof(image), thresholdNumerator);
        return Score(width, height, image, image, true, thresholdNumerator);
    }

    /// <summary>The nearest-rank 99th percentile of a delta histogram.</summary>
    /// <param name="histogram">One count per numerator value.</param>
    /// <param name="pixels">The number of deltas counted, at least one.</param>
    /// <returns>The smallest numerator whose cumulative count reaches ceil(0.99 x pixels).</returns>
    private static int Percentile99(int[] histogram, int pixels)
    {
        var rank = (99L * pixels + 99) / 100;
        long seen = 0;
        for (var value = 0; value < histogram.Length; value++)
        {
            seen += histogram[value];
            if (seen >= rank) return value;
        }

        return histogram.Length - 1;
    }

    /// <summary>The shared scoring loop.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="left">The image whose pixel (x, y) is scored.</param>
    /// <param name="right">The image it is scored against.</param>
    /// <param name="mirror">Whether pixel (x, y) is scored against (width - 1 - x, y) of the right image.</param>
    /// <param name="thresholdNumerator">The counting threshold.</param>
    /// <returns>The statistics.</returns>
    private static LuminanceDeltaStatistics Score(int width, int height, ReadOnlySpan<byte> left,
        ReadOnlySpan<byte> right, bool mirror, int thresholdNumerator)
    {
        var histogram = new int[MaximumNumerator + 1];
        long sum = 0;
        var maximum = 0;
        var above = 0;
        var differing = 0;
        var alphaDiffering = 0;
        var firstX = -1;
        var firstY = -1;
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                var a = (row + x) * BytesPerPixel;
                var b = (row + (mirror ? width - 1 - x : x)) * BytesPerPixel;
                var delta = Math.Abs(Numerator(left[a], left[a + 1], left[a + 2]) -
                                     Numerator(right[b], right[b + 1], right[b + 2]));
                histogram[delta]++;
                sum += delta;
                maximum = Math.Max(maximum, delta);
                if (delta > thresholdNumerator) above++;
                var alphaDiffers = left[a + 3] != right[b + 3];
                if (alphaDiffers) alphaDiffering++;
                if (!alphaDiffers && left[a] == right[b] && left[a + 1] == right[b + 1] && left[a + 2] == right[b + 2])
                    continue;
                if (differing == 0)
                {
                    firstX = x;
                    firstY = y;
                }

                differing++;
            }
        }

        return new LuminanceDeltaStatistics
        {
            Width = width,
            Height = height,
            DifferingPixels = differing,
            AlphaDifferingPixels = alphaDiffering,
            SumNumerator = sum,
            P99Numerator = Percentile99(histogram, width * height),
            MaximumDeltaNumerator = maximum,
            ThresholdNumerator = thresholdNumerator,
            PixelsAboveThreshold = above,
            FirstX = firstX,
            FirstY = firstY
        };
    }

    /// <summary>Validates a size, a buffer and a threshold.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="length">The buffer's length.</param>
    /// <param name="name">The buffer's parameter name, for the message.</param>
    /// <param name="thresholdNumerator">The threshold.</param>
    private static void Validate(int width, int height, int length, string name, int thresholdNumerator)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(thresholdNumerator);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(thresholdNumerator, MaximumNumerator);
        if ((long)width * height * BytesPerPixel != length)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds {length} bytes, not the {(long)width * height * BytesPerPixel} of a {width}x{height} RGBA8 image."),
                name);
    }
}

/// <summary>The luma deltas of one image against another (or against its own mirror), in exact numerator units.</summary>
internal sealed class LuminanceDeltaStatistics
{
    /// <summary>The image width, in pixels.</summary>
    internal int Width { get; init; }

    /// <summary>The image height, in pixels.</summary>
    internal int Height { get; init; }

    /// <summary>The number of pixels scored.</summary>
    internal int Pixels => Width * Height;

    /// <summary>The pixels whose four bytes are not all equal.</summary>
    internal int DifferingPixels { get; init; }

    /// <summary>The pixels whose alpha byte differs.</summary>
    internal int AlphaDifferingPixels { get; init; }

    /// <summary>The sum of every pixel's delta, in numerator units.</summary>
    internal long SumNumerator { get; init; }

    /// <summary>The nearest-rank 99th percentile delta, in numerator units.</summary>
    internal int P99Numerator { get; init; }

    /// <summary>The largest delta, in numerator units.</summary>
    internal int MaximumDeltaNumerator { get; init; }

    /// <summary>The counting threshold the pixels above it were counted against, in numerator units.</summary>
    internal int ThresholdNumerator { get; init; }

    /// <summary>The pixels whose delta is strictly greater than the threshold.</summary>
    internal int PixelsAboveThreshold { get; init; }

    /// <summary>The column of the first differing pixel in row-major order, or -1 when none differs.</summary>
    internal int FirstX { get; init; } = -1;

    /// <summary>The row of the first differing pixel, or -1 when none differs.</summary>
    internal int FirstY { get; init; } = -1;

    /// <summary>The mean delta on the 0..255 luma scale (one correctly rounded division of exact integers).</summary>
    internal double Mean => SumNumerator / ((double)Pixels * LuminanceDelta.Scale);

    /// <summary>The 99th percentile delta on the 0..255 luma scale.</summary>
    internal double P99 => P99Numerator / (double)LuminanceDelta.Scale;

    /// <summary>The largest delta on the 0..255 luma scale.</summary>
    internal double Maximum => MaximumDeltaNumerator / (double)LuminanceDelta.Scale;

    /// <summary>The counting threshold on the 0..255 luma scale.</summary>
    internal double Threshold => ThresholdNumerator / (double)LuminanceDelta.Scale;

    /// <summary>Whether every byte of the two images is equal.</summary>
    internal bool Identical => DifferingPixels == 0;
}
