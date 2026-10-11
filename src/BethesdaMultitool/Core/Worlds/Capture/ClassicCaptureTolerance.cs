namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>
///     The luma-delta tolerance under which a GPU capture that is not byte-identical to its accepted capture still passes
///     the classic capture parity gate (plan slice B15, owner decision OD-7: a tolerance only where a GPU adapter is in the
///     loop, always with a must-differ control).
/// </summary>
/// <remarks>
///     <para>
///         Four bounds, every one in exact integer units (<see cref="LuminanceDelta" />): the mean delta, the 99th
///         percentile delta, the pixels above a threshold as parts per million of the image, and no alpha difference at
///         all (a capture is read back opaque). A capture passes when it is byte-identical, or when it exceeds none of them.
///     </para>
///     <para>
///         <see cref="Gate" /> is a stated choice, not a measurement; <see cref="Provenance" /> says what was measured
///         around it.
///     </para>
/// </remarks>
internal sealed class ClassicCaptureTolerance
{
    /// <summary>The bound on the mean delta.</summary>
    internal const string MeanBound = "mean";

    /// <summary>The bound on the 99th percentile delta.</summary>
    internal const string P99Bound = "p99";

    /// <summary>The bound on the pixels above the threshold.</summary>
    internal const string AboveThresholdBound = "pixelsAboveThreshold";

    /// <summary>The bound on alpha: no pixel's alpha may differ.</summary>
    internal const string AlphaBound = "alpha";

    /// <summary>Parts per million.</summary>
    private const long Million = 1_000_000;

    /// <summary>Why <see cref="Gate" /> has its values: what was measured, and what was chosen.</summary>
    internal const string Provenance =
        "Chosen, not measured (plan B15, OD-7). Repeat captures of one request are bit-identical on the NVIDIA GeForce RTX 4080: " +
        "of the 53 classic capture receipts of 2026-10-09 and 2026-10-10, 11 consecutive pairs of one request share one " +
        "rgbaSha256 (Privateer's Hold five times over two days and a Shared pin, Battlespire L1 and Shadowkey azra a day " +
        "apart), and the 18 pairs that differ straddle the landings that changed those pixels. The bounds therefore only " +
        "absorb sparse nondeterminism a driver or adapter change could bring. The smallest real change measured, Arena START " +
        "gaining its flats on 2026-10-09, scores mean 0.0169, p99 0 and 1,738 pixels above 8 at 1920x1080, which only the " +
        "pixels-above-threshold bound sees (8.4 times its 207-pixel limit); the mirrored-chirality control on the five gate " +
        "entries scores mean 9.1 to 20.9 and 12% to 56% of the pixels above 8.";

    /// <summary>Creates a tolerance.</summary>
    /// <param name="thresholdNumerator">The delta above which a pixel is counted, in luma numerator units.</param>
    /// <param name="maximumMeanNumerator">The largest mean delta, in numerator units per pixel.</param>
    /// <param name="maximumP99Numerator">The largest 99th percentile delta, in numerator units.</param>
    /// <param name="maximumAbovePerMillion">The most pixels above the threshold, in parts per million of the image.</param>
    /// <exception cref="ArgumentOutOfRangeException">A bound is negative or beyond the luma range.</exception>
    internal ClassicCaptureTolerance(int thresholdNumerator, int maximumMeanNumerator, int maximumP99Numerator,
        int maximumAbovePerMillion)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(thresholdNumerator);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(thresholdNumerator, LuminanceDelta.MaximumNumerator);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumMeanNumerator);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumMeanNumerator, LuminanceDelta.MaximumNumerator);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumP99Numerator);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumP99Numerator, LuminanceDelta.MaximumNumerator);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumAbovePerMillion);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumAbovePerMillion, (int)Million);
        ThresholdNumerator = thresholdNumerator;
        MaximumMeanNumerator = maximumMeanNumerator;
        MaximumP99Numerator = maximumP99Numerator;
        MaximumAbovePerMillion = maximumAbovePerMillion;
    }

    /// <summary>
    ///     The gate's tolerance: pixels above 8 (of 255) counted; mean at most 0.05; 99th percentile at most 1; at most 100
    ///     parts per million of the pixels above 8 (207 at 1920 x 1080); no alpha difference.
    /// </summary>
    internal static ClassicCaptureTolerance Gate { get; } = new(8 * LuminanceDelta.Scale, 500, LuminanceDelta.Scale, 100);

    /// <summary>The delta above which a pixel is counted, in numerator units.</summary>
    internal int ThresholdNumerator { get; }

    /// <summary>The largest mean delta, in numerator units per pixel.</summary>
    internal int MaximumMeanNumerator { get; }

    /// <summary>The largest 99th percentile delta, in numerator units.</summary>
    internal int MaximumP99Numerator { get; }

    /// <summary>The most pixels above the threshold, in parts per million of the image.</summary>
    internal int MaximumAbovePerMillion { get; }

    /// <summary>The counting threshold on the 0..255 luma scale.</summary>
    internal double Threshold => ThresholdNumerator / (double)LuminanceDelta.Scale;

    /// <summary>The largest mean delta on the 0..255 luma scale.</summary>
    internal double MaximumMean => MaximumMeanNumerator / (double)LuminanceDelta.Scale;

    /// <summary>The largest 99th percentile delta on the 0..255 luma scale.</summary>
    internal double MaximumP99 => MaximumP99Numerator / (double)LuminanceDelta.Scale;

    /// <summary>The most pixels above the threshold an image of this many pixels may have (rounded down).</summary>
    /// <param name="pixels">The image's pixel count.</param>
    /// <returns>pixels x parts per million / 1,000,000, rounded down.</returns>
    internal long MaximumPixelsAboveThreshold(int pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pixels);
        return pixels * (long)MaximumAbovePerMillion / Million;
    }

    /// <summary>The bounds a scored comparison exceeds.</summary>
    /// <param name="statistics">Statistics scored with this tolerance's threshold.</param>
    /// <returns>
    ///     The exceeded bounds in a fixed order (<see cref="MeanBound" />, <see cref="P99Bound" />,
    ///     <see cref="AboveThresholdBound" />, <see cref="AlphaBound" />); empty when the comparison is within the tolerance.
    /// </returns>
    /// <exception cref="ArgumentException">The statistics were counted against another threshold.</exception>
    internal IReadOnlyList<string> Exceeded(LuminanceDeltaStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        if (statistics.ThresholdNumerator != ThresholdNumerator)
            throw new ArgumentException("The statistics were counted against another threshold.", nameof(statistics));
        var exceeded = new List<string>(4);
        if (statistics.SumNumerator > (long)MaximumMeanNumerator * statistics.Pixels) exceeded.Add(MeanBound);
        if (statistics.P99Numerator > MaximumP99Numerator) exceeded.Add(P99Bound);
        if (statistics.PixelsAboveThreshold > MaximumPixelsAboveThreshold(statistics.Pixels))
            exceeded.Add(AboveThresholdBound);
        if (statistics.AlphaDifferingPixels > 0) exceeded.Add(AlphaBound);
        return exceeded;
    }
}
