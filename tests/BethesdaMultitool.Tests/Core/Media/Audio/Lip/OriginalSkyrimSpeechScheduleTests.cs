using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Pins the independently traced original TESV clock without admitting a live actor or audio device.</summary>
public sealed class OriginalSkyrimSpeechScheduleTests
{
    /// <summary>The original integer division is rounded after the lead calculation, unlike the legacy policy.</summary>
    [Theory]
    [InlineData(-3, 0x3DCCCCCD, 0x3DCCCCCE, 100)]
    [InlineData(-6, 0x3E4CCCCD, 0x3E4CCCCE, 200)]
    [InlineData(3, 0, 0, 0)]
    public void IntegerLeadHasItsOwnFinalFloatStore(int start, int expectedBits, int legacyBits, int milliseconds)
    {
        var timeline = Grid(start, 1f);
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(timeline, 0f, TestContext.Current.CancellationToken);
        var legacy = LipSpeechSchedule.Create(timeline, 0f, TestContext.Current.CancellationToken);

        Assert.Equal(expectedBits, BitConverter.SingleToInt32Bits(schedule.LeadInSeconds));
        Assert.Equal(legacyBits, BitConverter.SingleToInt32Bits(legacy.LeadInSeconds));
        Assert.Equal(milliseconds, schedule.AudioDelayMilliseconds);
        Assert.Equal(schedule.LeadInSeconds, schedule.InitialTransitionSeconds);
        Assert.Equal(1, schedule.RowCount);
        Assert.Equal(3, schedule.KeyframeCount);
        Assert.Equal(0x3D088889,
            BitConverter.SingleToInt32Bits((float)schedule.GetKeyframeDurationSeconds(1)));
        Assert.Equal(0x3E4CCCCD,
            BitConverter.SingleToInt32Bits((float)schedule.GetKeyframeDurationSeconds(2)));
    }

    /// <summary>The x87 sum stays live until the millisecond product is stored, which can change truncation by one.</summary>
    [Fact]
    public void AudioDelayRoundsTheProductWithoutRoundingTheSumFirst()
    {
        var timeline = Grid(-1, 1f);
        var delay = BitConverter.Int32BitsToSingle(0x3BB9AF6C);
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(timeline, delay, TestContext.Current.CancellationToken);
        var legacy = LipSpeechSchedule.Create(timeline, delay, TestContext.Current.CancellationToken);

        Assert.Equal(39, schedule.AudioDelayMilliseconds);
        Assert.Equal(38, legacy.AudioDelayMilliseconds);
        Assert.Equal(0.039, schedule.GetQueueTimeSeconds(0));
        Assert.InRange(schedule.GetRowEndpointSeconds(0), 0.02766666, 0.02766668);
    }

    /// <summary>The whole negative lead delays audio; only the initial neutral transition is capped.</summary>
    [Fact]
    public void ResetRowAndTailRetainTheProvenOrdering()
    {
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(Grid(-9, 1f, 0.5f), 0f,
            TestContext.Current.CancellationToken);

        Assert.Equal(0x3E99999A, BitConverter.SingleToInt32Bits(schedule.LeadInSeconds));
        Assert.Equal(0.2f, schedule.InitialTransitionSeconds);
        Assert.Equal(300, schedule.AudioDelayMilliseconds);
        Assert.InRange(schedule.GetRowEndpointSeconds(0), -0.06666667, -0.06666665);
        Assert.InRange(schedule.GetRowEndpointSeconds(1), -0.03333334, -0.03333331);
        Assert.Equal(0f, schedule.GetKeyframeTarget(0, 0));
        Assert.Equal(1f, schedule.GetKeyframeTarget(1, 0));
        Assert.Equal(0.5f, schedule.GetKeyframeTarget(2, 0));
        Assert.Equal(0f, schedule.GetKeyframeTarget(3, 0));
        Assert.Equal((double)0.2f, schedule.GetKeyframeDurationSeconds(3));
    }

    /// <summary>Exact duration retains the native head; repeated-current merging differs from ordinary interpolation.</summary>
    [Fact]
    public void ProgressiveMergeRetainsTheHeadAtEqualityAndConsumesOnlyAfterIt()
    {
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(Grid(0, 1f), 0f,
            TestContext.Current.CancellationToken);
        var quarter = (double)BitConverter.Int32BitsToSingle(0x3D088889) / 4;
        var current = new float[LipSpeechSchedule.ChannelCount];
        var head = 0;
        var elapsed = 0d;

        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(0.25f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(0.625f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(0.90625f, current[0]);
        Assert.NotEqual(0.75f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(1f, current[0]);
        Assert.Equal(1, head);
        schedule.Advance(ref head, ref elapsed, current, 0d);
        Assert.Equal(1, head);
        schedule.Advance(ref head, ref elapsed, current, quarter);
        Assert.Equal(2, head);
        Assert.InRange(current[0], 0.95f, 0.96f);

        // Start at the reached row target to isolate the independently supplied 0.2-second neutral tail.
        head = 2;
        elapsed = 0d;
        current[0] = 1f;
        schedule.Advance(ref head, ref elapsed, current, 0.05f);
        Assert.Equal(0.75f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, 0.05f);
        Assert.Equal(0.375f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, 0.05f);
        Assert.Equal(0.09375f, current[0]);
        schedule.Advance(ref head, ref elapsed, current, 0.05f);
        Assert.Equal(0f, current[0]);
        Assert.Equal(2, head);
        schedule.Advance(ref head, ref elapsed, current, 0.05f);
        Assert.Equal(3, head);
        Assert.Equal(0d, elapsed);
    }

    /// <summary>The existing transport cursor remains deterministic across pause, rewind and source reset.</summary>
    [Fact]
    public void ExistingCursorReplaysTheOriginalPolicyWithoutDroppingRawHeadTracks()
    {
        var values = new float[2 * LipTimeline.Tracks.Count];
        values[0] = 1f;
        values[30] = -0.25f;
        values[LipTimeline.Tracks.Count] = 0.5f;
        var timeline = GridFromSamples(0, values);
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(timeline, 0f,
            TestContext.Current.CancellationToken);
        var cursor = new LipSpeechCursor(schedule, 120);
        var sample = new float[LipSpeechSchedule.ChannelCount];

        cursor.Evaluate(0.025, sample, TestContext.Current.CancellationToken);
        Assert.Equal(0.90625f, sample[0]);
        Assert.Equal(-0.453125f, sample[30]);
        Assert.Equal(-0.5f, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(-0.25f, timeline.GetValue(0, 30));
        var paused = sample.ToArray();
        cursor.Evaluate(0.025, sample, TestContext.Current.CancellationToken);
        Assert.Equal(paused, sample);
        cursor.Evaluate(0.04, sample, TestContext.Current.CancellationToken);
        cursor.Evaluate(0.025, sample, TestContext.Current.CancellationToken);
        Assert.Equal(paused, sample);
        Assert.Equal(3, cursor.CompletedSteps);
        cursor.Reset();
        cursor.Evaluate(0, sample, TestContext.Current.CancellationToken);
        Assert.All(sample, value => Assert.Equal(0f, value));
        Assert.Equal(0, cursor.CompletedSteps);
    }

    /// <summary>Only the verified nonempty grid is admitted; cancellation is observed before source work.</summary>
    [Fact]
    public void ProfileAdmissionAndCancellationRemainExplicit()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<NotSupportedException>(() =>
            LipSpeechSchedule.CreateOriginalSkyrim(LipSpeechFixture.FirstChannel(-3, 1f), 0f, token));
        Assert.Throws<NotSupportedException>(() =>
            LipSpeechSchedule.CreateOriginalSkyrim(Grid(0), 0f, token));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() =>
            LipSpeechSchedule.CreateOriginalSkyrim(Grid(-3, 1f), 0f, canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
    }

    /// <summary>Shipped Scatter 00484410 scales only modifiers14-16 before queue interpolation.</summary>
    [Fact]
    public void HeadDefaultsScaleCopiedTargetsOnceWithoutChangingSourceOrOtherChannels()
    {
        var samples = Enumerable.Repeat(.25f, 33).ToArray();
        samples[16] = 3.5f;
        samples[30] = .25f; samples[31] = -.375f; samples[32] = .125f;
        var original = samples.ToArray();
        var timeline = GridFromSamples(0, samples);
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(timeline, 0f, TestContext.Current.CancellationToken);
        Assert.Equal("skyrim-le-1.9.32-head-defaults-2.0", schedule.HeadTrackProfileId);
        Assert.Equal(original, samples);
        for (var channel = 0; channel < 30; channel++)
            Assert.Equal(original[channel], schedule.GetKeyframeTarget(1, channel));
        Assert.Equal(.5f, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(-.75f, schedule.GetKeyframeTarget(1, 31));
        Assert.Equal(.25f, schedule.GetKeyframeTarget(1, 32));
        var current = new float[33]; var head = 0; var elapsed = 0d;
        schedule.Advance(ref head, ref elapsed, current, LipSpeechSchedule.RowDurationSeconds / 4d);
        Assert.Equal(.125f, current[30]);
        Assert.Equal(-.1875f, current[31]);
        Assert.Equal(.0625f, current[32]);
        Array.Fill(samples, 0f);
        Assert.Equal(.5f, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(0f, schedule.GetKeyframeTarget(0, 30));
        Assert.Equal(0f, schedule.GetKeyframeTarget(2, 30));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.MaxValue)]
    [InlineData(2e38f)]
    [InlineData(-2e38f)]
    public void NonfiniteOrOverflowingHeadTargetsCannotProduceAPartialSchedule(float value)
    {
        var samples = new float[33]; samples[31] = value;
        var timeline = GridFromSamples(0, samples);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateOriginalSkyrim(timeline, 0f,
            TestContext.Current.CancellationToken));
        Assert.Equal(BitConverter.SingleToInt32Bits(value), BitConverter.SingleToInt32Bits(timeline.GetValue(0, 31)));
    }

    /// <summary>Creates source weights directly so the schedule oracle is independent of compressed decoding.</summary>
    private static LipTimeline Grid(int start, params float[] firstChannel)
    {
        var samples = new float[firstChannel.Length * LipTimeline.Tracks.Count];
        for (var row = 0; row < firstChannel.Length; row++)
        {
            samples[row * LipTimeline.Tracks.Count] = firstChannel[row];
        }

        return GridFromSamples(start, samples);
    }

    /// <summary>Wraps an owned complete 33-channel original Skyrim grid.</summary>
    private static LipTimeline GridFromSamples(int start, float[] samples)
    {
        var rows = samples.Length / LipTimeline.Tracks.Count;
        var body = 12 + rows * 132;
        return new LipTimeline((uint)(body + 16), body + 12, rows, start, samples, 0x0D);
    }
}
