using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     Exact presentation times for a classic movie's display frames, computed from integers so no rounding accumulates.
/// </summary>
/// <remarks>
///     <para>
///         A uniform timeline places frame k at floor(k x numerator / denominator) ticks, so a rational rate such as
///         Bink's 30000/1001 frames per second never drifts: each frame's duration is the difference of two such
///         boundaries and the durations sum to the end exactly.
///     </para>
///     <para>
///         A sample timeline places each frame at the tick of the audio sample frame it starts on, through
///         <see cref="MediaSampleTime.FromFrames" />, the same conversion the audio track's timestamps use, so a frame
///         and the sample that starts with it carry the same timestamp.
///     </para>
///     <para>
///         Every frame lasts at least one tick. <see cref="FrameAt" /> floors a position to the frame on screen there and
///         returns <see cref="FrameCount" /> at or past the end.
///     </para>
/// </remarks>
internal sealed class ClassicFrameTimeline
{
    private readonly long[]? _starts;
    private readonly long _numerator;
    private readonly long _denominator;

    private ClassicFrameTimeline(int frameCount, long[]? starts, long numerator, long denominator,
        (int Numerator, int Denominator)? nominalFrameRate)
    {
        FrameCount = frameCount;
        _starts = starts;
        _numerator = numerator;
        _denominator = denominator;
        NominalFrameRate = nominalFrameRate;
    }

    /// <summary>The number of display frames.</summary>
    internal int FrameCount { get; }

    /// <summary>The exact constant rate as a reduced ratio, or null when frames differ in length or the ratio does not fit.</summary>
    internal (int Numerator, int Denominator)? NominalFrameRate { get; }

    /// <summary>The end of the last frame.</summary>
    internal TimeSpan End => Start(FrameCount);

    /// <summary>A timeline whose every frame lasts numerator / denominator ticks.</summary>
    /// <param name="frameCount">The nonnegative frame count.</param>
    /// <param name="ticksNumerator">The frame duration's numerator, in 100-nanosecond ticks.</param>
    /// <param name="ticksDenominator">The positive frame duration's denominator.</param>
    /// <returns>The timeline.</returns>
    /// <exception cref="NotSupportedException">A frame would last less than one tick or the end does not fit a <see cref="TimeSpan" />.</exception>
    internal static ClassicFrameTimeline Uniform(int frameCount, long ticksNumerator, long ticksDenominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksDenominator);
        if (ticksNumerator < ticksDenominator)
        {
            throw new NotSupportedException("A display frame shorter than one tick cannot be timed exactly.");
        }

        if ((Int128)frameCount * ticksNumerator / ticksDenominator > TimeSpan.MaxValue.Ticks)
        {
            throw new NotSupportedException("The movie runs past the end of the presentation timeline.");
        }

        return new ClassicFrameTimeline(frameCount, null, ticksNumerator, ticksDenominator,
            Reduce((Int128)ticksDenominator * TimeSpan.TicksPerSecond, ticksNumerator));
    }

    /// <summary>A timeline whose frame k starts on audio sample frame <paramref name="samplePositions" />[k].</summary>
    /// <param name="samplePositions">FrameCount + 1 strictly increasing sample positions, starting at zero; the last is the end.</param>
    /// <param name="sampleRate">The positive audio sample rate the positions count in.</param>
    /// <returns>The timeline.</returns>
    /// <exception cref="NotSupportedException">A frame would last less than one tick or the end does not fit a <see cref="TimeSpan" />.</exception>
    internal static ClassicFrameTimeline FromSamplePositions(long[] samplePositions, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samplePositions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (samplePositions.Length == 0 || samplePositions[0] != 0)
        {
            throw new ArgumentException("Sample positions must start at zero and include the end.", nameof(samplePositions));
        }

        var starts = new long[samplePositions.Length];
        long? span = samplePositions.Length > 1 ? samplePositions[1] : null;
        for (var frame = 0; frame < samplePositions.Length; frame++)
        {
            try
            {
                starts[frame] = MediaSampleTime.FromFrames(samplePositions[frame], sampleRate).Ticks;
            }
            catch (OverflowException failure)
            {
                throw new NotSupportedException("The movie runs past the end of the presentation timeline.", failure);
            }

            if (frame == 0)
            {
                continue;
            }

            if (starts[frame] <= starts[frame - 1])
            {
                throw new NotSupportedException("A display frame shorter than one tick cannot be timed exactly.");
            }

            if (samplePositions[frame] - samplePositions[frame - 1] != span)
            {
                span = null;
            }
        }

        return new ClassicFrameTimeline(samplePositions.Length - 1, starts, 0, 1,
            span is { } constant ? Reduce(sampleRate, constant) : null);
    }

    /// <summary>The start of a frame; <paramref name="frame" /> may be <see cref="FrameCount" /> for the end.</summary>
    /// <param name="frame">A frame index from zero through <see cref="FrameCount" />.</param>
    /// <returns>The exact timestamp.</returns>
    internal TimeSpan Start(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame, FrameCount);
        return _starts is { } starts
            ? TimeSpan.FromTicks(starts[frame])
            : TimeSpan.FromTicks((long)((Int128)frame * _numerator / _denominator));
    }

    /// <summary>The positive duration of a frame, the difference of its own and the next frame's start.</summary>
    /// <param name="frame">A frame index below <see cref="FrameCount" />.</param>
    /// <returns>The exact duration.</returns>
    internal TimeSpan Length(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        return Start(frame + 1) - Start(frame);
    }

    /// <summary>The frame on screen at a position: the last frame starting at or before it, or <see cref="FrameCount" /> at the end.</summary>
    /// <param name="position">A nonnegative position on the movie's timeline.</param>
    /// <returns>The frame index.</returns>
    internal int FrameAt(TimeSpan position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, TimeSpan.Zero);
        if (position >= End)
        {
            return FrameCount;
        }

        if (_starts is { } starts)
        {
            var found = Array.BinarySearch(starts, 0, FrameCount + 1, position.Ticks);
            return found >= 0 ? found : ~found - 1;
        }

        // floor(k x n / d) <= p exactly when k x n <= (p + 1) x d - 1, so the largest such k is that quotient.
        return (int)(((Int128)(position.Ticks + 1) * _denominator - 1) / _numerator);
    }

    /// <summary>Reduces a positive ratio, returning null when either term does not fit an <see cref="int" />.</summary>
    private static (int Numerator, int Denominator)? Reduce(Int128 numerator, Int128 denominator)
    {
        var (a, b) = (numerator, denominator);
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        var reducedNumerator = numerator / a;
        var reducedDenominator = denominator / a;
        return reducedNumerator <= int.MaxValue && reducedDenominator <= int.MaxValue
            ? ((int)reducedNumerator, (int)reducedDenominator)
            : null;
    }
}
