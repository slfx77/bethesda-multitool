using BethesdaMultitool.Core.Media.Video;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Video;

/// <summary>Pins the classic movies' exact frame clock against hand-computed tick boundaries.</summary>
public sealed class ClassicFrameTimelineTests
{
    private static readonly long[] NtscStarts = [0, 333_666, 667_333, 1_001_000];
    private static readonly long[] VariablePositions = [0, 740, 1_850, 2_590];

    /// <summary>30000/1001 fps: each boundary is floor(k x 10,010,000,000 / 30,000), so the durations differ by one tick.</summary>
    [Fact]
    public void RationalRateFloorsEachBoundaryWithoutDrift()
    {
        var timeline = ClassicFrameTimeline.Uniform(3, 1001 * TimeSpan.TicksPerSecond, 30000);

        for (var frame = 0; frame <= 3; frame++)
        {
            Assert.Equal(NtscStarts[frame], timeline.Start(frame).Ticks);
        }

        Assert.Equal(333_666, timeline.Length(0).Ticks);
        Assert.Equal(333_667, timeline.Length(1).Ticks);
        Assert.Equal(333_667, timeline.Length(2).Ticks);
        Assert.Equal(TimeSpan.FromTicks(1_001_000), timeline.End);
        Assert.Equal((30000, 1001), timeline.NominalFrameRate);
    }

    /// <summary>A position maps to the last frame starting at or before it, and the end maps past the last frame.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(333_665, 0)]
    [InlineData(333_666, 1)]
    [InlineData(667_332, 1)]
    [InlineData(667_333, 2)]
    [InlineData(1_000_999, 2)]
    [InlineData(1_001_000, 3)]
    [InlineData(long.MaxValue, 3)]
    public void FrameAtFloorsToTheFrameOnScreen(long ticks, int expected)
    {
        var timeline = ClassicFrameTimeline.Uniform(3, 1001 * TimeSpan.TicksPerSecond, 30000);

        Assert.Equal(expected, timeline.FrameAt(TimeSpan.FromTicks(ticks)));
    }

    /// <summary>Whole-tick periods (Smacker's -6666 field is 666,600 ticks) reduce to the exact rate.</summary>
    [Fact]
    public void IntegerPeriodReducesItsRate()
    {
        var timeline = ClassicFrameTimeline.Uniform(2, 666_600, 1);

        Assert.Equal(666_600, timeline.Start(1).Ticks);
        Assert.Equal((50000, 3333), timeline.NominalFrameRate);
        Assert.Equal(1, timeline.FrameAt(TimeSpan.FromTicks(666_600)));
    }

    /// <summary>A sample clock puts each frame on its first sample's tick and drops the rate when spans differ.</summary>
    [Fact]
    public void SamplePositionsShareTheAudioClockRounding()
    {
        var timeline = ClassicFrameTimeline.FromSamplePositions(VariablePositions, 11025);

        // floor(740 x 10^7 / 11025) = 671,201; floor(1850 x 10^7 / 11025) = 1,678,004; floor(2590 x 10^7 / 11025) = 2,349,206.
        Assert.Equal(3, timeline.FrameCount);
        Assert.Equal(671_201, timeline.Start(1).Ticks);
        Assert.Equal(1_678_004, timeline.Start(2).Ticks);
        Assert.Equal(2_349_206, timeline.End.Ticks);
        Assert.Null(timeline.NominalFrameRate);
        Assert.Equal(1, timeline.FrameAt(TimeSpan.FromTicks(1_678_003)));
        Assert.Equal(2, timeline.FrameAt(TimeSpan.FromTicks(1_678_004)));
        Assert.Equal(3, timeline.FrameAt(TimeSpan.FromTicks(2_349_206)));
    }

    /// <summary>Equal sample spans report the rate they imply: 11,025 / 740 reduces to 2205/148.</summary>
    [Fact]
    public void EqualSampleSpansReportTheirRate()
    {
        long[] positions = [0, 740, 1_480];

        Assert.Equal((2205, 148), ClassicFrameTimeline.FromSamplePositions(positions, 11025).NominalFrameRate);
    }

    /// <summary>A frame shorter than one tick cannot be timed exactly and is refused, not rounded to zero.</summary>
    [Fact]
    public void SubTickFramesAreRefused()
    {
        long[] positions = [0, 1, 2];

        Assert.Throws<NotSupportedException>(() => ClassicFrameTimeline.Uniform(2, 1, 2));
        Assert.Throws<NotSupportedException>(() => ClassicFrameTimeline.FromSamplePositions(positions, 20_000_000));
    }

    /// <summary>A movie whose end does not fit the presentation timeline is refused.</summary>
    [Fact]
    public void TimelinesPastTheTimeSpanRangeAreRefused()
    {
        Assert.Throws<NotSupportedException>(() => ClassicFrameTimeline.Uniform(int.MaxValue, long.MaxValue / 1000, 1));
    }
}
