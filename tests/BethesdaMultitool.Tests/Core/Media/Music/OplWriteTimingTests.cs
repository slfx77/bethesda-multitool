using BethesdaMultitool.Core.Media.Music;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     <see cref="OplWriteTiming" />: the timer lattice FALL.EXE's multiplexer runs the music on (mechanism read,
///     TestOutput/daggerfall-hmi-re-verify-20261013/REPORT.md:82; rate and constants measured on capture E,
///     TestOutput/music-fm-prototype-20261022/out/driver/capture_e_timing.json). The expected times are the prototype's
///     own lattice (validate_vs_dro.py t_lattice) with those constants, printed by the package's
///     receipts/scripts/timing_pins.py (receipts/out/timing_pins.txt); each near miss is one capture E's DRO scored
///     against it: the rounded divisor 8,523, the step 56,174, a 6:7 ratio and a uniform 120 Hz clock.
/// </summary>
public sealed class OplWriteTimingTests
{
    private const double Tolerance = 1e-9;

    [Fact]
    public void Constants_AreTheReadMechanismsIntegers()
    {
        // 0x1234DC / 140 truncates to 8,522 (the rounded divisor 8,523 is the near miss); floor(120 x 65,536 / 140)
        Assert.Equal(8522, OplWriteTiming.Divisor);
        Assert.Equal(56_173, OplWriteTiming.Step);
        Assert.Equal(7.1422465307052905, OplWriteTiming.TimerPeriodMilliseconds, Tolerance);
        Assert.Equal(0.03346766942743207, OplWriteTiming.CaptureEWriteCostMilliseconds, Tolerance);
        Assert.Equal(17_096, OplWriteTiming.CaptureE.AccumulatorStart);
    }

    [Theory]
    [InlineData(-1L, -1L, -7.1422465307052905, -6.974908183568131)]
    [InlineData(0L, 0L, 0.0, 0.16733834713716034)]
    [InlineData(1L, 1L, 7.1422465307052905, 7.30958487784245)]
    [InlineData(2L, 3L, 21.426739592115872, 21.594077939253033)]
    [InlineData(6L, 7L, 49.99572571493703, 50.16306406207419)]
    [InlineData(7L, 8L, 57.137972245642324, 57.305310592779485)]
    [InlineData(120L, 140L, 999.9145142987406, 1000.0818526458778)]
    [InlineData(4886L, 5701L, 40717.94747155086, 40718.114809898)]
    [InlineData(31167L, 36362L, 259706.36834950576, 259706.5356878529)]
    public void Lattice_PlacesSongTickNAtTimerTickCeil65536NMinusA0OverStep(long songTick, long timerTick,
        double firstWrite, double sixthWrite)
    {
        var timing = OplWriteTiming.CaptureE;
        Assert.Equal(timerTick, timing.TimerTick(songTick));
        Assert.Equal(firstWrite, timing.WriteMilliseconds(songTick, 0), Tolerance);
        Assert.Equal(sixthWrite, timing.WriteMilliseconds(songTick, 5), Tolerance);
        Assert.Equal(sixthWrite,
            timing.WriteMilliseconds(new OplWrite(songTick, 5, 0xA0, 0, OplWriteCause.FrequencyA0, 0)), Tolerance);
    }

    [Fact]
    public void NearMisses_DisagreeWithTheLattice()
    {
        var timing = OplWriteTiming.CaptureE;

        // the rounded divisor 8,523: 7.1431 ms after one tick (receipts/out/timing_pins.txt)
        AssertDiffers(7.143084625815676, timing.WriteMilliseconds(1, 0));

        // the step 56,174 agrees until song tick 4,886, where it lands one timer tick early
        AssertDiffers(40710.80522502016, timing.WriteMilliseconds(4886, 0));

        // a uniform 120 Hz clock: 8.333 ms after one tick, 259,725 ms at tick 31,167
        AssertDiffers(8.333333333333334, timing.WriteMilliseconds(1, 0));
        AssertDiffers(259725.0, timing.WriteMilliseconds(31167, 0));

        // a plain 6:7 ratio (ceil(7n / 6) timer ticks): two ticks after one song tick
        AssertDiffers(14.284493061410581, timing.WriteMilliseconds(1, 0));
    }

    [Fact]
    public void Constructor_RefusesAnAccumulatorStartOutsideOneStepAndANonPositiveWriteCost()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OplWriteTiming(-1, 0.03));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OplWriteTiming(OplWriteTiming.Step, 0.03));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OplWriteTiming(0, 0.0));
        Assert.Equal(0, new OplWriteTiming(0, 0.03).TimerTick(0));
    }

    [Fact]
    public void WritesPerTimerPeriod_Is213AtCaptureE()
    {
        // floor(7.14225 / 0.0334677) = 213: a tick's write 213 (its 214th) lands at 7.12861 ms, before the next timer
        // tick's first write at 7.14225 ms, and its write 214 (its 215th) at 7.16208 ms, after it
        var timing = OplWriteTiming.CaptureE;
        Assert.Equal(213, timing.WritesPerTimerPeriod);
        Assert.Equal(7.128613588043031, timing.WriteMilliseconds(0, 213), Tolerance);
        Assert.Equal(7.162081257470462, timing.WriteMilliseconds(0, 214), Tolerance);
        Assert.True(timing.WriteMilliseconds(0, 213) < timing.WriteMilliseconds(1, 0));
        Assert.True(timing.WriteMilliseconds(0, 214) > timing.WriteMilliseconds(1, 0));
    }

    [Fact]
    public void MeasureOverruns_ATickOf214WritesStillLandsBeforeTheNextTick()
    {
        // the review's 214-write tick: its last write lands 0.014 ms before tick 1's first, so no time goes backward
        // (the near miss "more writes than fit one period overrun" would count it); the 300 boot writes are applied
        // before the first sample and count neither as a burst nor as a pair
        var overruns = OplWriteTiming.CaptureE.MeasureOverruns(Ticks((HmiOpl2Driver.BootTick, 300), (0, 214), (1, 3)));
        Assert.Equal(new OplTimingOverruns(0, 214, null), overruns);
    }

    [Fact]
    public void MeasureOverruns_ATickOf215WritesLandsAfterTheNextTicksFirst()
    {
        var timing = OplWriteTiming.CaptureE;
        var writes = Ticks((HmiOpl2Driver.BootTick, 21), (0, 215), (1, 3), (3, 2));
        Assert.True(timing.WriteMilliseconds(writes[21 + 214]) > timing.WriteMilliseconds(writes[21 + 215]));
        Assert.Equal(new OplTimingOverruns(1, 215, 0), timing.MeasureOverruns(writes));
    }

    [Fact]
    public void MeasureOverruns_ComparesWithTheNextServicedTimerTick()
    {
        // song ticks 1 and 2 are serviced two timer ticks apart (m = 1, 3), so 427 writes on tick 1 fit before tick
        // 2's first (the near miss "compare with the next timer tick" counts it) and 428 do not
        var timing = OplWriteTiming.CaptureE;
        Assert.Equal(new OplTimingOverruns(0, 427, null), timing.MeasureOverruns(Ticks((1, 427), (2, 1))));
        Assert.Equal(new OplTimingOverruns(1, 428, 1), timing.MeasureOverruns(Ticks((1, 428), (2, 1))));
        Assert.Equal(new OplTimingOverruns(0, 0, null), timing.MeasureOverruns([]));
    }

    [Fact]
    public void MeasureOverruns_RefusesWritesOutOfTickOrder()
    {
        Assert.Throws<ArgumentException>(() => OplWriteTiming.CaptureE.MeasureOverruns(Ticks((1, 2), (0, 1))));
    }

    private static void AssertDiffers(double nearMiss, double actual)
    {
        Assert.True(Math.Abs(nearMiss - actual) > Tolerance, $"the lattice gives {actual} ms, as the near miss does");
    }

    // count writes on each tick in turn, indexed within the tick as the driver indexes them
    private static List<OplWrite> Ticks(params (long Tick, int Count)[] ticks)
    {
        var writes = new List<OplWrite>();
        foreach (var (tick, count) in ticks)
        {
            for (var k = 0; k < count; k++)
            {
                writes.Add(new OplWrite(tick, k, 0xA0, 0, OplWriteCause.FrequencyA0, 0));
            }
        }

        return writes;
    }
}
