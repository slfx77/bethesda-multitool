namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The receipt beside a render (<c>&lt;stem&gt;.render.json</c>; TestOutput/quiet-music-investigation-20261020/
///     DESIGN.md section 3, S2): what was played (input hashes, song, device class and its provenance, the playback with
///     its Init-phase assumption), how (renderer, settings, the one master gain and its provenance, the device stage)
///     and what came out (format, frames, span, tail and the rule that ended it, peak, RMS, clipped samples, polyphony
///     peak). Nothing in it depends on the clock or the path the output went to, so two runs of one render by the same
///     build on the same platform write the same receipt. The platform is named
///     (<see cref="MusicRenderRenderer.Runtime" />): the synthesizer's arithmetic comes from its math library, which
///     may round a sample, and so a measured level, differently on another one. Written through
///     <see cref="MusicRenderReceiptJsonContext" />: the CLI is trimmed, and reflection-based serialization throws
///     there.
/// </summary>
internal sealed class MusicRenderReceipt
{
    /// <summary>The receipt's schema.</summary>
    public const string CurrentSchema = "bmt-music-render/1";

    /// <summary>The receipt's schema.</summary>
    public required string Schema { get; init; }

    /// <summary>What was read.</summary>
    public required MusicRenderInput Input { get; init; }

    /// <summary>The song and its device class.</summary>
    public required MusicRenderSong Song { get; init; }

    /// <summary>The playback the render consumed.</summary>
    public required MusicRenderPlayback Playback { get; init; }

    /// <summary>The General MIDI device stage.</summary>
    public required MusicRenderDeviceStage DeviceStage { get; init; }

    /// <summary>The renderer.</summary>
    public required MusicRenderRenderer Renderer { get; init; }

    /// <summary>The WAV file.</summary>
    public required MusicRenderOutput Output { get; init; }
}

/// <summary>What a render read.</summary>
internal sealed class MusicRenderInput
{
    /// <summary>The file named on the command line or in the tree: a loose song or its archive.</summary>
    public required string Source { get; init; }

    /// <summary>The archive entry, or null for a loose song.</summary>
    public string? Entry { get; init; }

    /// <summary>The song's SHA-256.</summary>
    public required string SongSha256 { get; init; }

    /// <summary>The archive's SHA-256, or null for a loose song or when the caller did not hash it.</summary>
    public string? ContainerSha256 { get; init; }
}

/// <summary>A rendered song and the device it is written for.</summary>
internal sealed class MusicRenderSong
{
    /// <summary>The song's name.</summary>
    public required string Name { get; init; }

    /// <summary>The driver type the tracks were selected for, as HMISET.CFG names it (A000).</summary>
    public required string DeviceType { get; init; }

    /// <summary>The device class FALL.EXE's tables give the song: GeneralMidi, Fm or Unclassified.</summary>
    public required string DeviceClass { get; init; }

    /// <summary>How the class is established: read (table A), inferred (table B or a code pair) or none.</summary>
    public required string DeviceClassEvidence { get; init; }

    /// <summary>Where FALL.EXE names the song, with its addresses in 1.07 and the 1.0 CD build.</summary>
    public required IReadOnlyList<string> DeviceClassSites { get; init; }

    /// <summary>The songs FALL.EXE plays in this one's place on the other device class.</summary>
    public required IReadOnlyList<string> Counterparts { get; init; }

    /// <summary>
    ///     Whether General MIDI is the device the song is written for: true for a General MIDI song, false for an FM
    ///     song, null for a song FALL.EXE's tables do not name.
    /// </summary>
    public bool? RenderedOnItsDevice { get; init; }

    /// <summary>
    ///     "not the game's device for this song" for an FM song, the unclassified note for a song FALL.EXE does not
    ///     name, else null.
    /// </summary>
    public string? Note { get; init; }
}

/// <summary>The playback a render consumed (HmiPlayer).</summary>
internal sealed class MusicRenderPlayback
{
    /// <summary>FALL.EXE's music master volume (0 to 128).</summary>
    public required int MasterVolume { get; init; }

    /// <summary>The loop choice: once or passes:K.</summary>
    public required string Loop { get; init; }

    /// <summary>The passes it asks for.</summary>
    public required int Passes { get; init; }

    /// <summary>The global loop's start tick, or null without one.</summary>
    public long? LoopStartTick { get; init; }

    /// <summary>The global loop's end tick (its FE 15), or null without one.</summary>
    public long? LoopEndTick { get; init; }

    /// <summary>The tick the play stopped at.</summary>
    public required long StopTick { get; init; }

    /// <summary>The stop tick in seconds of the 120 Hz timer.</summary>
    public required double StopSeconds { get; init; }

    /// <summary>Why the play stopped: GlobalLoopEnd or EndOfTrack.</summary>
    public required string Stop { get; init; }

    /// <summary>Whether the loop choice applied (false for a song without a global loop).</summary>
    public required bool LoopApplied { get; init; }

    /// <summary>
    ///     For a song without a global loop, that it played to its end and, for passes:K, that the count does not
    ///     apply; else null.
    /// </summary>
    public string? LoopNote { get; init; }

    /// <summary>The jumps taken (passes less one, when the loop applied).</summary>
    public required int Jumps { get; init; }

    /// <summary>For passes:K, how far the jump rules are established; else null.</summary>
    public string? JumpRules { get; init; }

    /// <summary>The Init phase's messages: the driver reset the music start sends.</summary>
    public required int InitMessages { get; init; }

    /// <summary>What the Init phase assumes about the song's place in the game.</summary>
    public required string InitAssumption { get; init; }

    /// <summary>Note-ons played.</summary>
    public required int NoteOns { get; init; }

    /// <summary>Notes still sounding at the stop, released by it (the notes the jump's CC 108 cuts).</summary>
    public required int NotesCutAtStop { get; init; }

    /// <summary>Messages the player sent, the Init phase included.</summary>
    public required int Messages { get; init; }
}

/// <summary>The General MIDI device stage (GmDeviceStage).</summary>
internal sealed class MusicRenderDeviceStage
{
    /// <summary>The stage's rule.</summary>
    public required string Rule { get; init; }

    /// <summary>Messages dropped.</summary>
    public required int MessagesDropped { get; init; }

    /// <summary>Messages dropped, by kind.</summary>
    public required IReadOnlyList<GmMessageCount> Dropped { get; init; }
}

/// <summary>The renderer and its settings.</summary>
internal sealed class MusicRenderRenderer
{
    /// <summary>The synthesizer.</summary>
    public required string Synthesizer { get; init; }

    /// <summary>Its version.</summary>
    public required string Version { get; init; }

    /// <summary>
    ///     The runtime and platform that rendered (".NET 10.0.0 win-x64"): a render's bytes are the same for one build
    ///     on one platform.
    /// </summary>
    public required string Runtime { get; init; }

    /// <summary>The rendering rate (Hz).</summary>
    public required int SampleRate { get; init; }

    /// <summary>The frames rendered at once.</summary>
    public required int BlockFrames { get; init; }

    /// <summary>The voices played at once.</summary>
    public required int MaximumPolyphony { get; init; }

    /// <summary>Whether reverb and chorus run.</summary>
    public required bool ReverbAndChorus { get; init; }

    /// <summary>The master gain, linear.</summary>
    public required double MasterGain { get; init; }

    /// <summary>The master gain against the synthesizer's default (dB).</summary>
    public required double MasterGainDb { get; init; }

    /// <summary>Where the master gain comes from.</summary>
    public required string MasterGainProvenance { get; init; }

    /// <summary>How a message's tick becomes its frame.</summary>
    public required string Timing { get; init; }

    /// <summary>What the synthesizer does not do that a General MIDI device might.</summary>
    public required string Limitations { get; init; }

    /// <summary>The SoundFont bank.</summary>
    public required GeneralMidiBankIdentity Bank { get; init; }

    /// <summary>Always false: no gain follows the song, no limiter runs.</summary>
    public required bool Normalized { get; init; }

    /// <summary>Messages the device stage passed to the synthesizer.</summary>
    public required int MessagesSent { get; init; }

    /// <summary>Messages the synthesizer had no handler for.</summary>
    public required int MessagesIgnored { get; init; }

    /// <summary>Messages the synthesizer had no handler for, by kind.</summary>
    public required IReadOnlyList<GmMessageCount> Ignored { get; init; }

    /// <summary>
    ///     Note-ons of a key already held on its channel: the synthesizer adds a voice and keeps the first (see
    ///     <see cref="Limitations" />).
    /// </summary>
    public required int RestruckNotes { get; init; }
}

/// <summary>The WAV file and what was measured in it.</summary>
internal sealed class MusicRenderOutput
{
    /// <summary>The file's name.</summary>
    public required string File { get; init; }

    /// <summary>pcm16 or float32.</summary>
    public required string Format { get; init; }

    /// <summary>How a sample became the file's: rounded to 16 bits with clips counted, or kept as float.</summary>
    public required string Quantization { get; init; }

    /// <summary>The rate (Hz).</summary>
    public required int SampleRate { get; init; }

    /// <summary>The channels.</summary>
    public required int Channels { get; init; }

    /// <summary>The frames.</summary>
    public required long Frames { get; init; }

    /// <summary>The length in seconds.</summary>
    public required double Seconds { get; init; }

    /// <summary>The song's frames, to the stop tick.</summary>
    public required long SongFrames { get; init; }

    /// <summary>The release tail's frames.</summary>
    public required long TailFrames { get; init; }

    /// <summary>The release tail's seconds.</summary>
    public required double TailSeconds { get; init; }

    /// <summary>What ended the tail: quiet or limit.</summary>
    public required string TailEnd { get; init; }

    /// <summary>The tail's rule.</summary>
    public required string TailRule { get; init; }

    /// <summary>The peak (dBFS), or null for silence.</summary>
    public double? PeakDbfs { get; init; }

    /// <summary>The RMS level over both channels (dBFS), or null for silence.</summary>
    public double? RmsDbfs { get; init; }

    /// <summary>16-bit PCM: samples clipped; 0 for float.</summary>
    public required long ClippedSamples { get; init; }

    /// <summary>Samples rendered beyond full scale.</summary>
    public required long SamplesBeyondFullScale { get; init; }

    /// <summary>The most voices sounding after any block.</summary>
    public required int PolyphonyPeak { get; init; }

    /// <summary>
    ///     Whether that peak reached the synthesizer's voice limit, where it takes a sounding voice for a new note.
    /// </summary>
    public required bool PolyphonyLimitReached { get; init; }
}
