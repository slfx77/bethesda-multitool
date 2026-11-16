namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The movie players' discipline for sprites: the frame on screen is the one whose time span holds the elapsed
///     playback time, so a late tick skips frames and never slows the rate.
/// </summary>
internal static class SpritePlaybackClock
{
    /// <summary>The shortest timer interval, about one display refresh; the elapsed-time clock skips frames.</summary>
    internal static readonly TimeSpan MinimumInterval = TimeSpan.FromTicks(16 * TimeSpan.TicksPerMillisecond);

    /// <summary>One frame's length at a whole rate, floored to the tick.</summary>
    /// <param name="framesPerSecond">The rate, 1 or more.</param>
    /// <returns>The frame's length.</returns>
    internal static TimeSpan FrameDuration(int framesPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(framesPerSecond, 1);
        return TimeSpan.FromTicks(TimeSpan.TicksPerSecond / framesPerSecond);
    }

    /// <summary>
    ///     The playback timer's interval: one frame, never shorter than <see cref="MinimumInterval" /> (a file may
    ///     store up to 65,535 frames per second). The rate shown and played stays the file's: the position follows the
    ///     time.
    /// </summary>
    /// <param name="frameDuration">One frame's length.</param>
    /// <returns>The interval.</returns>
    internal static TimeSpan TimerInterval(TimeSpan frameDuration) =>
        frameDuration > MinimumInterval ? frameDuration : MinimumInterval;

    /// <summary>The looping position on screen <paramref name="elapsed" /> after <paramref name="start" />.</summary>
    /// <param name="start">The position playback started at, in the sequence.</param>
    /// <param name="length">The sequence's frame count.</param>
    /// <param name="frameDuration">One frame's length, positive.</param>
    /// <param name="elapsed">The time since playback started; a negative time counts as zero.</param>
    /// <returns>The position, from 0 to <paramref name="length" /> - 1.</returns>
    internal static int PositionAt(int start, int length, TimeSpan frameDuration, TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameDuration.Ticks, 1L);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, length);
        var advanced = Math.Max(0L, elapsed.Ticks) / frameDuration.Ticks;
        return (int)((start + advanced) % length);
    }
}
