namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     A sequence's playback rate and its source: either whole frames per second or a frame period in milliseconds
///     (exactly one is positive), and the period the file stores when the source names one.
/// </summary>
/// <param name="FramesPerSecond">Frames per second, or 0 when <paramref name="PeriodMilliseconds" /> rules.</param>
/// <param name="PeriodMilliseconds">One frame's length in milliseconds, or 0 when the rate is per second.</param>
/// <param name="Source">Whether the file stores the rate or it is ours, and why.</param>
/// <param name="StoredPeriod">The frame period the file stores, in the file's own unit; 0 when it stores none.</param>
internal readonly record struct SpriteFrameRate(int FramesPerSecond, int PeriodMilliseconds, SpriteRateSource Source,
    int StoredPeriod)
{
    /// <summary>Whether the rate can time a frame (a positive rate or period).</summary>
    internal bool IsPlayable => FramesPerSecond > 0 || PeriodMilliseconds > 0;

    /// <summary>One frame's length; a rate per second is floored to the tick.</summary>
    /// <exception cref="InvalidOperationException">The rate is not playable.</exception>
    internal TimeSpan FrameDuration
    {
        get
        {
            if (PeriodMilliseconds > 0)
            {
                return TimeSpan.FromTicks(PeriodMilliseconds * TimeSpan.TicksPerMillisecond);
            }

            if (FramesPerSecond > 0)
            {
                return TimeSpan.FromTicks(TimeSpan.TicksPerSecond / FramesPerSecond);
            }

            throw new InvalidOperationException("The rate has neither frames per second nor a period.");
        }
    }

    /// <summary>A rate in whole frames per second.</summary>
    /// <param name="framesPerSecond">Frames per second.</param>
    /// <param name="source">Its source.</param>
    /// <param name="storedPeriod">A period the file stores but that is not applied; 0 when none.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate PerSecond(int framesPerSecond, SpriteRateSource source, int storedPeriod = 0) =>
        new(framesPerSecond, 0, source, storedPeriod);

    /// <summary>A rate of one frame each <paramref name="milliseconds" />, the period the file stores.</summary>
    /// <param name="milliseconds">The frame period in milliseconds.</param>
    /// <param name="source">Its source.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate Period(int milliseconds, SpriteRateSource source) =>
        new(0, milliseconds, source, milliseconds);
}
