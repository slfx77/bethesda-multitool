using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Pins the documented native speech clock of Shared docs/m5-lip-clock-binding.md:56-93 on synthetic grids.</summary>
public sealed class LipSpeechScheduleTests
{
    /// <summary>The documented FNV master value of fSpeechDelay, DATA bytes 7B 14 2E 3E.</summary>
    private const float MasterSpeechDelay = 0.17f;

    /// <summary>Endpoint tolerance: the spec prints six decimals and float32 dt adds at most 1.5e-7 s over 173 rows.</summary>
    private const double EndpointTolerance = 1e-6;

    /// <summary>
    ///     The two documented pairs: A = 336/303 ms, r about 166.667/133.333 ms, and the last speech rows' endpoints
    ///     about 2.630667 s and 5.597000 s (spec lines 89-91). Each wrong reading is computed independently here and
    ///     must miss the documented value by at least 100 times the tolerance the documented reading meets.
    /// </summary>
    [Theory]
    [InlineData(-5, 124, 83, 336, 0.166667, 2.630667, true)]
    [InlineData(-4, 192, 172, 303, 0.133333, 5.597000, false)]
    public void DocumentedPairsReproduceTheSpecifiedClock(int start, int rows, int lastSpeechRow, int expectedMilliseconds,
        double expectedTransition, double expectedEndpoint, bool roundingDiscriminates)
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(start, rows), MasterSpeechDelay,
            TestContext.Current.CancellationToken);

        Assert.Equal(expectedMilliseconds, schedule.AudioDelayMilliseconds);
        Assert.InRange(schedule.InitialTransitionSeconds, expectedTransition - 1e-6, expectedTransition + 1e-6);
        Assert.Equal(schedule.LeadInSeconds, schedule.InitialTransitionSeconds);
        var endpoint = schedule.GetRowEndpointSeconds(lastSpeechRow);
        Assert.InRange(endpoint, expectedEndpoint - EndpointTolerance, expectedEndpoint + EndpointTolerance);
        Assert.Equal(rows + 2, schedule.KeyframeCount);
        Assert.Equal(rows, schedule.RowCount);
        Assert.Equal(start, schedule.StartingFrame);

        // Wrong readings, in double arithmetic, independent of the production code.
        var lead = -start;
        var dt = 1d / 30d;
        var r = lead * dt;
        var a = Math.Truncate((r + 0.17) * 1000) / 1000;
        var lead2997 = lead / 29.97;
        var fps2997 = lead2997 + (lastSpeechRow + 1) / 29.97 - Math.Truncate((lead2997 + 0.17) * 1000) / 1000;
        AssertRejected(fps2997, expectedEndpoint);
        AssertRejected(r + lastSpeechRow * dt - a, expectedEndpoint);
        AssertRejected(r + (lastSpeechRow + 1 + start) * dt - a, expectedEndpoint);
        Assert.NotEqual(expectedMilliseconds, (int)Math.Truncate((r + 0.34) * 1000));
        Assert.NotEqual(expectedMilliseconds, (int)Math.Truncate(r * 1000));
        // Rounding differs from truncation only where the fraction reaches one half: 336.667 does, 303.333 does not.
        Assert.Equal(roundingDiscriminates, expectedMilliseconds != (int)Math.Round((r + 0.17) * 1000));
    }

    /// <summary>
    ///     The independently documented audio endpoints drive actual replay weights, without using a production
    ///     endpoint helper to choose the test positions. Moving the row origin by one row must change the sample.
    /// </summary>
    [Theory]
    [InlineData(-5, 124, 83, 2.630667)]
    [InlineData(-4, 192, 172, 5.597000)]
    public void DocumentedAudioEndpointsReachTheirTargetsInReplay(int start, int rows, int targetRow,
        double documentedEndpoint)
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.WithSample(start, rows, targetRow, 0, 1f),
            MasterSpeechDelay, TestContext.Current.CancellationToken);
        var sample = new float[LipSpeechSchedule.ChannelCount];

        schedule.EvaluateByReplay(documentedEndpoint + EndpointTolerance, 120, sample,
            TestContext.Current.CancellationToken);
        Assert.InRange(sample[0], 0.9999f, 1f);
        // The preceding endpoint has no active target. A row-start origin would incorrectly drive this sample.
        schedule.EvaluateByReplay(documentedEndpoint - 1d / 30d - EndpointTolerance, 120, sample,
            TestContext.Current.CancellationToken);
        Assert.Equal(0f, sample[0]);
    }

    /// <summary>A lead longer than 0.2 s still delays the audio by all of it, but the neutral transition is capped.</summary>
    [Fact]
    public void InitialTransitionIsCappedAtTwoTenthsOfASecond()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.FirstChannel(-9, 1f, 1f), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        Span<float> sample = stackalloc float[LipSpeechSchedule.ChannelCount];

        Assert.Equal(0.2f, schedule.InitialTransitionSeconds);
        Assert.Equal(470, schedule.AudioDelayMilliseconds);
        Assert.InRange(schedule.GetRowEndpointSeconds(0), -0.236667 - EndpointTolerance, -0.236667 + EndpointTolerance);
        // Control: an uncapped transition (r = q = 0.3 s) would put row 0's endpoint 0.1 s later.
        AssertRejected(0.3 + 1d / 30d - 0.47, -0.236667);
        // Half a row after the capped transition, row 0 is blending in; an uncapped 0.3 s hold would still read zero.
        schedule.EvaluateByReplay(0.2 + 0.5 / 30 - schedule.AudioDelaySeconds, 120, sample,
            TestContext.Current.CancellationToken);
        Assert.InRange(sample[0], 0.01f, 0.99f);
    }

    /// <summary>The millisecond truncation is single-precision: 0.009f * 1000 rounds to 9 before it truncates.</summary>
    [Fact]
    public void AudioDelayTruncatesTheSinglePrecisionProduct()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(0, 1), 0.009f, TestContext.Current.CancellationToken);

        Assert.Equal(9, schedule.AudioDelayMilliseconds);
        // Control: the same float evaluated in double precision is 8.9999996..., which truncates to 8.
        Assert.Equal(8, (int)Math.Truncate((double)0.009f * 1000d));
        var atStart = LipSpeechSchedule.Create(LipSpeechFixture.Blank(3, 1), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        Assert.Equal(0f, atStart.LeadInSeconds);
        Assert.Equal(0f, atStart.InitialTransitionSeconds);
        Assert.Equal(170, atStart.AudioDelayMilliseconds);
        Assert.Equal(0.17, atStart.AudioDelaySeconds);
    }

    /// <summary>
    ///     The documented progressive blend: three quarter-duration updates reach 0.90625 and one three-quarter update
    ///     reaches 0.75 (spec lines 67-73); a head is consumed exactly when its whole duration has elapsed.
    /// </summary>
    [Fact]
    public void ProgressiveBlendMatchesTheDocumentedQuarterUpdates()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.FirstChannel(0, 1f), 0f, TestContext.Current.CancellationToken);
        var quarter = schedule.GetKeyframeDurationSeconds(1) / 4;
        var current = new float[LipSpeechSchedule.ChannelCount];
        var head = 0;
        var elapsed = 0d;

        Assert.Equal(0d, schedule.GetKeyframeDurationSeconds(0));
        Assert.Equal((double)LipSpeechSchedule.RowDurationSeconds, schedule.GetKeyframeDurationSeconds(1));
        Assert.Equal((double)LipSpeechSchedule.NeutralTailSeconds, schedule.GetKeyframeDurationSeconds(2));
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(0.25f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(0.625f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        // Control: ordinary interpolation at three quarters reads 0.75, the single-update value below.
        Assert.Equal(0.90625f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(1f, current[0]);
        Assert.Equal(2, head);

        var single = new float[LipSpeechSchedule.ChannelCount];
        head = 0;
        elapsed = 0d;
        schedule.Advance(ref head, ref elapsed, single, 3 * quarter);
        Assert.Equal(0.75f, single[0]);

        // Also pin the public replay surface from independent cadence/position constants. These checks do not
        // derive their sample positions or expected weights from the schedule or from the cursor's shared Advance.
        schedule.EvaluateByReplay(0.025, 120, current, TestContext.Current.CancellationToken);
        Assert.InRange(current[0], 0.906249f, 0.906251f);
        schedule.EvaluateByReplay(0.025, 40, single, TestContext.Current.CancellationToken);
        Assert.InRange(single[0], 0.749999f, 0.750001f);
    }

    /// <summary>Row j's target is reached at its end, r + (j + 1) * dt - A, not at its start or at its frame number.</summary>
    [Fact]
    public void RowTargetsAreReachedAtTheirEndpoints()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.FirstChannel(-5, 0.2f, 0.4f, 0.4f, 0.9f), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        Span<float> sample = stackalloc float[LipSpeechSchedule.ChannelCount];
        var rowZeroEnd = schedule.GetRowEndpointSeconds(0);
        var rowOneEnd = schedule.GetRowEndpointSeconds(1);

        schedule.EvaluateByReplay(rowOneEnd + 1e-10, 60, sample, TestContext.Current.CancellationToken);
        Assert.Equal(0.4f, sample[0]);
        schedule.EvaluateByReplay(rowZeroEnd + 1e-10, 60, sample, TestContext.Current.CancellationToken);
        Assert.Equal(0.2f, sample[0]);
        // Control: a row-start reading would already hold 0.4 halfway through row 1.
        schedule.EvaluateByReplay((rowZeroEnd + rowOneEnd) / 2, 60, sample, TestContext.Current.CancellationToken);
        Assert.InRange(sample[0], 0.2001f, 0.3999f);
        Assert.Equal(schedule.InitialTransitionSeconds + 2d * LipSpeechSchedule.RowDurationSeconds,
            schedule.GetQueueTimeSeconds(rowOneEnd), 12);
    }

    /// <summary>Before submission the face is neutral; after the 0.2 s tail it is neutral again, and stays so.</summary>
    [Fact]
    public void QueueStartsAndEndsNeutral()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Varied(-5, 12, 7), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        Span<float> sample = stackalloc float[LipSpeechSchedule.ChannelCount];
        var end = schedule.QueueDurationSeconds - schedule.AudioDelaySeconds;

        foreach (var position in new[] { -10d, -schedule.AudioDelaySeconds, end + 1e-6, end + 0.5, 1e6 })
        {
            sample.Fill(float.NaN);
            schedule.EvaluateByReplay(position, 60, sample, TestContext.Current.CancellationToken);
            foreach (var value in sample)
            {
                Assert.Equal(0f, value);
            }
        }

        Assert.Equal(0.2f, (float)schedule.GetKeyframeDurationSeconds(schedule.KeyframeCount - 1));
        Assert.Equal(0f, schedule.GetKeyframeTarget(schedule.KeyframeCount - 1, 0));
        Assert.Equal(0f, schedule.GetKeyframeTarget(0, 0));
        schedule.EvaluateByReplay(end - 0.1, 60, sample, TestContext.Current.CancellationToken);
        Assert.Contains(sample.ToArray(), value => Math.Abs(value) > 0f);
    }

    /// <summary>Sources the engine would treat differently from this single queue are refused, never reshaped.</summary>
    [Fact]
    public void AdmissionRefusesOutOfProfileSources()
    {
        var token = TestContext.Current.CancellationToken;
        var boundary = LipSpeechFixture.FirstChannel(-5, 0f, 1f);

        var rejected = Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(
            LipSpeechFixture.FirstChannel(-5, 0.5f, 1.25f), MasterSpeechDelay, token));
        Assert.Contains("row 1", rejected.Message, StringComparison.Ordinal);
        Assert.Contains("Aah", rejected.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(
            LipSpeechFixture.WithSample(-5, 1, 0, 15, -0.25f), MasterSpeechDelay, token));
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(
            LipSpeechFixture.WithSample(-5, 2, 1, 20, float.MaxValue), MasterSpeechDelay, token));
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(
            LipSpeechFixture.WithSample(-5, 1, 0, 32, -float.MaxValue), MasterSpeechDelay, token));
        Assert.Equal(1f, LipSpeechSchedule.Create(boundary, MasterSpeechDelay, token).GetKeyframeTarget(2, 0));
        var signed = LipSpeechSchedule.Create(LipSpeechFixture.WithSample(-5, 1, 0, 30, -0.125f), MasterSpeechDelay, token);
        Assert.Equal(-0.125f, signed.GetKeyframeTarget(1, 30));
        var large = LipSpeechSchedule.Create(LipSpeechFixture.WithSample(-5, 1, 0, 16, 3.5f), MasterSpeechDelay, token);
        Assert.Equal(3.5f, large.GetKeyframeTarget(1, 16));
        Assert.Throws<ArgumentNullException>(() => LipSpeechSchedule.Create(null!, MasterSpeechDelay, token));
        foreach (var delay in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => LipSpeechSchedule.Create(boundary, delay, token));
        }
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(boundary, -0.01f, token));
    }

    /// <summary>The schedule copies the grid: later writes to the timeline's array do not change it.</summary>
    [Fact]
    public void ScheduleOwnsACopyOfTheSourceGrid()
    {
        var samples = new float[2 * LipSpeechFixture.Channels];
        samples[0] = 0.5f;
        var timeline = LipSpeechFixture.Wrap(-5, samples);
        var schedule = LipSpeechSchedule.Create(timeline, MasterSpeechDelay, TestContext.Current.CancellationToken);

        samples[0] = 0.75f;

        Assert.Equal(0.75f, timeline.GetValue(0, 0));
        Assert.Equal(0.5f, schedule.GetKeyframeTarget(1, 0));
    }

    /// <summary>Cancellation, cadence, position and destination arguments are checked before any work.</summary>
    [Fact]
    public void ArgumentsAndCancellationAreChecked()
    {
        var timeline = LipSpeechFixture.Blank(-5, 3);
        var schedule = LipSpeechSchedule.Create(timeline, MasterSpeechDelay, TestContext.Current.CancellationToken);
        var sample = new float[LipSpeechSchedule.ChannelCount];
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => LipSpeechSchedule.Create(timeline, MasterSpeechDelay, cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => schedule.EvaluateByReplay(0.5, 60, sample, cancelled.Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => schedule.EvaluateByReplay(0.5, 0, sample));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            schedule.EvaluateByReplay(0.5, LipSpeechSchedule.MaximumUpdatesPerSecond + 1, sample));
        Assert.Throws<ArgumentException>(() => schedule.EvaluateByReplay(double.NaN, 60, sample));
        Assert.Throws<ArgumentException>(() =>
            schedule.EvaluateByReplay(0.5, 60, new float[LipSpeechSchedule.ChannelCount - 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => schedule.GetRowEndpointSeconds(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => schedule.GetKeyframeTarget(0, LipSpeechSchedule.ChannelCount));
        Assert.Throws<ArgumentOutOfRangeException>(() => schedule.GetKeyframeDurationSeconds(schedule.KeyframeCount));
    }

    /// <summary>
    ///     FO3-IDENTITY C8 and D-5: Fallout3.exe and FNV start actor speech at trunc(float32((q + d) x 1000)) formed in
    ///     x87 (fld q, fadd d, fmul 1000, fstp float). Over the retail lead range (signed starting frames down to -37,
    ///     docs/formats/lip-fo3-fnv.md) at the shipped fSpeechDelay 0.17f, q + d needs at most 28 significant bits and the
    ///     product at most 38, so the binary64 form is exact at 53 and 64 bits and equals this schedule's float32 form on
    ///     every lead; the float32 form is also the engine's at precision 24.
    /// </summary>
    [Fact]
    public void AudioDelay_RetailLeadRangeIsPrecisionIndependent()
    {
        for (var start = 0; start >= -37; start--)
        {
            var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(start, 1), MasterSpeechDelay,
                TestContext.Current.CancellationToken);

            Assert.Equal(Float32Delay(-start, MasterSpeechDelay), schedule.AudioDelayMilliseconds);
            Assert.Equal(Binary64Delay(-start, MasterSpeechDelay), schedule.AudioDelayMilliseconds);
        }
    }

    /// <summary>
    ///     The two forms first differ at lead 960 (D-5; also 966 and 975 below 1,000): the schedule keeps the float32
    ///     form, 32,169 ms, where the x87 form at 53 or 64 bits gives 32,170. This pins BMT's stated approximation, not an
    ///     engine fact (whether D3D9 leaves the x87 at 24 bits is Open); no retail line has such a lead.
    /// </summary>
    [Fact]
    public void AudioDelay_KeepsTheFloat32FormAtTheFirstDisagreement()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(-960, 1), MasterSpeechDelay,
            TestContext.Current.CancellationToken);

        Assert.Equal(32169, schedule.AudioDelayMilliseconds);
        Assert.Equal(32169, Float32Delay(960, MasterSpeechDelay));
        Assert.Equal(32170, Binary64Delay(960, MasterSpeechDelay));
        for (var lead = 0; lead < 960; lead++)
        {
            Assert.Equal(Float32Delay(lead, MasterSpeechDelay), Binary64Delay(lead, MasterSpeechDelay));
        }
    }

    /// <summary>trunc(float32(float32(q + d) x 1000f)), q = float32(lead x float32(1/30)): this schedule's form.</summary>
    private static int Float32Delay(int lead, float delay)
    {
        var q = (float)lead * (1f / 30f);
        return (int)((float)(q + delay) * 1000f);
    }

    /// <summary>trunc(float32(((double)q + (double)d) x 1000.0)): the actors' x87 form at 53 bits.</summary>
    private static int Binary64Delay(int lead, float delay)
    {
        var q = (float)lead * (1f / 30f);
        return (int)(float)(((double)q + delay) * 1000d);
    }

    /// <summary>Requires a wrong reading to miss the documented value by at least 100 times the accepted tolerance.</summary>
    private static void AssertRejected(double wrongReading, double documented)
    {
        Assert.True(Math.Abs(wrongReading - documented) > 100 * EndpointTolerance,
            $"The wrong reading {wrongReading:R} lies within 100x tolerance of the documented {documented:R}.");
    }
}
