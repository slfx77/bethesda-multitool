using BethesdaMultitool.Core.Diagnostics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Diagnostics;

/// <summary>When a request from outside for a full collection is granted.</summary>
public sealed class FullCollectionSpacingTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <summary>One a minute, however often it is asked for, and none in the first minute.</summary>
    [Fact]
    public void RequestsAreGrantedOnceAMinute()
    {
        var clock = new ManualClock();
        var spacing = new FullCollectionSpacing(clock, static () => 0, Minute);

        Assert.False(spacing.Grant());
        clock.Advance(Minute - TimeSpan.FromMilliseconds(1));
        Assert.False(spacing.Grant());
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(spacing.Grant());
        Assert.False(spacing.Grant());
        clock.Advance(Minute);
        Assert.True(spacing.Grant());
    }

    /// <summary>A collection the collector ran by itself counts, so none follows it within the minute.</summary>
    [Fact]
    public void ACollectionThatRanAnywayStartsTheMinuteAgain()
    {
        var clock = new ManualClock();
        var collections = 4;
        var spacing = new FullCollectionSpacing(clock, () => collections, Minute);

        clock.Advance(Minute);
        collections++;
        Assert.False(spacing.Grant());
        clock.Advance(Minute / 2);
        Assert.False(spacing.Grant());
        clock.Advance(Minute / 2);
        Assert.True(spacing.Grant());
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks = 1;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        internal void Advance(TimeSpan time) => _ticks += time.Ticks;
    }
}
