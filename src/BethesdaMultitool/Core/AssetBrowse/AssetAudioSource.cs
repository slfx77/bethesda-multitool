using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Media.Music;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One playable sound: RIFF/WAV bytes plus how long it runs, when that is known.</summary>
internal readonly record struct PlayableAudio(byte[] Riff, int SampleRate, int BitsPerSample, int Channels)
{
    /// <summary>Bytes of RIFF header ahead of the samples in <see cref="WavWriter.BuildPcm" /> output.</summary>
    public const int WavHeaderBytes = 44;

    /// <summary>Frames of audio, or 0 when the format did not declare enough to say.</summary>
    public int FrameCount =>
        Channels * BitsPerSample == 0 ? 0 : (Riff.Length - WavHeaderBytes) * 8 / (Channels * BitsPerSample);

    /// <summary>Seconds of audio, or 0 when the rate or the frame size is unknown.</summary>
    public double Seconds => SampleRate <= 0 || Channels * BitsPerSample == 0
        ? 0
        : (Riff.Length - WavHeaderBytes) * 8d / (Channels * BitsPerSample) / SampleRate;
}

/// <summary>
///     Turns an <see cref="AssetNode" /> into bytes a platform media player can play.
///     <para>
///         Classic formats are converted to RIFF/WAV rather than decoded in the player, because
///         every classic decoder in this repo already produces raw PCM plus a rate and depth —
///         which is exactly what <see cref="WavWriter.BuildPcm" /> wraps. Anything already in a
///         container the system understands passes straight through.
///     </para>
///     <para>
///         ⚠ Scope, stated honestly: this plays ONE SOUND, and a classic sound bank holds many. A bank opens as an
///         archive whose entries are the sounds: Battlespire's SPIRE.SND (370, each a RIFF WAVE of its own),
///         Redguard's MAIN.SFX (118, handed over as WAVs, <see cref="Formats.Archives.RedguardSfxBackend" />) and
///         Daggerfall's DAGGER.SND (459, samples without a header, which the tree marks by the bank's name,
///         <see cref="AssetNode.IsDaggerfallSound" />; one is empty). DAGGER.SND's sounds also play from their DSND
///         records in Explore &gt; Data &gt; Records (<see cref="DaggerfallSoundSource" />), and ENGLISH.RTX's 3,933
///         voice lines from their RTXT records alone (<see cref="RedguardVoiceSource" />).
///     </para>
///     <para>
///         A Daggerfall song (<c>.HMI</c>) plays too, but not through <see cref="TryLoad" />: it is a sequence, not a
///         sound, so <see cref="AssetMusicSource" /> classifies it by the device FALL.EXE's tables give it and renders a
///         General MIDI song on the General MIDI renderer (slice S2), and the pane says why an FM song does not play.
///         An Arena song (<c>.XMI</c>) has one arrangement a file, so <see cref="LoadAsync" /> renders it as a sound
///         (<see cref="XmidiMusicPreview" />); its <c>.XFM</c> arrangement for FM cards is not played.
///     </para>
///     <para>
///         The Morrowind Xbox discs name three kinds of sound the platform player cannot open on its own. Their effects
///         and voices are .wav files in Xbox IMA ADPCM, which Media Foundation opens but has no decoder for (0xC00D5212):
///         decoded here through Shared's decoder (<see cref="XboxAdpcmWave" />). One footstep, FOOT\dirtFOOT\runl2.wav, is
///         AIFF, which Media Foundation opens under no name (0xC00D36C4): converted here (<see cref="AiffFile" />). Both
///         are found by their bytes, whatever the name says. Their music is WMA (<c>.wma</c>), which passes through and
///         plays once the prepared file is named for its ASF bytes (<see cref="AudioContainerFormat" />).
///     </para>
///     <para>
///         Skyrim's music (<c>.xwm</c>) and voice lines (<c>.fuz</c>: lip data, then the audio) are XWMA on PC and on
///         Xbox 360 alike; every member compared is the same bytes in both releases. FFmpeg decodes them
///         (<see cref="XwmaFile" />), as it decodes the Xbox 360 XMA effects; a voice line's lip data is skipped for
///         playback and written beside the sound on export. The later Creation Engine games' .xwm and .fuz take the
///         same route without having been measured.
///     </para>
///     <para>
///         The New Vegas PlayStation 3 disc stores every sound as RIFF WAVE in Microsoft IMA ADPCM (format 0x0011): its
///         voice lines as <c>.adp</c>, its effects as <c>.wav</c>. <see cref="TryLoad" /> hands them over as stored, and
///         <see cref="LoadAsync" /> decodes them through FFmpeg (<see cref="ImaAdpcmWave" />) to the canonical PCM the
///         converted route plays, cut to each file's <c>fact</c> frames. Without FFmpeg they stay as stored, for the
///         platform player to try.
///     </para>
///     <para>
///         Three containers hold PCM RIFF WAVE sounds under names no extension table reads: Battlespire's SPIRE.SND
///         (370 numbered sounds), the Van Buren prototype's
///         Sounds.grp (113 members, listed <c>NNNNN.RIFF</c> where no <c>resource.rht</c> names them and as
///         <c>.wav</c> where it does) and the Brotherhood of Steel Xbox clumps (3,521 sections listed by tag or by a
///         PS2 <c>.vag</c> name). The tree's content sniff marks the ones the player reads
///         (<see cref="AssetNode.IsPlayableRiffWave" />), and each plays as the canonical WAV of its first data chunk's
///         whole frames at its fmt chunk's rate, depth and channels (<see cref="RiffWaveFile" />): Van Buren's carry
///         <c>fact</c>, <c>DISP</c> and <c>LIST</c> chunks and an 18-byte <c>fmt </c> on some, which the canonical
///         file leaves behind. A clump section is offered only with the header the Xbox loader reads at fixed offsets,
///         and for every such section the canonical WAV is the section byte for byte; the three Pro Tools leftovers,
///         which the game plays as silence, are listed and not offered.
///     </para>
///     <para>
///         The rest of that game's clump sounds have no RIFF header: Sony ADPCM on the PS2 disc, <c>VAGp</c> files and
///         headerless streams, and Xbox ADPCM streams on the Xbox one. The content sniff marks them
///         (<see cref="AssetNode.IsClumpSound" />) and <see cref="BosClumpSound" /> decodes them, a stream at the rate
///         of the slot the game plays it in, a loop once.
///     </para>
///     <para>
///         Starfield stores every sound and voice line as a Wwise file (<c>.wem</c>). <see cref="LoadAsync" /> decodes
///         them (<see cref="WwiseAudio" />): PCM as it is, Vorbis through FFmpeg with the codebooks of the
///         Starfield.exe found above the source, and it says so when either is missing.
///     </para>
/// </summary>
internal static class AssetAudioSource
{
    // The largest measured PSP song is 4,656,912 bytes (2007-04-27 ATMOSPHERE_04.RWS).
    internal const int RwsPreviewBudget = 8 * 1024 * 1024;

    // Separate budgets for the selected compressed member and its decoded preview.
    internal const int XmaPreviewBudget = 64 * 1024 * 1024;
    private const int XmaDecodedBudget = 256 * 1024 * 1024;

    // The largest .xwm in Skyrim's Xbox 360 Sounds.bsa is 3.1 MB; a .fuz takes FuzReader's own bound. Both decoded
    // previews share the XMA bound.
    internal const int XwmaPreviewBudget = 64 * 1024 * 1024;

    // The largest New Vegas PS3 sound is 1,770,668 bytes stored (about 7 MB decoded); the bound is the XMA preview's.
    private const int ImaAdpcmDecodedBudget = XmaDecodedBudget;

    // Arena's largest sequence is under 64 KiB and the original Oblivion Mobile MIDI files are smaller.
    private const int MidiPreviewBudget = 4 * 1024 * 1024;
    private const int MidiDecodedBudget = 64 * 1024 * 1024;

    // Starfield's largest .wem is 57,960,064 bytes (PCM); the longest Vorbis one decodes to 62,798,400.
    internal const int WwisePreviewBudget = 64 * 1024 * 1024;

    internal static bool IsXma(string path) =>
        Path.GetExtension(path).Equals(".xma", StringComparison.OrdinalIgnoreCase);

    /// <summary>An XWMA file: Skyrim's music.</summary>
    internal static bool IsXwma(string path) =>
        Path.GetExtension(path).Equals(".xwm", StringComparison.OrdinalIgnoreCase);

    /// <summary>A FUZ voice container: Skyrim's voice lines, lip data before an XWMA stream.</summary>
    internal static bool IsFuz(string path) =>
        Path.GetExtension(path).Equals(".fuz", StringComparison.OrdinalIgnoreCase);

    internal static bool IsRws(string path) => Path.GetExtension(path).Equals(".rws", StringComparison.OrdinalIgnoreCase);

    /// <summary>A New Vegas PlayStation 3 voice line: RIFF WAVE in Microsoft IMA ADPCM (<see cref="ImaAdpcmWave" />).</summary>
    internal static bool IsAdp(string path) => Path.GetExtension(path).Equals(".adp", StringComparison.OrdinalIgnoreCase);

    /// <summary>An Arena song in its General MIDI arrangement (<see cref="XmidiMusicPreview" />).</summary>
    internal static bool IsXmi(string path) =>
        Path.GetExtension(path).Equals(".xmi", StringComparison.OrdinalIgnoreCase);

    private static bool IsMidi(string path) =>
        Path.GetExtension(path).Equals(".mid", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Wwise media file: every sound and voice line of Starfield (<see cref="WwiseAudio" />).</summary>
    internal static bool IsWem(string path) =>
        Path.GetExtension(path).Equals(".wem", StringComparison.OrdinalIgnoreCase);

    /// <summary>Containers the platform player opens directly, so no conversion is needed.</summary>
    private static readonly string[] PassThroughExtensions = [".wav", ".mp3", ".ogg", ".flac", ".m4a", ".wma"];

    /// <summary>
    ///     True when this build can hand the node's bytes to a player: a sound it converts or passes through, a RIFF
    ///     WAVE, clump sound or numbered Daggerfall sound the tree marked (<see cref="AssetNode.IsPlayableRiffWave" />,
    ///     <see cref="AssetNode.IsClumpSound" />, <see cref="AssetNode.IsDaggerfallSound" />), an Arena song, or a
    ///     Daggerfall song (<see cref="AssetMusicSource.IsSong" />), whose preparation is the song's own.
    /// </summary>
    public static bool CanPlay(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != AssetNodeKind.Audio)
        {
            return false;
        }

        if (node.IsPlayableRiffWave || node.IsClumpSound || node.IsDaggerfallSound)
        {
            return true;
        }

        var extension = Path.GetExtension(node.Name);
        return extension.Equals(".voc", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".acm", StringComparison.OrdinalIgnoreCase)
               || IsRws(node.Name) || IsXma(node.Name) || IsXwma(node.Name) || IsFuz(node.Name) || IsAdp(node.Name)
               || IsWem(node.Name) || IsXmi(node.Name) || IsMidi(node.Name)
               || PassThroughExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
               || AssetMusicSource.IsSong(node);
    }

    /// <summary>
    ///     Prepares a native-playable sound off the UI thread, including Xbox 360 XMA, Skyrim's XWMA music and FUZ voice
    ///     lines, PSP ATRAC3, the New Vegas PlayStation 3 IMA ADPCM sounds and Starfield's Wwise Vorbis via FFmpeg, and
    ///     Arena and Oblivion Mobile's sequences on the General MIDI renderer.
    /// </summary>
    internal static async Task<PlayableAudio?> LoadAsync(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        var xma = IsXma(node.Name);
        var xwma = IsXwma(node.Name) || IsFuz(node.Name);
        var wwise = IsWem(node.Name);
        if (IsXmi(node.Name))
        {
            return await Task.Run(() => RenderXmidi(session, node, ShippedGmRenderer.Get, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        if (IsMidi(node.Name))
        {
            return await Task.Run(() => RenderMidi(session, node, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        if (!xma && !xwma && !wwise && !IsRws(node.Name))
        {
            var loaded = await Task.Run(() => TryLoad(session, node, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            if (loaded is not { SampleRate: 0 } stored || !RiffWaveFile.IsImaAdpcm(stored.Riff) ||
                !ImaAdpcmWave.IsDecoderAvailable)
            {
                return loaded;
            }

            var pcm = await ImaAdpcmWave.DecodeAsync(stored.Riff, cancellationToken, ImaAdpcmDecodedBudget)
                .ConfigureAwait(false);
            return new PlayableAudio(pcm, BinaryPrimitives.ReadInt32LittleEndian(pcm.AsSpan(24)), 16,
                BinaryPrimitives.ReadUInt16LittleEndian(pcm.AsSpan(22)));
        }

        if (!CanPlay(node))
        {
            return null;
        }

        var budget = PreviewBudget(node.Name);
        if (node.Size > budget)
        {
            throw new NotSupportedException(
                $"The selected audio file exceeds the {budget / (1024 * 1024)} MiB preview limit.");
        }

        var read = await Task.Run(() => session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, budget),
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal))
        {
            return null;
        }

        byte[] wave;
        if (xwma)
        {
            if (TryReadXwmaStream(read.Data, cancellationToken, out _) is not { } stream)
            {
                return null;
            }

            wave = await XwmaFile.DecodeAsync(stream, cancellationToken, XmaDecodedBudget).ConfigureAwait(false);
        }
        else if (wwise)
        {
            if (!WwiseSound.IsWwise(read.Data))
            {
                return null;
            }

            // A bank opened out of an archive is a copy in a temporary folder: the codebooks are looked for above the
            // member it was copied from too.
            string[] sources = session.Origin is { } origin
                ? [read.Entry.Source, session.SourcePath, origin]
                : [read.Entry.Source, session.SourcePath];
            wave = await WwiseAudio.DecodeAsync(read.Data, node.Name, sources,
                cancellationToken, XmaDecodedBudget).ConfigureAwait(false);
        }
        else if (xma)
        {
            if (!XmaWaveInput.TryRead(read.Data, out _))
            {
                return null;
            }

            wave = await XmaWavConverter.DecodePcmAsync(read.Data, cancellationToken, XmaDecodedBudget)
                .ConfigureAwait(false);
        }
        else
        {
            if (!Atrac3Wave.IsAtrac3(read.Data))
            {
                return null;
            }

            wave = await Atrac3Wave.DecodeAsync(read.Data, cancellationToken).ConfigureAwait(false);
        }

        // Every decoder returns canonical PCM16 output. Read its format without copying the audio.
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(22));
        var rate = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24));
        return new PlayableAudio(wave, rate, 16, channels);
    }

    /// <summary>
    ///     Renders an Arena song: the first of its file, which is the only one in every file of the games. Null when
    ///     the file is no XMIDI or cannot be played; a missing General MIDI bank is an error of its own.
    /// </summary>
    /// <param name="session">The opened source.</param>
    /// <param name="node">The song.</param>
    /// <param name="renderer">Gives the renderer, asked only for a song that reads.</param>
    /// <param name="token">Cancels the read and the render.</param>
    /// <returns>The song, or null.</returns>
    internal static PlayableAudio? RenderXmidi(AssetBrowseSession session, AssetNode node, Func<GmRenderer> renderer,
        CancellationToken token)
    {
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, MidiPreviewBudget);
        if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal) ||
            !XmidiFile.IsXmidi(read.Data))
        {
            return null;
        }

        XmidiFile song;
        try
        {
            song = XmidiFile.Parse(read.Data, node.Name);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        var wave = XmidiMusicPreview.Render(song, 0, renderer(), token).Riff;
        return new PlayableAudio(wave, GmRenderer.SampleRate, 16, GmRenderer.Channels);
    }

    private static PlayableAudio? RenderMidi(AssetBrowseSession session, AssetNode node, CancellationToken token)
    {
        if (!CanPlay(node))
        {
            return null;
        }

        if (node.Size > MidiPreviewBudget)
        {
            throw new NotSupportedException(
                $"The selected MIDI file exceeds the {MidiPreviewBudget / (1024 * 1024)} MiB preview limit.");
        }

        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, MidiPreviewBudget);
        token.ThrowIfCancellationRequested();
        if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal) ||
            !StandardMidiSong.IsMidi(read.Data))
        {
            return null;
        }

        var wave = StandardMidiSong.Read(read.Data)
            .RenderPreview(new(() => ShippedGmRenderer.Get().SoundFont), MidiDecodedBudget, token);
        return new PlayableAudio(wave, GmRenderer.SampleRate, 16, GmRenderer.Channels);
    }

    /// <summary>
    ///     The XWMA stream a member holds: an <c>.xwm</c> file itself, or the RIFF audio of a FUZ voice container.
    ///     <paramref name="lip" /> receives a FUZ's lip data (null when it has none). Null when the bytes hold no
    ///     XWMA stream or the FUZ container is damaged; a damaged RIFF inside is left to the decoder to refuse.
    /// </summary>
    internal static byte[]? TryReadXwmaStream(byte[] data, CancellationToken cancellationToken, out byte[]? lip)
    {
        ArgumentNullException.ThrowIfNull(data);
        lip = null;
        var stream = data;
        if (data.AsSpan().StartsWith("FUZE"u8))
        {
            try
            {
                var document = FuzReader.Read(data, cancellationToken);
                stream = document.Audio.ToArray();
                lip = document.HasLip ? document.Lip.ToArray() : null;
            }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException)
            {
                return null;
            }
        }

        if (XwmaFile.HasSignature(stream))
        {
            return stream;
        }

        lip = null;
        return null;
    }

    /// <summary>The largest member each FFmpeg route reads for a preview.</summary>
    private static int PreviewBudget(string name)
    {
        if (IsXma(name))
        {
            return XmaPreviewBudget;
        }

        if (IsFuz(name))
        {
            return FuzReader.MaximumEncodedBytes;
        }

        if (IsWem(name))
        {
            return WwisePreviewBudget;
        }

        return IsXwma(name) ? XwmaPreviewBudget : RwsPreviewBudget;
    }

    /// <summary>
    ///     Reads and converts one sound, or returns null when the node is not a single playable
    ///     sound or will not decode. A song is not one: <see cref="AssetMusicSource" /> prepares it.
    /// </summary>
    public static PlayableAudio? TryLoad(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (!CanPlay(node) || IsRws(node.Name) || IsXma(node.Name) || IsXwma(node.Name) || IsFuz(node.Name) ||
            IsWem(node.Name) || IsXmi(node.Name) || IsMidi(node.Name) || AssetMusicSource.IsSong(node))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
            if (bytes is null || bytes.Length == 0)
            {
                return null;
            }

            if (node.IsPlayableRiffWave)
            {
                // Parse refuses anything but PCM (NotSupportedException) and a file without a fmt chunk.
                return CanonicalPcm(RiffWaveFile.Parse(bytes, node.Name));
            }

            if (node.IsDaggerfallSound)
            {
                return new PlayableAudio(WavWriter.BuildPcm(bytes, DaggerfallSoundFile.SampleRate,
                        DaggerfallSoundFile.BitsPerSample, DaggerfallSoundFile.Channels),
                    DaggerfallSoundFile.SampleRate, DaggerfallSoundFile.BitsPerSample, DaggerfallSoundFile.Channels);
            }

            if (node.IsClumpSound)
            {
                return BosClumpSound.TryRead(bytes, node.Name) is { FrameCount: > 0 } sound
                    ? new PlayableAudio(sound.ToWave(cancellationToken), sound.SampleRate, 16, sound.Channels)
                    : null;
            }

            if (Path.GetExtension(node.Name).Equals(".acm", StringComparison.OrdinalIgnoreCase))
            {
                // Fallout's Interplay ACM: decoded through the libacm port to interleaved s16 at the
                // header's rate and the channel count the VALUES support — the header says 2 on every
                // speech line and they are mono (InterplayAcmChannelProbe has the measurements);
                // taken at its word, speech plays at double speed. An odd value total read as stereo
                // cannot make a whole final frame, so a stray value would be dropped here.
                var acm = InterplayAcmFile.Parse(bytes, node.Name);
                var pcm = acm.Decode().AsInferred();
                var wholeFrames = pcm.FrameCount * pcm.Channels;
                if (wholeFrames == 0)
                {
                    return null;
                }

                return new PlayableAudio(
                    WavWriter.BuildPcm(MemoryMarshal.AsBytes(pcm.Samples.AsSpan(0, wholeFrames)), pcm.SampleRate, 16,
                        pcm.Channels),
                    pcm.SampleRate,
                    16,
                    pcm.Channels);
            }

            if (RiffWaveFile.IsXboxAdpcm(bytes))
            {
                var wave = XboxAdpcmWave.Read(bytes, node.Name, cancellationToken);
                return new PlayableAudio(wave.DecodeToPcmWave(cancellationToken), wave.SampleRate, 16, wave.Channels);
            }

            if (AiffFile.IsAiff(bytes))
            {
                var aiff = AiffFile.Parse(bytes, node.Name);
                if (aiff.FrameCount == 0)
                {
                    return null;
                }

                return new PlayableAudio(
                    WavWriter.BuildPcm(aiff.Samples, aiff.SampleRate, aiff.BitsPerSample, aiff.Channels),
                    aiff.SampleRate,
                    aiff.BitsPerSample,
                    aiff.Channels);
            }

            if (!Path.GetExtension(node.Name).Equals(".voc", StringComparison.OrdinalIgnoreCase))
            {
                // Already a container the player understands; the rate fields are unknown here and
                // the player reads them itself. IMA ADPCM (an .adp, or a .wav of the New Vegas PS3 disc) passes
                // here too: LoadAsync decodes it through FFmpeg.
                return new PlayableAudio(bytes, 0, 0, 0);
            }

            var voc = VocFile.Parse(bytes, node.Name);
            if (voc.Samples.Length == 0 || voc.SampleRate <= 0)
            {
                return null;
            }

            return new PlayableAudio(
                WavWriter.BuildPcm(voc.Samples, voc.SampleRate, voc.BitsPerSample, voc.Channels),
                voc.SampleRate,
                voc.BitsPerSample,
                voc.Channels);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException
                                      or IOException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    ///     A parsed PCM RIFF WAVE as the canonical 44-byte-header WAV the player's converted-PCM route reads
    ///     (<see cref="WavWriter.BuildPcm" />): the first data chunk's whole frames at the fmt chunk's rate, depth and
    ///     channels; every other chunk is left behind. Null when the format is not one a canonical WAV states (a rate or a
    ///     channel count of 0, a depth other than 8, 16, 24 or 32 bits, a block size other than channels times depth) or
    ///     the data chunk holds no whole frame.
    /// </summary>
    private static PlayableAudio? CanonicalPcm(RiffWaveFile wave)
    {
        if (wave.SampleRate <= 0 || wave.Channels <= 0 || wave.BitsPerSample is not (8 or 16 or 24 or 32) ||
            wave.BlockAlign != wave.Channels * (wave.BitsPerSample / 8) || wave.FrameCount == 0)
        {
            return null;
        }

        var samples = wave.Riff.AsSpan(wave.DataOffset, wave.FrameCount * wave.BlockAlign);
        return new PlayableAudio(WavWriter.BuildPcm(samples, wave.SampleRate, wave.BitsPerSample, wave.Channels),
            wave.SampleRate, wave.BitsPerSample, wave.Channels);
    }
}
