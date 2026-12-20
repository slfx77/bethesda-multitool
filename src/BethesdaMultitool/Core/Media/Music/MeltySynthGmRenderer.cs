using MeltySynth;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The General MIDI renderer on MeltySynth 2.4.1 (Nobuaki Tanaka, MIT; THIRD_PARTY_LICENSES), the first
///     implementation of the <see cref="GmRenderer" /> contract (owner decision D1, 2026-10-21: C11-A, "MeltySynth
///     now, FM path next"). Settings, each fixed: <see cref="GmRenderer.SampleRate" />, 64-frame blocks,
///     <see cref="Polyphony" /> voices (FluidSynth's default, so a comparison with the captures has no voice-stealing
///     confound; MeltySynth's own default is 64), reverb and chorus on (the songs send CC 91 and CC 93), and the master
///     volume <see cref="MasterVolume" />: MeltySynth's default 0.5 less 4.5 dB, the one constant matched once to the
///     game's General MIDI capture D over its whole 80 s clip (owner decision D3: C3-B; game80 less melty80 = -4.495 dB,
///     TestOutput/quiet-music-investigation-20261020/measurements/revision-check/refuter_round.txt section 1). The
///     MeltySynth side of that match is Codex's 2026-10-17 render, not this renderer: MeltySynth 2.4.1 at 0.5 with 64
///     voices playing OVSN_127.MID through its MidiFileSequencer
///     (TestOutput/codex-meltysynth-gm-renderer-controls-r2-20261017, renderer/Program.cs and
///     runs/render-01/media/render.json). This renderer differs from it in its voices (256) and in playing the
///     playback's messages in its own 64-frame blocks, so Bucket-B V-GM1 holds its whole-clip level to capture D within
///     0.25 dB; a larger offset means the constant is derived once again from this renderer.
///     <para>
///         What MeltySynth does not do, stated (<see cref="Limitations" />): it ignores SoundFont modulators, so
///         GeneralUser GS's velocity curves, velocity-to-filter and send amounts are lost; SysEx; NRPN (CC 98 and 99:
///         GDAY___D and GDUNGN4 send 108 selects, which go nowhere, and no MIDI.BSA song selects an RPN, so no data
///         entry reaches one); CC 70 (23 messages over MIDI.BSA); poly aftertouch and channel pressure. A note-on of a
///         key still held on its channel adds a voice and keeps the first (Synthesizer.NoteOn), where FluidSynth
///         releases the first (fluid_synth.c:1499-1501): 118 of MIDI.BSA's 102,608 note-ons once through, in 30 songs,
///         none in OVERSNOW (TestOutput/music-s2-gm-renderer-20261021, receipts/out/review_census.txt), counted per
///         render (<see cref="GmRender.RestruckNotes" />). Its reverb is Freeverb, a channel's reverb send starts at
///         40, and it is far brighter above 4 kHz than the synthesizer of the captures (FINDINGS section 4.5). What
///         it ignores is counted per render (<see cref="GmRender.Ignored" />).
///     </para>
/// </summary>
internal sealed class MeltySynthGmRenderer : GmRenderer
{
    /// <summary>The synthesizer.</summary>
    public const string SynthesizerName = "MeltySynth";

    /// <summary>The package version Directory.Packages.props pins.</summary>
    public const string SynthesizerVersion = "2.4.1";

    /// <summary>The voices the synthesizer plays at once.</summary>
    public const int Polyphony = 256;

    /// <summary>MeltySynth's own master volume (Synthesizer.cs:146).</summary>
    public const float DefaultMasterVolume = 0.5F;

    /// <summary>The master gain against MeltySynth's default, matched once to capture D (C3-B).</summary>
    public const double MatchedGainDb = -4.5;

    /// <summary>The master volume renders use: 0.5 x 10^(-4.5 / 20), the nearest float.</summary>
    public const float MasterVolume = 0.29783106F;

    /// <summary>Where <see cref="MasterVolume" /> comes from, as a receipt states it.</summary>
    public const string MasterGainProvenance =
        "C3-B (owner decision D3, 2026-10-21): MeltySynth's default 0.5 less 4.5 dB, matched once to the game's General MIDI capture D over its whole 80 s clip (game80 less melty80 = -4.495 dB) against MeltySynth 2.4.1 at 0.5 with 64 voices playing OVSN_127.MID through its MidiFileSequencer (2026-10-17); this renderer's 80 s level is held to capture D within 0.25 dB (V-GM1); one constant for every render, never per song";

    /// <summary>What MeltySynth does not do that a General MIDI device might, as a receipt states it.</summary>
    public const string Limitations =
        "SoundFont modulators ignored (GeneralUser GS's velocity curves, velocity-to-filter and send amounts are lost); no SysEx; no NRPN; CC 70, poly aftertouch and channel pressure ignored; a note-on of a key still held on its channel adds a voice and keeps the first (FluidSynth releases the first; counted as restruckNotes); Freeverb reverb; a channel's reverb send starts at 40; far brighter above 4 kHz than the captures' synthesizer";

    private readonly SoundFont _soundFont;

    internal SoundFont SoundFont => _soundFont;

    /// <summary>Parses <paramref name="bank" /> once; every render shares the parsed bank, which no render changes.</summary>
    /// <param name="bank">The SoundFont 2 bank.</param>
    /// <exception cref="InvalidDataException">MeltySynth cannot read the bank.</exception>
    public MeltySynthGmRenderer(GeneralMidiBank bank)
        : base(Describe(bank))
    {
        try
        {
            using var stream = bank.OpenRead();
            _soundFont = new SoundFont(stream);
        }
        catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
        {
            throw new InvalidDataException(
                $"{bank.Identity.Name} is not a SoundFont 2 bank MeltySynth can read: {exception.Message}", exception);
        }
    }

    /// <summary>The renderer as a receipt states it: MeltySynth's settings, its master gain and <paramref name="bank" />.</summary>
    private static GmRendererDescription Describe(GeneralMidiBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new GmRendererDescription(SynthesizerName, SynthesizerVersion, Polyphony, true, MasterVolume,
            MatchedGainDb, MasterGainProvenance, Limitations, bank.Identity);
    }

    /// <inheritdoc />
    protected override IGmDevice CreateDevice()
    {
        var settings = new SynthesizerSettings(SampleRate)
        {
            BlockSize = BlockFrames, MaximumPolyphony = Polyphony, EnableReverbAndChorus = true
        };
        return new Device(new Synthesizer(_soundFont, settings) { MasterVolume = MasterVolume });
    }

    /// <summary>One MeltySynth synthesizer, as it powers on.</summary>
    private sealed class Device(Synthesizer synthesizer) : IGmDevice
    {
        public int ActiveVoices => synthesizer.ActiveVoiceCount;

        public bool Send(ReadOnlySpan<byte> message)
        {
            var status = message[0];
            if (status == 0xF0)
            {
                return false;
            }

            var command = status & 0xF0;
            int data1 = message.Length > 1 ? message[1] : 0;
            int data2 = message.Length > 2 ? message[2] : 0;
            synthesizer.ProcessMidiMessage(status & 0x0F, command, data1, data2);
            return command switch
            {
                0x80 or 0x90 or 0xC0 or 0xE0 => true,
                0xB0 => Handles(data1),
                _ => false
            };
        }

        public void Render(Span<float> left, Span<float> right)
        {
            synthesizer.Render(left, right);
        }

        /// <summary>The controllers Synthesizer.ProcessMidiMessage handles (Synthesizer.cs:170-277).</summary>
        private static bool Handles(int controller)
        {
            return controller is 0 or 1 or 6 or 7 or 10 or 11 or 33 or 38 or 39 or 42 or 43 or 64 or 91 or 93 or 100
                or 101 or 120 or 121 or 123;
        }
    }
}
