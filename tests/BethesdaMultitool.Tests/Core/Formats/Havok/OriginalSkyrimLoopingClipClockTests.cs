// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent source-executable clock results and invalid-input transaction checks.</summary>
public sealed class OriginalSkyrimLoopingClipClockTests
{
    /// <summary>The native comparison keeps the exact end point until a later positive update.</summary>
    [Fact]
    public void ExactEndpointSurvivesUntilTheNextUpdate()
    {
        var clock = new OriginalSkyrimLoopingClipClock(2, 0, 0);
        clock.Advance(2);
        Assert.Equal(2f, clock.LocalTime);
        clock.Advance(0);
        Assert.Equal(2f, clock.LocalTime);
        clock.Advance(0.25f);
        Assert.Equal(0.25f, clock.LocalTime);
    }

    /// <summary>Original getFutureTime distinguishes one large update from smaller source updates.</summary>
    [Fact]
    public void ExplicitUpdateHistoryCannotBeReplacedByElapsedTimeModulo()
    {
        var single = new OriginalSkyrimLoopingClipClock(2, 0, 0);
        single.Advance(4.25f);
        Assert.Equal(2f, single.LocalTime);

        var stepped = new OriginalSkyrimLoopingClipClock(2, 0, 0);
        foreach (var delta in new[] { 1f, 1f, 1f, 1f, 0.25f })
        {
            stepped.Advance(delta);
        }
        Assert.Equal(0.25f, stepped.LocalTime);
    }

    /// <summary>Both crop boundaries participate in looping; returned samples retain the start offset.</summary>
    [Fact]
    public void CropsRetainSourceSampleCoordinates()
    {
        var clock = new OriginalSkyrimLoopingClipClock(2, 0.25f, 0.25f);
        clock.Advance(1.5f);
        Assert.Equal(1.75f, clock.LocalTime);
        clock.Advance(0.25f);
        Assert.Equal(0.5f, clock.LocalTime);
        clock.Reset();
        Assert.Equal(0.25f, clock.LocalTime);
    }

    /// <summary>
    /// Bit patterns were obtained by executing TESV 0xF438B0 with Unicorn, not another managed clock.
    /// All three x87 precision settings (24, 53 and 64 bits) produced these same directed results.
    /// The fixed 1/60 input is a test history, not an assumed application frame rate.
    /// </summary>
    [Theory]
    [InlineData(0.3333333432674408f, 0.15199999511241913f, 30, 0x3e942378)]
    [InlineData(0.3333333432674408f, 0.20000000298023224f, 30, 0x3e999992)]
    [InlineData(9.133333206176758f, 0f, 420, 0x40e0004d)]
    public void SourceClipHistoriesMatchOriginalExecutableBits(float duration, float crop, int count, int expectedBits)
    {
        var clock = new OriginalSkyrimLoopingClipClock(duration, crop, 0);
        for (var step = 0; step < count; step++)
        {
            clock.Advance(1f / 60f);
        }
        Assert.Equal(expectedBits, BitConverter.SingleToInt32Bits(clock.LocalTime));
    }

    /// <summary>Uneven source updates reproduce the native short-layer clocks, including the cycle cap.</summary>
    [Theory]
    [InlineData(0.15199999511241913f, 0x3e94237f)]
    [InlineData(0.20000000298023224f, 0x3eaaaaab)]
    public void UnevenSourceUpdatesMatchOriginalExecutableBits(float crop, int expectedBits)
    {
        var clock = new OriginalSkyrimLoopingClipClock(0.3333333432674408f, crop, 0);
        foreach (var delta in new[] { 0.1f, 0.1f, 0.05f, 0.25f })
        {
            clock.Advance(delta);
        }
        Assert.Equal(expectedBits, BitConverter.SingleToInt32Bits(clock.LocalTime));
    }

    /// <summary>Preview supports whole-pose validation before publication and does not advance a shared leaf.</summary>
    [Fact]
    public void PreviewAndRejectedUpdatesDoNotMutateState()
    {
        var clock = new OriginalSkyrimLoopingClipClock(2, 0.25f, 0.25f);
        Assert.Equal(0.75f, clock.PreviewAdvance(0.5f));
        Assert.Equal(0.25f, clock.LocalTime);
        foreach (var invalid in new[] { -0.1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(invalid));
            Assert.Equal(0.25f, clock.LocalTime);
        }
        Assert.Throws<NotSupportedException>(() => clock.Advance(float.MaxValue));
        Assert.Equal(0.25f, clock.LocalTime);
    }

    /// <summary>Reapplying a finite crop can overflow even when the relative source time remains finite.</summary>
    [Fact]
    public void FinalSampleOverflowDoesNotCommitTheClock()
    {
        var crop = BitConverter.Int32BitsToSingle(0x74600000);
        var clock = new OriginalSkyrimLoopingClipClock(float.MaxValue, crop, 0);
        var interval = BitConverter.Int32BitsToSingle(0x7f7ffffc);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(interval));
        Assert.Equal(crop, clock.LocalTime);
    }

    /// <summary>Malformed intervals fail before any sample or clock is exposed.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0.5f, 0.5f)]
    [InlineData(1, -0.1f, 0)]
    [InlineData(1, 0, -0.1f)]
    [InlineData(float.NaN, 0, 0)]
    [InlineData(1, float.PositiveInfinity, 0)]
    public void InvalidSourceIntervalsAreRefused(float duration, float start, float end)
    {
        Assert.Throws<InvalidDataException>(() => new OriginalSkyrimLoopingClipClock(duration, start, end));
    }
}
