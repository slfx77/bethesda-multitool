using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The playback clock with a supplied elapsed time, never the real one: the frame on screen is the one whose span
///     holds the elapsed time, so a late tick skips frames and never slows the rate.
/// </summary>
public sealed class SpritePlaybackClockTests
{
    /// <summary>A frame's length is a second over the rate, floored to the tick; a rate below 1 is refused.</summary>
    [Fact]
    public void FrameDurationIsASecondOverTheRate()
    {
        Assert.Equal(TimeSpan.FromTicks(1_000_000), SpritePlaybackClock.FrameDuration(10));
        Assert.Equal(TimeSpan.FromTicks(833_333), SpritePlaybackClock.FrameDuration(12));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpritePlaybackClock.FrameDuration(0));
    }

    /// <summary>
    ///     Rows worked by hand: whole frames elapsed = ms x fps / 1000, floored, added to the start and wrapped by the
    ///     length. 350 ms at 10 fps is frame 3 however few ticks arrived (near miss: counting ticks, which would show
    ///     frame 1 after a late wake); 12 fps for one second on 3 frames wraps to 0 (12 mod 3); a day at 10 fps on 5
    ///     frames is 864,000 mod 5 = 0; a negative time counts as zero.
    /// </summary>
    [Theory]
    [InlineData(0, 8, 10, 0L, 0)]
    [InlineData(0, 8, 10, 99L, 0)]
    [InlineData(0, 8, 10, 100L, 1)]
    [InlineData(0, 8, 10, 350L, 3)]
    [InlineData(0, 8, 10, 1_000L, 2)]
    [InlineData(3, 4, 10, 250L, 1)]
    [InlineData(0, 3, 12, 1_000L, 0)]
    [InlineData(0, 5, 10, 86_400_000L, 0)]
    [InlineData(2, 4, 10, -50L, 2)]
    public void PositionIsTheSpanHoldingTheElapsedTime(int start, int length, int framesPerSecond, long milliseconds,
        int expected)
    {
        var elapsed = TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond);

        Assert.Equal(expected, SpritePlaybackClock.PositionAt(start, length,
            SpritePlaybackClock.FrameDuration(framesPerSecond), elapsed));
    }

    /// <summary>
    ///     A stored period plays in milliseconds: Battlespire's FIRE10.BSI, 71 ms a frame and 12 frames, 500 ms after
    ///     the start shows frame 500 / 71 = 7 (floored). Near misses: our 10 frames a second would show frame 5; the
    ///     period taken as frames per second (71 fps) would show 35 mod 12 = 11.
    /// </summary>
    [Fact]
    public void AStoredPeriodPlaysInMilliseconds()
    {
        var period = SpriteFrameRate.Period(71, SpriteRateSource.StoredPeriodMilliseconds).FrameDuration;

        Assert.Equal(TimeSpan.FromTicks(710_000), period);
        Assert.Equal(7, SpritePlaybackClock.PositionAt(0, 12, period, TimeSpan.FromTicks(5_000_000)));
    }

    /// <summary>
    ///     The timer never ticks faster than 16 ms (an FRM may store up to 65,535 frames per second, 152 ticks a
    ///     frame); a slower frame keeps its own length. Near miss: the frame's length as the interval.
    /// </summary>
    [Fact]
    public void TheTimerIntervalHasAFloorOf16Milliseconds()
    {
        Assert.Equal(TimeSpan.FromTicks(160_000),
            SpritePlaybackClock.TimerInterval(SpritePlaybackClock.FrameDuration(65_535)));
        Assert.Equal(TimeSpan.FromTicks(1_000_000),
            SpritePlaybackClock.TimerInterval(SpritePlaybackClock.FrameDuration(10)));
    }

    /// <summary>A start outside the sequence, an empty sequence or a frame of no length is refused.</summary>
    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        var frame = SpritePlaybackClock.FrameDuration(10);

        Assert.Throws<ArgumentOutOfRangeException>(() => SpritePlaybackClock.PositionAt(4, 4, frame, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpritePlaybackClock.PositionAt(0, 0, frame, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SpritePlaybackClock.PositionAt(0, 4, TimeSpan.Zero, TimeSpan.Zero));
    }
}
