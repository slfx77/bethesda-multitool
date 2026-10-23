namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     When each <see cref="HmiOpl2Driver" /> register write reaches the chip, as the game's timer runs the music: the
///     engine-faithful default for a render (owner ruling: engine-faithful always). Read and measured
///     (TestOutput/music-fm-prototype-20261022, validate_vs_dro.txt section 5 and out/driver/capture_e_timing.json):
///     <list type="bullet">
///         <item>
///             <b>Mechanism</b> [Read: TestOutput/daggerfall-hmi-re-verify-20261013/REPORT.md:82]: FALL.EXE's 16-slot
///             timer multiplexer (<c>sub_9e2bb</c>) programs the PIT with the divisor 0x1234DC / rate in integer
///             arithmetic (0x9E343) and runs each callback from a 16.16 accumulator (0x9E3DD..0x9E431); the music
///             callback is registered at 120 Hz (<c>sub_a27a0</c>).
///         </item>
///         <item>
///             <b>Lattice</b> [Measured on capture E]: the PIT runs at 140 Hz, divisor 8,522 (1,193,182 / 8,522 =
///             140.012 Hz; the rounded 8,523 is the near miss), and the accumulator steps floor(120 x 65,536 / 140) =
///             56,173 per timer tick, so song tick n is serviced at timer tick m(n) = ceil((65,536 n - a0) / 56,173).
///             Which registration sets the PIT to 140 Hz is [Open] (the read registrations are 120, 90 and 1,500 Hz).
///         </item>
///         <item>
///             <b>Writes within a tick</b> [Read: fmmidi.com 0x1D64..0x1D9D, report 1.11]: the driver's only port
///             writer does an address OUT, status reads, a data OUT and status reads, nothing else pacing it, so every
///             write costs the same time w and write k of a tick lands at P m(n) + k w, P = 8,522 x 1,000 /
///             1,193,182 ms.
///         </item>
///         <item>
///             <b>Constants</b> [Measured on capture E, DOSBox-X at fixed cycles]: a0 = 17,096 (fitted on the first
///             259 s; the whole capture admits 17,092 to 17,117) and w = 3,164 / 94,539 ms = 33.47 us (the first 259
///             s's per-tick span ratio; every w from 25 to 38 us keeps all 52,552 capture writes within 1 ms, and w
///             also depends on the kill's five repetitions, which the capture cannot see). With them every capture
///             write lands within 1 ms of the DRO, out of sample too (16,360 of 16,360 after 259 s). On real hardware
///             w is [Open].
///         </item>
///         <item>
///             <b>A tick that outlasts the timer</b> [Open; capture_e_timing.json lists it]: 213 write costs fit one
///             timer period (<see cref="WritesPerTimerPeriod" />). A tick of 214 writes is still writing when the next
///             timer tick comes, but its last write lands before it (at 7.1286 of 7.1422 ms); from 215 writes its last
///             writes land at or after the first write of the next serviced tick when that is one timer tick later (428
///             when two), and the times this class gives go BACKWARD there. What the game does then was never read:
///             FALL.EXE's timer may re-enter while the driver still writes, and fn0 discards a message while it is busy
///             (0x6A9..0x6B7, report 1.12), which may be what lost capture E's five ticks. No serialization rule is
///             invented here: the times are reported as computed, and <see cref="MeasureOverruns" /> counts the tick
///             pairs for the render's receipt. FMOVER_S has none (its largest tick is 183 writes); 4 of the 59 FM-class
///             songs have one or more (15FM 1, 29FM 3, FGOOD 1, FM_SUNNY 2, once through at master 127), the largest
///             tick 268 writes (FM_SUNNY); over all 131 MIDI.BSA songs played on A002, 10 songs, the largest tick 343
///             writes (OVERLONG, a General MIDI song, with no overlapping pair).
///         </item>
///     </list>
///     Times are in milliseconds from the PIT tick that services song tick 0 (m(0) = 0 for 0 &lt;= a0 &lt;
///     56,173). The driver's init writes (<see cref="HmiOpl2Driver.BootTick" />) land one timer tick earlier, at a
///     negative time: a renderer applies every write at or before 0 before its first sample.
/// </summary>
internal sealed class OplWriteTiming
{
    /// <summary>The PIT's input clock (Hz).</summary>
    public const int PitClockHz = 1_193_182;

    /// <summary>FALL.EXE's multiplexer divides this by a registered rate for the PIT divisor (0x9E343).</summary>
    public const int PitDividend = 0x1234DC;

    /// <summary>The rate the PIT ran at in capture E (Hz) [Measured].</summary>
    public const int TimerRateHz = 140;

    /// <summary>The music callback's registered rate (Hz), one song tick per call [Read: sub_a27a0].</summary>
    public const int MusicRateHz = 120;

    /// <summary>One song tick in the 16.16 accumulator.</summary>
    public const long AccumulatorOne = 65_536;

    /// <summary>The PIT divisor: 0x1234DC / 140 in integer arithmetic = 8,522.</summary>
    public const int Divisor = PitDividend / TimerRateHz;

    /// <summary>The accumulator's step per timer tick: floor(120 x 65,536 / 140) = 56,173.</summary>
    public const long Step = MusicRateHz * AccumulatorOne / TimerRateHz;

    /// <summary>Capture E's accumulator phase a0 [Measured: fitted on its first 259 s].</summary>
    public const long CaptureEAccumulatorStart = 17_096;

    /// <summary>Capture E's cost of one driver write, in ms [Measured: 3,164 ms over 94,539 writes].</summary>
    public const double CaptureEWriteCostMilliseconds = 3_164.0 / 94_539.0;

    /// <summary>The timer period P in ms: 8,522 x 1,000 / 1,193,182.</summary>
    public const double TimerPeriodMilliseconds = Divisor * 1000.0 / PitClockHz;

    /// <summary>What the receipt states about the constants' scope.</summary>
    public const string Scope =
        "capture E's timer lattice (DOSBox-X at fixed cycles): divisor 0x1234DC / 140 = 8,522 [Read mechanism, " +
        "Measured rate], step 56,173, a0 17,096 and w 33.47 us [Measured]; the 140 Hz registrant and w on real " +
        "hardware [Open]";

    /// <summary>A timing with an accumulator phase and a write cost.</summary>
    public OplWriteTiming(long accumulatorStart, double writeCostMilliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(accumulatorStart);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(accumulatorStart, Step);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(writeCostMilliseconds);
        AccumulatorStart = accumulatorStart;
        WriteCostMilliseconds = writeCostMilliseconds;
    }

    /// <summary>The engine-faithful default: capture E's lattice and write cost.</summary>
    public static OplWriteTiming CaptureE { get; } =
        new(CaptureEAccumulatorStart, CaptureEWriteCostMilliseconds);

    /// <summary>The accumulator's phase a0.</summary>
    public long AccumulatorStart { get; }

    /// <summary>The cost w of one driver write (ms).</summary>
    public double WriteCostMilliseconds { get; }

    /// <summary>The write costs that fit one timer period, floor(P / w): 213 at capture E's w.</summary>
    public int WritesPerTimerPeriod => (int)Math.Floor(TimerPeriodMilliseconds / WriteCostMilliseconds);

    /// <summary>The timer tick m(n) = ceil((65,536 n - a0) / 56,173) that services song tick n.</summary>
    public long TimerTick(long songTick)
    {
        return CeilingDivide(AccumulatorOne * songTick - AccumulatorStart, Step);
    }

    /// <summary>
    ///     The time (ms) write <paramref name="indexInTick" /> of song tick <paramref name="songTick" /> lands.
    /// </summary>
    public double WriteMilliseconds(long songTick, int indexInTick)
    {
        return TimerPeriodMilliseconds * TimerTick(songTick) + indexInTick * WriteCostMilliseconds;
    }

    /// <summary>The time (ms) <paramref name="write" /> lands.</summary>
    public double WriteMilliseconds(OplWrite write)
    {
        return WriteMilliseconds(write.Tick, write.IndexInTick);
    }

    /// <summary>
    ///     Where a driver run's ticks outlast the timer under this timing (the [Open] item above): the pairs of
    ///     consecutive written song ticks whose earlier tick's last write lands at or after the later tick's first
    ///     write, the first such tick and the largest burst (writes in one song tick). The boot writes
    ///     (<see cref="HmiOpl2Driver.BootTick" />) are applied before the first sample and are not counted. The writes
    ///     must come in tick order, as <see cref="HmiOpl2Driver.Writes" /> holds them.
    /// </summary>
    public OplTimingOverruns MeasureOverruns(IReadOnlyList<OplWrite> writes)
    {
        var pairs = 0;
        var largest = 0;
        long? first = null;
        long previousTick = HmiOpl2Driver.BootTick;
        var previousCount = 0;
        var index = 0;
        while (index < writes.Count)
        {
            var tick = writes[index].Tick;
            var count = 0;
            while (index < writes.Count && writes[index].Tick == tick)
            {
                count++;
                index++;
            }

            if (index < writes.Count && writes[index].Tick < tick)
            {
                throw new ArgumentException("The writes are not in tick order.", nameof(writes));
            }

            if (tick < 0)
            {
                continue;
            }

            largest = Math.Max(largest, count);
            if (previousCount > 0 && WriteMilliseconds(previousTick, previousCount - 1) >= WriteMilliseconds(tick, 0))
            {
                pairs++;
                first ??= previousTick;
            }

            previousTick = tick;
            previousCount = count;
        }

        return new OplTimingOverruns(pairs, largest, first);
    }

    // ceil(numerator / denominator) for a positive denominator (division truncates toward zero)
    private static long CeilingDivide(long numerator, long denominator)
    {
        var quotient = Math.DivRem(numerator, denominator, out var remainder);
        return remainder > 0 ? quotient + 1 : quotient;
    }
}
