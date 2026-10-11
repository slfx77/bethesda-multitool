using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Pins the classic capture parity gate's arithmetic (<see cref="LuminanceDelta" />) to hand-computed values: the
///     Rec. 709 luma weights scaled to 10,000, a one-pixel change scored exactly, the nearest-rank 99th percentile, the
///     strict threshold, alpha counted apart, and the horizontal-mirror control.
/// </summary>
public sealed class LuminanceDeltaTests
{
    /// <summary>The gate's counting threshold: 8 of 255.</summary>
    private const int Threshold = 80_000;

    [Fact]
    public void LumaWeightsAreRec709ScaledToTenThousand()
    {
        Assert.Equal(10_000, LuminanceDelta.RedWeight + LuminanceDelta.GreenWeight + LuminanceDelta.BlueWeight);
        Assert.Equal(2_550_000, LuminanceDelta.Numerator(255, 255, 255));
        Assert.Equal(LuminanceDelta.MaximumNumerator, LuminanceDelta.Numerator(255, 255, 255));
        Assert.Equal(542_130, LuminanceDelta.Numerator(255, 0, 0));
        Assert.Equal(1_823_760, LuminanceDelta.Numerator(0, 255, 0));
        Assert.Equal(184_110, LuminanceDelta.Numerator(0, 0, 255));
        Assert.Equal(0, LuminanceDelta.Numerator(0, 0, 0));
    }

    [Fact]
    public void IdenticalImagesScoreZero()
    {
        var image = ClassicCaptureTestData.Gradient(8, 4);

        var statistics = LuminanceDelta.Compare(8, 4, image, (byte[])image.Clone(), Threshold);

        Assert.True(statistics.Identical);
        Assert.Equal(32, statistics.Pixels);
        Assert.Equal(0, statistics.DifferingPixels);
        Assert.Equal(0L, statistics.SumNumerator);
        Assert.Equal(0, statistics.P99Numerator);
        Assert.Equal(0, statistics.MaximumDeltaNumerator);
        Assert.Equal(0, statistics.PixelsAboveThreshold);
        Assert.Equal(-1, statistics.FirstX);
        Assert.Equal(-1, statistics.FirstY);
        Assert.Equal(0d, statistics.Mean);
    }

    /// <summary>
    ///     One pixel of a 10 x 10 black image becomes (10, 20, 30): its delta is 2,126 x 10 + 7,152 x 20 + 722 x 30 =
    ///     185,960 numerator units (18.596 of 255), the mean is that over 100 pixels, the nearest-rank 99th percentile is
    ///     the 99th of 100 sorted deltas (still 0), and it is the one pixel above 8.
    /// </summary>
    [Fact]
    public void OnePixelChangeScoresExactly()
    {
        var black = Black(10, 10);
        var changed = ClassicCaptureTestData.WithPixel(black, 10, 3, 4, (10, 20, 30, 255));

        var statistics = LuminanceDelta.Compare(10, 10, black, changed, Threshold);

        Assert.False(statistics.Identical);
        Assert.Equal(100, statistics.Pixels);
        Assert.Equal(1, statistics.DifferingPixels);
        Assert.Equal(0, statistics.AlphaDifferingPixels);
        Assert.Equal(185_960L, statistics.SumNumerator);
        Assert.Equal(0.18596, statistics.Mean);
        Assert.Equal(0, statistics.P99Numerator);
        Assert.Equal(0d, statistics.P99);
        Assert.Equal(185_960, statistics.MaximumDeltaNumerator);
        Assert.Equal(18.596, statistics.Maximum);
        Assert.Equal(1, statistics.PixelsAboveThreshold);
        Assert.Equal(3, statistics.FirstX);
        Assert.Equal(4, statistics.FirstY);
    }

    /// <summary>
    ///     200 pixels: the nearest rank is ceil(0.99 x 200) = 198. Two changed pixels leave 198 zeros (p99 0); three
    ///     changed pixels (green +1, +2, +3) leave 197 zeros, so the 198th smallest delta is the smallest change, 7,152.
    /// </summary>
    [Fact]
    public void P99IsTheNearestRank()
    {
        var black = Black(20, 10);
        var two = ClassicCaptureTestData.WithPixel(black, 20, 0, 0, (0, 1, 0, 255));
        two = ClassicCaptureTestData.WithPixel(two, 20, 1, 0, (0, 2, 0, 255));
        var three = ClassicCaptureTestData.WithPixel(two, 20, 2, 0, (0, 3, 0, 255));

        Assert.Equal(0, LuminanceDelta.Compare(20, 10, black, two, Threshold).P99Numerator);
        var statistics = LuminanceDelta.Compare(20, 10, black, three, Threshold);
        Assert.Equal(7_152, statistics.P99Numerator);
        Assert.Equal(0.7152, statistics.P99);
        Assert.Equal(21_456, statistics.MaximumDeltaNumerator);
        Assert.Equal(42_912L, statistics.SumNumerator);
    }

    [Fact]
    public void AboveThresholdIsStrictlyGreater()
    {
        var black = Black(1, 1);
        var changed = ClassicCaptureTestData.WithPixel(black, 1, 0, 0, (10, 20, 30, 255));

        Assert.Equal(0, LuminanceDelta.Compare(1, 1, black, changed, 185_960).PixelsAboveThreshold);
        Assert.Equal(1, LuminanceDelta.Compare(1, 1, black, changed, 185_959).PixelsAboveThreshold);
    }

    [Fact]
    public void AlphaIsCountedApartFromLuma()
    {
        var black = Black(2, 2);
        var transparent = ClassicCaptureTestData.WithPixel(black, 2, 1, 0, (0, 0, 0, 0));

        var statistics = LuminanceDelta.Compare(2, 2, black, transparent, Threshold);

        Assert.Equal(1, statistics.DifferingPixels);
        Assert.Equal(1, statistics.AlphaDifferingPixels);
        Assert.Equal(0L, statistics.SumNumerator);
        Assert.Equal(0, statistics.MaximumDeltaNumerator);
        Assert.Equal(1, statistics.FirstX);
        Assert.Equal(0, statistics.FirstY);
    }

    /// <summary>
    ///     A 4 x 1 image with red 0, 10, 20, 70: its lumas are 0, 21,260, 42,520 and 148,820, so against its mirror the
    ///     outer pair differs by 148,820 and the inner pair by 21,260, each counted from both of its pixels.
    /// </summary>
    [Fact]
    public void MirrorScoresEachPixelAgainstItsReflection()
    {
        byte[] image = [0, 0, 0, 255, 10, 0, 0, 255, 20, 0, 0, 255, 70, 0, 0, 255];

        var statistics = LuminanceDelta.CompareWithMirror(4, 1, image, Threshold);

        Assert.Equal(4, statistics.DifferingPixels);
        Assert.Equal(340_160L, statistics.SumNumerator);
        Assert.Equal(8.504, statistics.Mean);
        Assert.Equal(148_820, statistics.MaximumDeltaNumerator);
        Assert.Equal(148_820, statistics.P99Numerator);
        Assert.Equal(2, statistics.PixelsAboveThreshold);
        Assert.Equal(0, statistics.FirstX);
    }

    [Fact]
    public void MirrorOfASymmetricImageScoresZero()
    {
        var image = ClassicCaptureTestData.Symmetric(9, 5);

        Assert.True(LuminanceDelta.CompareWithMirror(9, 5, image, Threshold).Identical);
        Assert.False(LuminanceDelta.CompareWithMirror(8, 4, ClassicCaptureTestData.Gradient(8, 4), Threshold)
            .Identical);
    }

    [Fact]
    public void MismatchedBuffersSizesAndThresholdsAreRefused()
    {
        var four = new byte[16];
        var three = new byte[12];

        Assert.Throws<ArgumentException>(() => LuminanceDelta.Compare(2, 2, four, three, Threshold));
        Assert.Throws<ArgumentException>(() => LuminanceDelta.CompareWithMirror(2, 2, three, Threshold));
        Assert.Throws<ArgumentOutOfRangeException>(() => LuminanceDelta.Compare(0, 2, four, four, Threshold));
        Assert.Throws<ArgumentOutOfRangeException>(() => LuminanceDelta.Compare(2, 2, four, four, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LuminanceDelta.Compare(2, 2, four, four, LuminanceDelta.MaximumNumerator + 1));
    }

    private static byte[] Black(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (var alpha = 3; alpha < rgba.Length; alpha += 4) rgba[alpha] = 255;
        return rgba;
    }
}
