using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerAnimationClockPolicyTests
{
    [Fact]
    public void Resolve_NonUnitClockUsesAuthoredBoundaryTimesForClamp()
    {
        var clip = Clip(false, Track(0.5f, 0f));

        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(4f, window.RawOriginSeconds);
        Assert.Equal(8f, window.PresentationDurationSeconds);
        Assert.Equal(12f, window.ClampEndClockSeconds);
        Assert.Equal(8f, BethesdaViewerAnimationClockPolicy.GetDisplayTime(clip, window, 12f));
    }

    [Fact]
    public void Resolve_MixedSignedClocksCoversEveryTrackWithoutDoubleWrapping()
    {
        var clip = Clip(
            false,
            Track(0.5f, 0f),
            Track(-2f, 12f, 1));

        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(3f, window.RawOriginSeconds);
        Assert.Equal(9f, window.PresentationDurationSeconds);
        Assert.Equal(12f, window.ClampEndClockSeconds);
        Assert.Equal(12f, BethesdaViewerAnimationClockPolicy.GetSeekClock(window, 99f));
    }

    [Fact]
    public void Resolve_LoopUsesLongestTrackPeriodOnlyAsDisplayHorizon()
    {
        var clip = Clip(
            true,
            Track(0.5f, 0f),
            Track(2f, 0f, 1));

        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(1f, window.RawOriginSeconds);
        Assert.Equal(8f, window.PresentationDurationSeconds);
        Assert.Equal(1f, BethesdaViewerAnimationClockPolicy.GetDisplayTime(clip, window, 10f));
    }

    [Fact]
    public void Resolve_PingPongUsesTheFullForwardAndBackwardDisplayHorizon()
    {
        var clip = Clip(
                true,
                Track(0.5f, 0f)) with
            {
                PingPongs = true
            };

        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(4f, window.RawOriginSeconds);
        Assert.Equal(16f, window.PresentationDurationSeconds);
        Assert.Equal(9f, BethesdaViewerAnimationClockPolicy.GetDisplayTime(clip, window, 13f));
    }

    [Fact]
    public void Resolve_ZeroFrequencyNodeClockIsDormant()
    {
        var clip = Clip(true, Track(0f, 3f));

        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(0f, window.PresentationDurationSeconds);
        Assert.Equal(clip.StartTime, window.RawOriginSeconds);
        Assert.Equal(clip.StartTime, window.ClampEndClockSeconds);
    }

    [Theory]
    [InlineData(true, 4.25f, false)]
    [InlineData(false, 12f, true)]
    public void AdvancePlayback_ClampRepeatsOrStopsAtTheAuthoredClockEnd(bool repeat, float expected, bool expectedEnded)
    {
        var clip = Clip(false, Track(0.5f, 0f));
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var stop = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 11.75f);

        var actual = BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 11.75f, 0.5f, repeat, stop, out var ended);

        Assert.Equal(expected, actual);
        Assert.Equal(expectedEnded, ended);
    }

    [Fact]
    public void AdvancePlayback_AuthoredMixedRateLoopsKeepTheirUnwrappedClock()
    {
        var clip = Clip(true, Track(0.5f, 0f), Track(2f, 0f, 1));
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var stop = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 10f);

        var actual = BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 10f, 0.5f, true, stop, out var ended);

        Assert.Equal(10.5f, actual);
        Assert.False(ended);
    }

    [Fact]
    public void AdvancePlayback_DisablingRepeatFinishesTheCurrentPass()
    {
        var clip = Clip(true, Track(0.5f, 0f), Track(2f, 0f, 1));
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var stop = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 10f);

        Assert.Equal(17f, stop);
        Assert.Equal(16.5f, BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 16f, 0.5f, false, stop, out var beforeEnd));
        Assert.False(beforeEnd);
        Assert.Equal(17f, BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 16.75f, 0.5f, false, stop, out var ended));
        Assert.True(ended);
    }

    [Fact]
    public void GetPlaybackStopClock_PingPongIncludesReturnLeg()
    {
        var clip = Clip(true, Track(0.5f, 0f)) with { PingPongs = true };
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);

        Assert.Equal(20f, BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 13f));
    }

    [Fact]
    public void AdvancePlayback_NegativeFrequencyRepeatsItsCompleteClockWindow()
    {
        var clip = Clip(false, Track(-2f, 12f));
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var stop = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 4.75f);

        Assert.Equal(3.25f, BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 4.75f, 0.5f, true, stop, out var ended));
        Assert.False(ended);
    }

    private static BethesdaViewerAnimationClip Clip(
        bool loops,
        params BethesdaViewerNodeAnimationTrack[] tracks)
    {
        return new BethesdaViewerAnimationClip(
            "Clock",
            2f,
            6f,
            loops,
            tracks,
            [],
            []);
    }

    private static BethesdaViewerNodeAnimationTrack Track(
        float frequency,
        float phase,
        int nodeIndex = 0)
    {
        return new BethesdaViewerNodeAnimationTrack(
            nodeIndex,
            frequency,
            phase,
            BethesdaViewerKeyInterpolation.Linear,
            [new BethesdaViewerQuaternionKey(2f, Quaternion.Identity)],
            BethesdaViewerKeyInterpolation.Linear,
            [],
            BethesdaViewerKeyInterpolation.Linear,
            []);
    }
}