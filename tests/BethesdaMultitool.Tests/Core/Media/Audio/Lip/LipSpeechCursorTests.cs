using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Checks the incremental cursor against the shared full-replay reference, bit for bit, and its allocation profile; not an engine oracle.</summary>
public sealed class LipSpeechCursorTests
{
    /// <summary>The documented FNV master value of fSpeechDelay.</summary>
    private const float MasterSpeechDelay = 0.17f;

    /// <summary>Six explicit cadences, from film rate to the 1 ms limit, including one that does not divide 30.</summary>
    private static readonly int[] _cadences = [24, 30, 60, 120, 144, 1000];

    /// <summary>Holds the allocation control's array so the JIT cannot stack-allocate it away.</summary>
    private object? _allocationSink;

    /// <summary>
    ///     A transport sweep with forward steps, repeats, backward seeks, positions before submission and past the end.
    ///     Every sample must equal the full replay exactly, so retained state can never hold a fractional update.
    /// </summary>
    [Fact]
    public void CursorEqualsTheFullReplayBitForBitAtSixCadences()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Varied(-5, 40, 11), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        var expected = new float[LipSpeechSchedule.ChannelCount];
        var actual = new float[LipSpeechSchedule.ChannelCount];
        foreach (var cadence in _cadences)
        {
            var cursor = new LipSpeechCursor(schedule, cadence);
            var backwardSeeks = 0;
            var previousSteps = 0L;
            foreach (var position in TransportSweep())
            {
                cursor.Evaluate(position, actual, TestContext.Current.CancellationToken);
                schedule.EvaluateByReplay(position, cadence, expected, TestContext.Current.CancellationToken);
                Assert.Equal(Bits(expected), Bits(actual));
                if (cursor.CompletedSteps < previousSteps)
                {
                    backwardSeeks++;
                }

                previousSteps = cursor.CompletedSteps;
            }

            Assert.True(backwardSeeks >= 4, $"Cadence {cadence} saw only {backwardSeeks} backward seeks.");
            Assert.Equal(cadence, cursor.UpdatesPerSecond);
            Assert.Same(schedule, cursor.Schedule);
        }
    }

    /// <summary>
    ///     Control for the comparison above: a cursor that commits the fractional step to its state gets a different
    ///     update history, which the progressive blend turns into different weights. Both samples sit inside one row
    ///     and one cadence interval, so no head consumption can erase the difference.
    /// </summary>
    [Fact]
    public void CommittingTheFractionalStepWouldDiverge()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Varied(-5, 40, 11), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        const int cadence = 120;
        const double first = 0.509;
        const double second = 0.513;
        var rowStart = schedule.GetRowEndpointSeconds(19);
        var rowEnd = schedule.GetRowEndpointSeconds(20);
        Assert.InRange(first, rowStart + 0.005, rowEnd - 0.005);
        Assert.InRange(second, rowStart + 0.005, rowEnd - 0.005);
        Assert.Equal(Math.Floor(schedule.GetQueueTimeSeconds(first) * cadence),
            Math.Floor(schedule.GetQueueTimeSeconds(second) * cadence));
        var committed = new float[LipSpeechSchedule.ChannelCount];
        var head = 0;
        var elapsed = 0d;
        schedule.Partition(first, cadence, out var steps, out var remainder);
        for (var step = 0L; step < steps; step++)
        {
            schedule.Advance(ref head, ref elapsed, committed, 1d / cadence);
        }

        schedule.Advance(ref head, ref elapsed, committed, remainder);
        schedule.Advance(ref head, ref elapsed, committed, second - first);
        var cursor = new LipSpeechCursor(schedule, cadence);
        var sample = new float[LipSpeechSchedule.ChannelCount];
        cursor.Evaluate(first, sample, TestContext.Current.CancellationToken);
        cursor.Evaluate(second, sample, TestContext.Current.CancellationToken);

        Assert.True(remainder > 0d);
        Assert.NotEqual(Bits(committed), Bits(sample));
    }

    /// <summary>A fractional sample leaves the retained state at a complete step; repeating it gives the same bits.</summary>
    [Fact]
    public void FractionalSamplesStayOutOfTheRetainedState()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Varied(-4, 20, 3), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        var cursor = new LipSpeechCursor(schedule, 60);
        var first = new float[LipSpeechSchedule.ChannelCount];
        var again = new float[LipSpeechSchedule.ChannelCount];
        var position = 0.25 + 0.3 / 60;

        cursor.Evaluate(position, first, TestContext.Current.CancellationToken);
        var steps = cursor.CompletedSteps;
        cursor.Evaluate(position, again, TestContext.Current.CancellationToken);

        Assert.Equal((long)Math.Floor(schedule.GetQueueTimeSeconds(position) * 60), steps);
        Assert.Equal(steps, cursor.CompletedSteps);
        Assert.Equal(Bits(first), Bits(again));
        cursor.Evaluate(0, again, TestContext.Current.CancellationToken);
        Assert.True(cursor.CompletedSteps < steps);
        cursor.Reset();
        Assert.Equal(0L, cursor.CompletedSteps);
        cursor.Evaluate(-1, again, TestContext.Current.CancellationToken);
        Assert.All(again, value => Assert.Equal(0f, value));
    }

    /// <summary>After warm-up, 1,800 samples (30 s of 60 Hz transport, with a backward seek) allocate nothing.</summary>
    [Fact]
    public void CursorSamplesAllocateNothing()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Varied(-5, 120, 5), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        var cursor = new LipSpeechCursor(schedule, 60);
        var sample = new float[LipSpeechSchedule.ChannelCount];
        var token = TestContext.Current.CancellationToken;
        Sweep(cursor, sample, token);
        cursor.Reset();

        var before = GC.GetAllocatedBytesForCurrentThread();
        Sweep(cursor, sample, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        // Control: the probe sees a single 33-float buffer, so a per-sample allocation could not hide.
        before = GC.GetAllocatedBytesForCurrentThread();
        _allocationSink = new float[LipSpeechSchedule.ChannelCount];
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before >= 132);
        Assert.NotNull(_allocationSink);
    }

    /// <summary>Cancellation and arguments are checked before the cursor changes state.</summary>
    [Fact]
    public void CursorChecksArgumentsAndCancellation()
    {
        var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(-5, 3), MasterSpeechDelay,
            TestContext.Current.CancellationToken);
        var cursor = new LipSpeechCursor(schedule, 60);
        var sample = new float[LipSpeechSchedule.ChannelCount];
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => cursor.Evaluate(0.5, sample, cancelled.Token));
        Assert.Equal(0L, cursor.CompletedSteps);
        Assert.Throws<ArgumentException>(() => cursor.Evaluate(double.PositiveInfinity, sample));
        Assert.Throws<ArgumentException>(() => cursor.Evaluate(0.5, new float[LipSpeechSchedule.ChannelCount - 1]));
        Assert.Throws<ArgumentNullException>(() => new LipSpeechCursor(null!, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LipSpeechCursor(schedule, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LipSpeechCursor(schedule, LipSpeechSchedule.MaximumUpdatesPerSecond + 1));
    }

    /// <summary>Forward 1/60 s steps through 25 s, one seek back to the start, then 5 s more: 1,800 samples.</summary>
    private static void Sweep(LipSpeechCursor cursor, float[] sample, CancellationToken token)
    {
        for (var index = 0; index < 1500; index++)
        {
            cursor.Evaluate(index / 60d, sample, token);
        }

        for (var index = 0; index < 300; index++)
        {
            cursor.Evaluate(index / 60d, sample, token);
        }
    }

    /// <summary>Positions in seconds of decoded audio: a forward sweep, then repeats, backward seeks and extremes.</summary>
    private static IEnumerable<double> TransportSweep()
    {
        for (var index = 0; index < 120; index++)
        {
            yield return -0.5 + index * 0.0137;
        }

        double[] jumps = [0.9, 0.25, 1.75, 1.75, -0.4, 50.0, 0.0, 0.333, 1.4999, 1.3, 2.1, 0.01, 0.0101];
        foreach (var jump in jumps)
        {
            yield return jump;
        }
    }

    /// <summary>Exact bit patterns, so negative zero and every rounding difference count.</summary>
    private static int[] Bits(float[] values) => Array.ConvertAll(values, BitConverter.SingleToInt32Bits);
}
