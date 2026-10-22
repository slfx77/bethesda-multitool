using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The General MIDI renderer contract (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3, S2): the
///     messages FALL.EXE's player hands the MIDI driver (<see cref="HmiPlayback.Messages" />, the Init phase first) in,
///     float stereo at <see cref="SampleRate" /> out, through the General MIDI device's input stage
///     (<see cref="GmDeviceStage" />). The rules are the contract's, so a synthesizer (MeltySynth, owner decision D1 and
///     C11-A; FluidSynth would be C11-B) supplies only its device (<see cref="CreateDevice" />) and its description:
///     <list type="bullet">
///         <item>
///             <b>One stream.</b> The messages play in the order the .mid writer merges them (tick, phase, play order,
///             place; <see cref="HmiMidiConverter" />): the render and the file hear the same stream, and no renderer
///             reads a .mid.
///         </item>
///         <item>
///             <b>Timing.</b> A message at tick t of the HMI timer (<see cref="TicksPerSecond" />, 120 Hz) belongs at
///             frame round(t x 367.5), half up (<see cref="TicksToFrames" />). The device renders
///             <see cref="BlockFrames" />-frame blocks ahead, so a message takes effect at the first block that starts at
///             or after its frame: up to 63 frames (1.43 ms) late, never early.
///         </item>
///         <item>
///             <b>Span.</b> The song runs to the play's stop tick (<see cref="HmiPlayback.EndTick" />: once through, the
///             first loop end); its release tail then runs until <see cref="QuietFrames" /> frames (0.5 s) in a row stay
///             below <see cref="QuietFloorDbfs" /> in both channels, or for <see cref="MaximumTailFrames" /> frames
///             (10 s) at most (<see cref="GmTailEnd" />).
///         </item>
///         <item>
///             <b>Level.</b> One fixed master gain per synthesizer, stated with its provenance
///             (<see cref="GmRendererDescription" />); nothing is normalized or limited. A sample beyond full scale is
///             counted (<see cref="GmRender.SamplesBeyondFullScale" />) and left as it is: the PCM writer clips it and
///             counts that too, the float writer keeps it.
///         </item>
///         <item>
///             <b>What a synthesizer does with it.</b> The voices sounding after each block (their peak, and whether it
///             reached the synthesizer's limit, where it steals voices), and the notes struck again while held on their
///             channel (<see cref="GmRender.RestruckNotes" />), which synthesizers treat differently.
///         </item>
///     </list>
///     Every call drives a fresh device, the synthesizer as it powers on, so a render depends on its messages alone and
///     two runs of the same build on the same platform write the same bytes (the synthesizer's arithmetic comes from
///     the platform's math library, which may round a sample differently on another one); calls may run on several
///     threads at once.
/// </summary>
internal abstract class GmRenderer
{
    /// <summary>The output rate (Hz).</summary>
    public const int SampleRate = 44_100;

    /// <summary>The output channels (stereo).</summary>
    public const int Channels = 2;

    /// <summary>The frames the device renders at once; a message takes effect at a block's first frame.</summary>
    public const int BlockFrames = 64;

    /// <summary>The rate of the messages' ticks: the 120 Hz HMI timer every shipped song declares.</summary>
    public const int TicksPerSecond = HmiMidiConverter.SupportedTimerRateHz;

    /// <summary>The level below which the release tail counts as quiet, in both channels (dBFS).</summary>
    public const double QuietFloorDbfs = -90;

    /// <summary>The quiet frames in a row that end the release tail (0.5 s).</summary>
    public const int QuietFrames = SampleRate / 2;

    /// <summary>The longest release tail (10 s).</summary>
    public const int MaximumTailFrames = 10 * SampleRate;

    /// <summary>Blocks between two cancellation checks (about 0.37 s of audio).</summary>
    private const int CancellationCheckBlocks = 256;

    /// <summary>The quiet floor as a sample magnitude: 10^(-90/20).</summary>
    private const double QuietFloor = 3.1622776601683795E-05;

    /// <summary>Sets what the renderer is, fixed for its life.</summary>
    /// <param name="description">Synthesizer, settings, level and bank.</param>
    protected GmRenderer(GmRendererDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);
        Description = description;
    }

    /// <summary>What the renderer is: synthesizer, settings, level and bank, as a receipt states them.</summary>
    public GmRendererDescription Description { get; }

    /// <summary>
    ///     The frame a tick belongs at: round(tick x <see cref="SampleRate" /> / <see cref="TicksPerSecond" />), half up
    ///     (tick x 367.5: 9,849 ticks are frame 3,619,508).
    /// </summary>
    /// <param name="tick">A tick of the HMI timer.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The tick is negative.</exception>
    public static long TicksToFrames(long tick)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        return checked((2 * tick * SampleRate) + TicksPerSecond) / (2 * TicksPerSecond);
    }

    /// <summary>
    ///     Renders <paramref name="messages" /> up to <paramref name="endTick" /> and the release tail after it, writing
    ///     every frame to <paramref name="sink" />.
    /// </summary>
    /// <param name="messages">A playback's messages (<see cref="HmiPlayback.Messages" />), the Init phase included.</param>
    /// <param name="endTick">The play's stop tick (<see cref="HmiPlayback.EndTick" />); no message may be later.</param>
    /// <param name="sink">Receives the frames, in order.</param>
    /// <param name="cancellationToken">Checked every <see cref="CancellationCheckBlocks" /> blocks.</param>
    /// <returns>What was rendered and measured.</returns>
    /// <exception cref="ArgumentException">A message is later than <paramref name="endTick" />.</exception>
    /// <exception cref="InvalidDataException">The synthesizer produced a sample that is not a finite number.</exception>
    /// <exception cref="OperationCanceledException">The render was canceled.</exception>
    public GmRender Render(IReadOnlyList<HmiPlayedMessage> messages, long endTick, IGmRenderSink sink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentOutOfRangeException.ThrowIfNegative(endTick);

        // The .mid writer's merge order (HmiMidiConverter.MergeKey); OrderBy is stable.
        var ordered = messages.OrderBy(static m => (m.Tick, m.Phase, m.Order, m.Sub)).ToArray();
        if (ordered.Length > 0 && ordered[^1].Tick > endTick)
        {
            throw new ArgumentException(
                $"A message at tick {ordered[^1].Tick} is later than the play's end at tick {endTick}.",
                nameof(messages));
        }

        var songFrames = TicksToFrames(endTick);
        var device = CreateDevice();
        var tally = new Tally();
        var left = new float[BlockFrames];
        var right = new float[BlockFrames];
        var next = 0;
        long frame = 0;
        long quiet = 0;
        var tailEnd = GmTailEnd.Quiet;
        var blocks = 0;
        var ended = false;
        while (!ended)
        {
            if (++blocks % CancellationCheckBlocks == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            while (next < ordered.Length && TicksToFrames(ordered[next].Tick) <= frame)
            {
                tally.Dispatch(device, ordered[next].Bytes);
                next++;
            }

            device.Render(left, right);
            tally.Polyphony = Math.Max(tally.Polyphony, device.ActiveVoices);
            var take = BlockFrames;
            for (var i = (int)Math.Clamp(songFrames - frame, 0, BlockFrames); i < BlockFrames; i++)
            {
                quiet = Math.Max(Math.Abs(left[i]), Math.Abs(right[i])) < QuietFloor ? quiet + 1 : 0;
                if (quiet == QuietFrames)
                {
                    (take, tailEnd, ended) = (i + 1, GmTailEnd.Quiet, true);
                    break;
                }

                if (frame + i + 1 - songFrames == MaximumTailFrames)
                {
                    (take, tailEnd, ended) = (i + 1, GmTailEnd.Limit, true);
                    break;
                }
            }

            tally.Measure(left.AsSpan(0, take), right.AsSpan(0, take));
            sink.Write(left.AsSpan(0, take), right.AsSpan(0, take));
            frame += take;
        }

        return new GmRender(frame, songFrames, tailEnd, tally.Peak, tally.SumOfSquares, tally.BeyondFullScale,
            tally.Polyphony, tally.Polyphony >= Description.MaximumPolyphony, tally.Sent, tally.Restruck,
            Counted(tally.Dropped), Counted(tally.Ignored));
    }

    /// <summary>A fresh synthesizer, as it powers on, for one render.</summary>
    /// <returns>The device.</returns>
    protected abstract IGmDevice CreateDevice();

    private static GmMessageCount[] Counted(Dictionary<string, int> counts)
    {
        return [.. counts.OrderBy(static c => c.Key, StringComparer.Ordinal).Select(static c => new GmMessageCount(c.Key, c.Value))];
    }

    /// <summary>The render's running measurements.</summary>
    private sealed class Tally
    {
        /// <summary>
        ///     Whether each channel's key (channel x 128 + key) has a note-on its note-off has not ended yet.
        /// </summary>
        private readonly bool[] _held = new bool[16 * 128];

        public Dictionary<string, int> Dropped { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, int> Ignored { get; } = new(StringComparer.Ordinal);

        public int Sent { get; private set; }

        public int Polyphony { get; set; }

        public int Restruck { get; private set; }

        public double Peak { get; private set; }

        public double SumOfSquares { get; private set; }

        public long BeyondFullScale { get; private set; }

        public void Dispatch(IGmDevice device, byte[] message)
        {
            if (!GmDeviceStage.Passes(message))
            {
                Count(Dropped, GmDeviceStage.Describe(message));
                return;
            }

            Sent++;
            Hold(message);
            if (!device.Send(message))
            {
                Count(Ignored, GmDeviceStage.Describe(message));
            }
        }

        public void Measure(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            for (var i = 0; i < left.Length; i++)
            {
                Sample(left[i]);
                Sample(right[i]);
            }
        }

        private static void Count(Dictionary<string, int> counts, string kind)
        {
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
        }

        /// <summary>
        ///     Follows which keys are held: a note-on of a key still held on its channel is a re-strike (counted); a
        ///     note-off, a note-on of velocity 0, or the channel's CC 120 or CC 123 ends the hold.
        /// </summary>
        private void Hold(byte[] message)
        {
            if (message.Length < 3)
            {
                return;
            }

            var command = message[0] & 0xF0;
            var channel = (message[0] & 0x0F) << 7;
            if (command == 0x90 && message[2] > 0)
            {
                if (_held[channel | message[1]])
                {
                    Restruck++;
                }

                _held[channel | message[1]] = true;
            }
            else if (command is 0x80 or 0x90)
            {
                _held[channel | message[1]] = false;
            }
            else if (command == 0xB0 && message[1] is 120 or 123)
            {
                Array.Clear(_held, channel, 128);
            }
        }

        private void Sample(float value)
        {
            if (!float.IsFinite(value))
            {
                throw new InvalidDataException("The synthesizer produced a sample that is not a finite number.");
            }

            double magnitude = Math.Abs(value);
            Peak = Math.Max(Peak, magnitude);
            SumOfSquares += magnitude * magnitude;
            if (magnitude > 1)
            {
                BeyondFullScale++;
            }
        }
    }
}

/// <summary>One synthesizer as a render drives it (<see cref="GmRenderer" />).</summary>
internal interface IGmDevice
{
    /// <summary>The voices sounding after the last block.</summary>
    int ActiveVoices { get; }

    /// <summary>Sends a message the device stage passed.</summary>
    /// <param name="message">The message.</param>
    /// <returns>False when the synthesizer has no handler for it: it is ignored, and the render counts it.</returns>
    bool Send(ReadOnlySpan<byte> message);

    /// <summary>Renders the next <see cref="GmRenderer.BlockFrames" /> frames.</summary>
    /// <param name="left">The left channel.</param>
    /// <param name="right">The right channel.</param>
    void Render(Span<float> left, Span<float> right);
}

/// <summary>Receives a render's frames in order.</summary>
internal interface IGmRenderSink
{
    /// <summary>Writes frames.</summary>
    /// <param name="left">The left channel.</param>
    /// <param name="right">The right channel, as long as the left.</param>
    void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right);
}

/// <summary>Why a render's release tail ended.</summary>
internal enum GmTailEnd
{
    /// <summary>0.5 s in a row stayed below -90 dBFS in both channels.</summary>
    Quiet,

    /// <summary>The tail reached 10 s.</summary>
    Limit
}

/// <summary>A message kind and how many of them (<see cref="GmDeviceStage.Describe" />).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Count">How many.</param>
internal readonly record struct GmMessageCount(string Kind, int Count);

/// <summary>
///     A renderer as a receipt states it: synthesizer, settings, its one master gain and where that gain comes from,
///     and the bank.
/// </summary>
/// <param name="Synthesizer">The synthesizer's name.</param>
/// <param name="Version">Its version.</param>
/// <param name="MaximumPolyphony">The voices it plays at once.</param>
/// <param name="ReverbAndChorus">Whether its reverb and chorus run.</param>
/// <param name="MasterGain">Its master gain, linear.</param>
/// <param name="MasterGainDb">That gain against the synthesizer's own default (dB).</param>
/// <param name="MasterGainProvenance">Where the gain comes from.</param>
/// <param name="Limitations">What the synthesizer does not do that a General MIDI device might.</param>
/// <param name="Bank">The SoundFont bank.</param>
internal sealed record GmRendererDescription(
    string Synthesizer,
    string Version,
    int MaximumPolyphony,
    bool ReverbAndChorus,
    double MasterGain,
    double MasterGainDb,
    string MasterGainProvenance,
    string Limitations,
    GeneralMidiBankIdentity Bank);

/// <summary>What one <see cref="GmRenderer.Render" /> produced and measured.</summary>
/// <param name="Frames">The frames written: the song's and the tail's.</param>
/// <param name="SongFrames">The song's frames, to its stop tick.</param>
/// <param name="TailEnd">Why the release tail ended.</param>
/// <param name="Peak">The largest sample magnitude in either channel (1 is full scale).</param>
/// <param name="SumOfSquares">The sum of every sample's square, both channels.</param>
/// <param name="SamplesBeyondFullScale">Samples whose magnitude is above 1.</param>
/// <param name="PolyphonyPeak">The most voices sounding after any block.</param>
/// <param name="PolyphonyLimitReached">
///     Whether that peak reached the synthesizer's voice limit (<see cref="GmRendererDescription.MaximumPolyphony" />),
///     where it takes a sounding voice for a new note.
/// </param>
/// <param name="MessagesSent">Messages the device stage passed to the synthesizer.</param>
/// <param name="RestruckNotes">
///     Note-ons of a key already held on its channel (no note-off between): MeltySynth adds a voice and keeps the
///     first, where FluidSynth releases the first.
/// </param>
/// <param name="Dropped">Messages the device stage dropped, by kind.</param>
/// <param name="Ignored">Messages the synthesizer had no handler for, by kind.</param>
internal sealed record GmRender(
    long Frames,
    long SongFrames,
    GmTailEnd TailEnd,
    double Peak,
    double SumOfSquares,
    long SamplesBeyondFullScale,
    int PolyphonyPeak,
    bool PolyphonyLimitReached,
    int MessagesSent,
    int RestruckNotes,
    IReadOnlyList<GmMessageCount> Dropped,
    IReadOnlyList<GmMessageCount> Ignored)
{
    /// <summary>The release tail's frames.</summary>
    public long TailFrames => Frames - SongFrames;

    /// <summary>Seconds of output.</summary>
    public double Seconds => (double)Frames / GmRenderer.SampleRate;

    /// <summary>The song's seconds, to its stop tick.</summary>
    public double SongSeconds => (double)SongFrames / GmRenderer.SampleRate;

    /// <summary>The release tail's seconds.</summary>
    public double TailSeconds => (double)TailFrames / GmRenderer.SampleRate;

    /// <summary>The peak in dBFS, or null for silence.</summary>
    public double? PeakDbfs => Peak > 0 ? 20 * Math.Log10(Peak) : null;

    /// <summary>The RMS level over both channels in dBFS, or null for silence.</summary>
    public double? RmsDbfs => SumOfSquares > 0 && Frames > 0
        ? 10 * Math.Log10(SumOfSquares / (Frames * (double)GmRenderer.Channels))
        : null;

    /// <summary>Messages the device stage dropped.</summary>
    public int MessagesDropped => Dropped.Sum(static d => d.Count);

    /// <summary>Messages the synthesizer ignored.</summary>
    public int MessagesIgnored => Ignored.Sum(static d => d.Count);
}
