using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Xma;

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
///         ⚠ Scope, stated honestly: this handles formats where ONE FILE IS ONE SOUND. Most classic
///         audio is not like that — Daggerfall's DAGGER.SND holds 459 sounds, Redguard's MAIN.SFX
///         118, and ENGLISH.RTX 3,933 voice lines. Those are databases addressed by index or tag,
///         so they belong to the record surfaces that can name an entry, not to a file preview that
///         can only point at the whole bank. They are listed and extractable meanwhile. ENGLISH.RTX's voice lines
///         play from their RTXT records in Explore &gt; Data &gt; Records (<see cref="RedguardVoiceSource" />), and
///         DAGGER.SND's sounds from their DSND records there (<see cref="DaggerfallSoundSource" />).
///     </para>
///     <para>
///         A Daggerfall song (<c>.HMI</c>) plays too, but not through <see cref="TryLoad" />: it is a sequence, not a
///         sound, so <see cref="AssetMusicSource" /> classifies it by the device FALL.EXE's tables give it and renders a
///         General MIDI song on the General MIDI renderer (slice S2), and the pane says why an FM song does not play.
///     </para>
///     <para>
///         The Morrowind Xbox discs name three kinds of sound the platform player cannot open on its own. Their effects
///         and voices are .wav files in Xbox IMA ADPCM, which Media Foundation opens but has no decoder for (0xC00D5212):
///         decoded here through Shared's decoder (<see cref="XboxAdpcmWave" />). One footstep, FOOT\dirtFOOT\runl2.wav, is
///         AIFF, which Media Foundation opens under no name (0xC00D36C4): converted here (<see cref="AiffFile" />). Both
///         are found by their bytes, whatever the name says. Their music is WMA (<c>.wma</c>), which passes through and
///         plays once the prepared file is named for its ASF bytes (<see cref="AudioContainerFormat" />).
///     </para>
/// </summary>
internal static class AssetAudioSource
{
    // The largest measured PSP song is 4,656,912 bytes (2007-04-27 ATMOSPHERE_04.RWS).
    internal const int RwsPreviewBudget = 8 * 1024 * 1024;

    private static bool IsXma(string path) => Path.GetExtension(path).Equals(".xma", StringComparison.OrdinalIgnoreCase);

    internal static bool IsRws(string path) => Path.GetExtension(path).Equals(".rws", StringComparison.OrdinalIgnoreCase);

    /// <summary>Containers the platform player opens directly, so no conversion is needed.</summary>
    private static readonly string[] PassThroughExtensions = [".wav", ".mp3", ".ogg", ".flac", ".m4a", ".wma"];

    /// <summary>
    ///     True when this build can hand the node's bytes to a player: a sound it converts or passes through, or a
    ///     Daggerfall song (<see cref="AssetMusicSource.IsSong" />), whose preparation is the song's own.
    /// </summary>
    public static bool CanPlay(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != AssetNodeKind.Audio)
        {
            return false;
        }

        var extension = Path.GetExtension(node.Name);
        return extension.Equals(".voc", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".acm", StringComparison.OrdinalIgnoreCase)
               || IsXma(node.Name)
               || IsRws(node.Name)
               || PassThroughExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
               || AssetMusicSource.IsSong(node);
    }

    /// <summary>Prepares a native-playable sound off the UI thread, including PSP ATRAC3 music via FFmpeg.</summary>
    internal static async Task<PlayableAudio?> LoadAsync(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        if (CanPlay(node) && IsXma(node.Name))
        {
            var input = await Task.Run(() => session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, node.Size),
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (input is null || !string.Equals(input.Entry.Source, node.Source, StringComparison.Ordinal))
                return null;
            var decoded = await XmaWavConverter.ConvertAsync(input.Data, cancellationToken, forPreview: true).ConfigureAwait(false);
            if (!decoded.Success || decoded.OutputData is not { } pcm)
                throw new InvalidDataException(decoded.Notes);
            return new PlayableAudio(pcm, BinaryPrimitives.ReadInt32LittleEndian(pcm.AsSpan(24)), 16,
                BinaryPrimitives.ReadUInt16LittleEndian(pcm.AsSpan(22)));
        }

        if (!IsRws(node.Name))
            return await Task.Run(() => TryLoad(session, node, cancellationToken), cancellationToken).ConfigureAwait(false);

        if (!CanPlay(node))
            return null;
        if (node.Size > RwsPreviewBudget)
            throw new NotSupportedException($"The selected music file exceeds the {RwsPreviewBudget / (1024 * 1024)} MiB preview limit.");

        var read = await Task.Run(() => session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, RwsPreviewBudget),
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal) ||
            !Atrac3Wave.IsAtrac3(read.Data))
            return null;

        // DecodeAsync returns WavWriter's canonical PCM16 output. Read its format without copying the audio.
        var wave = await Atrac3Wave.DecodeAsync(read.Data, cancellationToken).ConfigureAwait(false);
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(22));
        var rate = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24));
        return new PlayableAudio(wave, rate, 16, channels);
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

        if (!CanPlay(node) || IsRws(node.Name) || IsXma(node.Name) || AssetMusicSource.IsSong(node))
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
                // the player reads them itself.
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
}
