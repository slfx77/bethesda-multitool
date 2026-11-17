namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     A sequence's playback rate and its source: one frame's length (<see cref="FrameTicks" />, the one value the
///     player times frames by), the numbers its words name (frames per second, a period in milliseconds, the period the
///     file stores) and where it comes from.
/// </summary>
/// <param name="FramesPerSecond">The frames per second the words name, or 0 when none is named.</param>
/// <param name="PeriodMilliseconds">The milliseconds a frame the words name, or 0 when none is named.</param>
/// <param name="Source">Whether the file stores the rate, the game's program sets it, or it is ours, and why.</param>
/// <param name="StoredPeriod">The frame period the file stores, in the file's own unit; 0 when it stores none.</param>
/// <param name="FrameTicks">One frame's length in 100-nanosecond ticks; 0 when the rate times no frame.</param>
internal readonly record struct SpriteFrameRate(int FramesPerSecond, int PeriodMilliseconds, SpriteRateSource Source,
    int StoredPeriod, long FrameTicks)
{
    /// <summary>Whether the rate can time a frame (a positive length).</summary>
    internal bool IsPlayable => FrameTicks > 0;

    /// <summary>One frame's length.</summary>
    /// <exception cref="InvalidOperationException">The rate is not playable.</exception>
    internal TimeSpan FrameDuration => FrameTicks > 0
        ? TimeSpan.FromTicks(FrameTicks)
        : throw new InvalidOperationException("The rate has no frame length.");

    /// <summary>The frames a second the rate plays (a second over <see cref="FrameTicks" />), or 0.</summary>
    internal double PlayedFramesPerSecond => FrameTicks > 0 ? (double)TimeSpan.TicksPerSecond / FrameTicks : 0;

    /// <summary>A rate in whole frames per second, a frame floored to the tick.</summary>
    /// <param name="framesPerSecond">Frames per second.</param>
    /// <param name="source">Its source.</param>
    /// <param name="storedPeriod">A period the file stores but that is not applied; 0 when none.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate PerSecond(int framesPerSecond, SpriteRateSource source, int storedPeriod = 0) =>
        new(framesPerSecond, 0, source, storedPeriod,
            framesPerSecond > 0 ? TimeSpan.TicksPerSecond / framesPerSecond : 0);

    /// <summary>A rate of one frame each <paramref name="milliseconds" />, the period the file stores.</summary>
    /// <param name="milliseconds">The frame period in milliseconds.</param>
    /// <param name="source">Its source.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate Period(int milliseconds, SpriteRateSource source) =>
        new(0, milliseconds, source, milliseconds,
            milliseconds > 0 ? milliseconds * TimeSpan.TicksPerMillisecond : 0);

    /// <summary>
    ///     A rate the game turns into a whole-millisecond delay: 1000 / <paramref name="framesPerSecond" /> by integer
    ///     division (Fallout's 0x418825 and 0x41815D: <c>mov eax, 0x3e8 / div esi</c>), so 15 frames a second wait 66
    ///     ms. A rate above 1,000 makes a delay of 0, which times no frame; this factory then falls back to a second
    ///     over the rate, which is ours, not the game's (SpriteAnimation.FalloutRate never passes such a rate here).
    /// </summary>
    /// <param name="framesPerSecond">The frames per second the game divides 1,000 by, 1 or more.</param>
    /// <param name="source">Its source.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate Delay(int framesPerSecond, SpriteRateSource source)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(framesPerSecond, 1);
        var milliseconds = 1000 / framesPerSecond;
        return new SpriteFrameRate(framesPerSecond, milliseconds, source, 0, milliseconds > 0
            ? milliseconds * TimeSpan.TicksPerMillisecond
            : TimeSpan.TicksPerSecond / framesPerSecond);
    }

    /// <summary>A rate whose frame length a game's program sets, measured in ticks.</summary>
    /// <param name="frameTicks">One frame's length in 100-nanosecond ticks.</param>
    /// <param name="source">Its source.</param>
    /// <param name="storedPeriod">The period the file stores that sets the length; 0 when none.</param>
    /// <returns>The rate.</returns>
    internal static SpriteFrameRate Ticks(long frameTicks, SpriteRateSource source, int storedPeriod = 0) =>
        new(0, 0, source, storedPeriod, frameTicks);
}
