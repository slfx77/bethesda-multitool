// SPDX-License-Identifier: 0BSD

using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Opl.Ymfm;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>One bounded, fresh-state OPL2 render through the installed HMI driver data and the existing YM3812.</summary>
/// <remarks>
/// Uses capture E's documented PIT/write timing, not an invented uniform MIDI clock. The chip's own level is
/// retained: music-s3s4-fm-core-20261022/NOTES.md records that later owner ruling. No normalization or DOSBox gain.
/// Output is dual mono through the existing stereo WAV/preview sink. Native output labels the exact clock/72
/// samples as 49,716 Hz; default output resamples the exact rate to 44,100 Hz with a bounded windowed sinc.
/// </remarks>
internal sealed class FmRenderer(HmiOpl2DriverInstall install)
{
    public const int Clock = 3_579_545;
    public const int NativeWaveRate = 49_716;
    public const int DefaultRate = 44_100;
    public const int MaximumWrites = 2_000_000;
    public const double NativeRate = Clock / 72.0;
    public const double Gain = 1.0;
    private const int BlockFrames = 256;
    private const double QuietFloor = 3.1622776601683795E-05;

    public HmiOpl2DriverInstall Install { get; } = install ?? throw new ArgumentNullException(nameof(install));

    /// <summary>Renders one playback without retaining its complete PCM; the sink owns its output.</summary>
    public FmRender Render(HmiPlayback playback, bool nativeRate, IGmRenderSink sink,
        CancellationToken cancellationToken = default)
        => Render(playback, Prepare(playback, cancellationToken), nativeRate, sink, cancellationToken);

    /// <summary>Resolves bounded driver writes and timing refusals before publication opens a stage.</summary>
    public FmDriverPlan Prepare(HmiPlayback playback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playback);
        ValidateEndTick(playback.EndTick);
        cancellationToken.ThrowIfCancellationRequested();
        var driver = HmiOpl2Driver.Play(Install.Image, Install.Melodic, Install.Drum, playback.Messages,
            cancellationToken, MaximumWrites);
        var timing = OplWriteTiming.CaptureE;
        var overruns = timing.MeasureOverruns(driver.Writes);
        if (overruns.OverlappingTickPairs != 0 || overruns.LargestBurst > timing.WritesPerTimerPeriod)
        {
            throw new NotSupportedException("This FM song has overlapping driver-write bursts; the engine's busy-driver behavior is unproved.");
        }
        return new FmDriverPlan(driver.Writes, driver.Log, overruns);
    }

    /// <summary>Consumes the exact prevalidated writes, without replaying HMI or allocating whole-song PCM.</summary>
    public FmRender Render(HmiPlayback playback, FmDriverPlan driver, bool nativeRate, IGmRenderSink sink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playback);
        ValidateEndTick(playback.EndTick);
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();
        var timing = OplWriteTiming.CaptureE;

        var rate = nativeRate ? NativeRate : DefaultRate;
        var songFrames = checked((long)Math.Ceiling(timing.WriteMilliseconds(playback.EndTick, 0) * rate / 1000));
        var maximumTail = checked((long)Math.Ceiling(10 * rate));
        var quietFrames = checked((long)Math.Ceiling(.5 * rate));
        var source = new ChipStream(driver.Writes, timing, cancellationToken);
        var resampler = nativeRate ? null : new WindowedSincResampler(NativeRate, DefaultRate, source.Sample);
        var block = new float[BlockFrames];
        long frame = 0, quiet = 0, beyond = 0;
        double peak = 0, sum = 0;
        var tailEnd = GmTailEnd.Limit;
        var finished = false;
        while (!finished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var take = 0;
            while (take < block.Length && frame < songFrames + maximumTail)
            {
                var sample = nativeRate ? source.Sample(frame) : resampler!.Sample(frame);
                block[take++] = sample;
                var magnitude = Math.Abs((double)sample);
                peak = Math.Max(peak, magnitude);
                sum += 2 * sample * (double)sample;
                if (magnitude > 1) beyond += 2;
                if (frame >= songFrames)
                {
                    quiet = source.WritesComplete && magnitude < QuietFloor ? quiet + 1 : 0;
                    if (quiet >= quietFrames)
                    {
                        tailEnd = GmTailEnd.Quiet;
                        finished = true;
                    }
                }
                frame++;
                if (finished) break;
            }
            if (take != 0) sink.Write(block.AsSpan(0, take), block.AsSpan(0, take));
            if (frame >= songFrames + maximumTail) finished = true;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new FmRender(frame, songFrames, nativeRate ? NativeWaveRate : DefaultRate, tailEnd, peak, sum,
            beyond, driver.Writes.Count, source.SpacedWrites, source.GeneratedSamples, driver.Log, driver.Overruns);
    }

    internal static void ValidateEndTick(long tick)
    {
        if (tick < 0 || tick > long.MaxValue / OplWriteTiming.AccumulatorOne)
            throw new NotSupportedException("The FM playback span exceeds the exact timer arithmetic limit.");
        // The largest supported sink is PCM16 RIFF. Refuse before an out-of-range floating-point conversion.
        var frames = Math.Ceiling(OplWriteTiming.CaptureE.WriteMilliseconds(tick, 0) * DefaultRate / 1000) +
            10L * DefaultRate;
        if (frames > MusicWaveWriter.MaximumFrames(MusicSampleFormat.Pcm16))
            throw new NotSupportedException("The FM playback span exceeds the bounded WAV output limit.");
    }

    /// <summary>128-sample history covers the 64-tap kernel, with no whole-song PCM allocation.</summary>
    private sealed class ChipStream
    {
        private readonly IReadOnlyList<OplWrite> _writes;
        private readonly OplWriteTiming _timing;
        private readonly CancellationToken _token;
        private readonly Ym3812 _chip = new();
        private readonly float[] _history = new float[128];
        private int _next;
        private long _nextAt;
        private long _previousAt = -1;

        internal ChipStream(IReadOnlyList<OplWrite> writes, OplWriteTiming timing, CancellationToken token)
        {
            _writes = writes; _timing = timing; _token = token;
            _chip.Reset();
            while (_next < _writes.Count && _timing.WriteMilliseconds(_writes[_next]) <= 0) Apply(_writes[_next++]);
            Schedule();
        }

        public long GeneratedSamples { get; private set; }
        public int SpacedWrites { get; private set; }
        public bool WritesComplete => _next == _writes.Count;

        public float Sample(long index)
        {
            if (index < 0) return 0;
            if (index < GeneratedSamples - _history.Length)
                throw new InvalidOperationException("The FM resampler requested expired chip history.");
            Span<short> sample = stackalloc short[1];
            while (GeneratedSamples <= index)
            {
                if ((GeneratedSamples & 255) == 0) _token.ThrowIfCancellationRequested();
                while (_next < _writes.Count && _nextAt <= GeneratedSamples)
                {
                    Apply(_writes[_next++]);
                    _previousAt = _nextAt;
                    Schedule();
                }
                _chip.Generate(sample);
                _history[(int)(GeneratedSamples % _history.Length)] = sample[0] / 32768f;
                GeneratedSamples++;
            }
            return _history[(int)(index % _history.Length)];
        }

        private void Schedule()
        {
            if (_next == _writes.Count) return;
            var due = checked((long)Math.Ceiling(_timing.WriteMilliseconds(_writes[_next]) * NativeRate / 1000));
            _nextAt = Math.Max(due, checked(_previousAt + 1));
            if (_nextAt != due) SpacedWrites++;
        }

        private void Apply(OplWrite write)
        {
            _chip.WriteAddress(write.Register);
            _chip.WriteData(write.Value);
        }
    }
}

/// <summary>The bounded original driver output retained by one admitted export.</summary>
internal sealed record FmDriverPlan(IReadOnlyList<OplWrite> Writes, HmiOpl2DriverLog Log, OplTimingOverruns Overruns);

/// <summary>Measurements and original driver diagnostics from one FM render, before PCM clipping.</summary>
internal sealed record FmRender(long Frames, long SongFrames, int SampleRate, GmTailEnd TailEnd, double Peak,
    double SumOfSquares, long SamplesBeyondFullScale, int RegisterWrites, int SpacedWrites, long ChipSamples,
    HmiOpl2DriverLog DriverLog, OplTimingOverruns Overruns)
{
    public double SongSeconds => (double)SongFrames / SampleRate;
    public double TailSeconds => (double)(Frames - SongFrames) / SampleRate;
    public double? PeakDbfs => Peak > 0 ? 20 * Math.Log10(Peak) : null;
    public double? RmsDbfs => SumOfSquares > 0 && Frames > 0 ? 10 * Math.Log10(SumOfSquares / (Frames * 2.0)) : null;
}
