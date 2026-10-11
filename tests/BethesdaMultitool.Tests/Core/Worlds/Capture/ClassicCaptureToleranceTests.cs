using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>Pins the gate's stated tolerance and the order and meaning of its four bounds.</summary>
public sealed class ClassicCaptureToleranceTests
{
    [Fact]
    public void GateStatesItsBoundsAsNumbers()
    {
        var gate = ClassicCaptureTolerance.Gate;

        Assert.Equal(8d, gate.Threshold);
        Assert.Equal(0.05, gate.MaximumMean);
        Assert.Equal(1d, gate.MaximumP99);
        Assert.Equal(100, gate.MaximumAbovePerMillion);
        Assert.Equal(207L, gate.MaximumPixelsAboveThreshold(1920 * 1080));
        Assert.Equal(1L, gate.MaximumPixelsAboveThreshold(10_000));
        Assert.Equal(0L, gate.MaximumPixelsAboveThreshold(9_999));
        Assert.Contains("RTX 4080", ClassicCaptureTolerance.Provenance, StringComparison.Ordinal);
        Assert.Contains("1,738", ClassicCaptureTolerance.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public void IdenticalImagesExceedNothing()
    {
        var image = ClassicCaptureTestData.Gradient(16, 8);
        var statistics = LuminanceDelta.Compare(16, 8, image, image, ClassicCaptureTolerance.Gate.ThresholdNumerator);

        Assert.Empty(ClassicCaptureTolerance.Gate.Exceeded(statistics));
    }

    /// <summary>White against black exceeds the mean, the percentile and the count; a changed alpha adds the alpha bound.</summary>
    [Fact]
    public void ExceededBoundsAreNamedInAFixedOrder()
    {
        var black = new byte[10 * 10 * 4];
        var white = new byte[10 * 10 * 4];
        Array.Fill(white, (byte)255);
        for (var alpha = 3; alpha < black.Length; alpha += 4) black[alpha] = 255;
        var gate = ClassicCaptureTolerance.Gate;

        var opaque = gate.Exceeded(LuminanceDelta.Compare(10, 10, black, white, gate.ThresholdNumerator));
        var transparent = ClassicCaptureTestData.WithPixel(white, 10, 9, 9, (255, 255, 255, 0));
        var withAlpha = gate.Exceeded(LuminanceDelta.Compare(10, 10, black, transparent, gate.ThresholdNumerator));

        string[] expected =
        [
            ClassicCaptureTolerance.MeanBound, ClassicCaptureTolerance.P99Bound,
            ClassicCaptureTolerance.AboveThresholdBound
        ];
        string[] expectedWithAlpha = [.. expected, ClassicCaptureTolerance.AlphaBound];
        Assert.Equal(expected, opaque);
        Assert.Equal(expectedWithAlpha, withAlpha);
    }

    /// <summary>
    ///     A 32 x 16 image: one pixel moved by 0.7152 (green + 1) stays within every bound; one pixel moved by 18.596 is
    ///     above 8 where the limit is 0 pixels (512 x 100 / 1,000,000 rounds down to 0).
    /// </summary>
    [Fact]
    public void OneSmallChangeIsWithinAndOneLargeChangeIsNot()
    {
        var image = ClassicCaptureTestData.Gradient(32, 16);
        var gate = ClassicCaptureTolerance.Gate;
        var nudged = ClassicCaptureTestData.WithPixel(image, 32, 5, 5, (image[(5 * 32 + 5) * 4],
            (byte)(image[(5 * 32 + 5) * 4 + 1] + 1), image[(5 * 32 + 5) * 4 + 2], 255));
        var moved = ClassicCaptureTestData.WithPixel(image, 32, 0, 0, (10, 20, 30, 255));

        string[] aboveOnly = [ClassicCaptureTolerance.AboveThresholdBound];
        Assert.Empty(gate.Exceeded(LuminanceDelta.Compare(32, 16, image, nudged, gate.ThresholdNumerator)));
        Assert.Equal(aboveOnly, gate.Exceeded(LuminanceDelta.Compare(32, 16, image, moved, gate.ThresholdNumerator)));
    }

    [Fact]
    public void StatisticsCountedAgainstAnotherThresholdAreRefused()
    {
        var image = ClassicCaptureTestData.Gradient(4, 4);
        var statistics = LuminanceDelta.Compare(4, 4, image, image, 1);

        Assert.Throws<ArgumentException>(() => ClassicCaptureTolerance.Gate.Exceeded(statistics));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClassicCaptureTolerance(-1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClassicCaptureTolerance(0, 0, 0, 1_000_001));
    }
}
