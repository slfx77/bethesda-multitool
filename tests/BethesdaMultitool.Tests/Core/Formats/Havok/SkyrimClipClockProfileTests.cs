// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Synthetic discriminators for the statically traced SSE clock and its playback integration.</summary>
public sealed class SkyrimClipClockProfileTests
{
    /// <summary>
    /// The ten-update expectations come from clock-rounding-example.json's synthetic instruction arithmetic,
    /// not an observed original runtime. They distinguish the profiles through the actual playback constructor.
    /// </summary>
    [Fact]
    public void PlaybackRetainsDifferentExecutableRoundingAndPresentationLengths()
    {
        var token = TestContext.Current.CancellationToken;
        var definition = MixedDefinition(new ClockSamplesNode());
        Assert.Equal(0.16433335840702057f, definition.PresentationDuration);
        var playback = definition.CreatePlayback(token);
        for (var step = 0; step < 10; step++)
        {
            playback.Advance(0.01666666753590107f, token);
        }
        Assert.Equal(0x3e1e0989, BitConverter.SingleToInt32Bits(playback.CurrentSample.Floats[0]));
        Assert.Equal(0x3e1e0988, BitConverter.SingleToInt32Bits(playback.CurrentSample.Floats[1]));
    }

    /// <summary>SSE's strict greater-than comparison preserves the endpoint, and reset retains the authored crop.</summary>
    [Fact]
    public void SseExactEndpointSurvivesZeroThenWrapsOnPositiveUpdate()
    {
        var clock = new OriginalSkyrimLoopingClipClock(2, .25f, .25f, SkyrimClipClockProfile.SkyrimSpecialEdition);
        clock.Advance(1.5f);
        Assert.Equal(1.75f, clock.LocalTime);
        clock.Advance(0);
        Assert.Equal(1.75f, clock.LocalTime);
        clock.Advance(.25f);
        Assert.Equal(.5f, clock.LocalTime);
        clock.Reset();
        Assert.Equal(.25f, clock.LocalTime);
    }

    /// <summary>Fresh zero counters and maxCycles=2 admit one wrap but clamp a single update reaching two cycles.</summary>
    /// <param name="delta">One explicit update from the crop boundary.</param>
    /// <param name="expected">Source-local sample coordinate after that update.</param>
    [Theory]
    [InlineData(1.75f, .5f)]
    [InlineData(3f, 1.75f)]
    [InlineData(3.25f, 1.75f)]
    public void SseSingleUpdateDistinguishesWrapFromCycleClamp(float delta, float expected)
    {
        var clock = new OriginalSkyrimLoopingClipClock(2, .25f, .25f, SkyrimClipClockProfile.SkyrimSpecialEdition);
        clock.Advance(delta);
        Assert.Equal(expected, clock.LocalTime);
    }

    /// <summary>The largest float below 2^31 is valid; the rounded 2^31 quotient is refused without committing.</summary>
    [Fact]
    public void SsePreviewAndSignedCycleBoundaryDoNotMutateState()
    {
        var clock = new OriginalSkyrimLoopingClipClock(1, 0, 0, SkyrimClipClockProfile.SkyrimSpecialEdition);
        Assert.Equal(1f, clock.PreviewAdvance(2147483520f));
        Assert.Equal(0f, clock.LocalTime);
        Assert.Throws<NotSupportedException>(() => clock.Advance(2147483648f));
        Assert.Equal(0f, clock.LocalTime);
        clock.Advance(2147483520f);
        Assert.Equal(1f, clock.LocalTime);
    }

    /// <summary>Finite inputs can overflow SSE's intermediate add; the last published source time survives.</summary>
    [Fact]
    public void SseRelativeTimeOverflowDoesNotCommit()
    {
        var clock = new OriginalSkyrimLoopingClipClock(float.MaxValue, 0, 0, SkyrimClipClockProfile.SkyrimSpecialEdition);
        clock.Advance(float.MaxValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(float.MaxValue));
        Assert.Equal(float.MaxValue, clock.LocalTime);
    }

    /// <summary>Cancellation during composition leaves both selected clocks unpublished and does not affect another playback.</summary>
    [Fact]
    public void CanceledCompositionKeepsIndependentProfileClocksAtTheirPreviousTimes()
    {
        var token = TestContext.Current.CancellationToken;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var definition = MixedDefinition(new ClockSamplesNode(cancellation));
        var playback = definition.CreatePlayback(token);
        var independent = definition.CreatePlayback(token);
        for (var step = 0; step < 9; step++)
        {
            playback.Advance(0.01666666753590107f, token);
        }
        var previous = playback.CurrentSample;
        var elapsed = playback.ElapsedSeconds;
        Assert.False(cancellation.IsCancellationRequested);
        Assert.Throws<OperationCanceledException>(() => playback.Advance(0.01666666753590107f, cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Same(previous, playback.CurrentSample);
        Assert.Equal(elapsed, playback.ElapsedSeconds);
        Assert.Equal(9, playback.Revision);
        Assert.Equal(0, independent.Revision);
        Assert.Equal(0.15199999511241913f, independent.CurrentSample.Floats[0]);
        Assert.Equal(0.15199999511241913f, independent.CurrentSample.Floats[1]);

        // Retry is the tenth committed update, not an eleventh update after a hidden clock mutation.
        playback.Advance(0.01666666753590107f, token);
        Assert.Equal(10, playback.Revision);
        Assert.Equal(0x3e1e0989, BitConverter.SingleToInt32Bits(playback.CurrentSample.Floats[0]));
        Assert.Equal(0x3e1e0988, BitConverter.SingleToInt32Bits(playback.CurrentSample.Floats[1]));
    }

    /// <summary>Builds one default LE leaf and one explicit SSE leaf with identical authored intervals.</summary>
    /// <param name="node">Synthetic operation exposing the staged source times as finite float tracks.</param>
    /// <returns>An immutable definition exercising the real clock construction and commit path.</returns>
    private static OriginalSkyrimPoseDefinition MixedDefinition(OriginalSkyrimPoseDefinition.Node node) =>
        new([node],
            [new(0.3333333432674408f, 0.15199999511241913f, 0.017000000923871994f),
             new(0.3333333432674408f, 0.15199999511241913f, 0.017000000923871994f,
                 ClockProfile: SkyrimClipClockProfile.SkyrimSpecialEdition)],
            0, float.PositiveInfinity, [], []);

    /// <summary>Exposes staged clock samples and cancels only an update carrying the designated injection token.</summary>
    /// <param name="CancelAfterSampling">Borrowed test-owned cancellation source; no resource ownership is transferred.</param>
    private sealed record ClockSamplesNode(CancellationTokenSource? CancelAfterSampling = null) : OriginalSkyrimPoseDefinition.Node
    {
        /// <inheritdoc />
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken)
        {
            var sample = new Havok2010SplineSample([], [localTimes[0], localTimes[1]]);
            if (CancelAfterSampling is { } cancellation && cancellationToken == cancellation.Token)
            {
                cancellation.Cancel();
            }
            return sample;
        }
    }
}
