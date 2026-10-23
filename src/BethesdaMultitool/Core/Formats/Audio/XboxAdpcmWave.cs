using System.Runtime.InteropServices;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     A RIFF/WAVE sound in Xbox IMA ADPCM (format 0x0069), read and decoded by Shared
///     (<c>Slfx77.Multitool.Media.Audio</c>, canonical main bab1bf0b). BMT only routes here and holds no ADPCM rule of
///     its own: <c>audio decode</c>, <c>audio info</c> and the Assets pane all take this one path.
///     <para>
///         The Morrowind Xbox discs store their effects and voices so: 5,870 of the 2002 disc's 5,872 RIFF files and
///         7,151 of the Game of the Year disc's 7,153 (the other two on each are PCM, Media\choose.wav and move.wav),
///         all mono but Dagoth\Hit_DU016.wav and Hit_DU017.wav, at 16,000, 22,050 or 32,000 Hz. Windows Media
///         Foundation opens them and has no decoder for the tag (0xC00D5212).
///     </para>
///     <para>
///         Admission is <see cref="WaveContainerReader.ReadXboxAdpcmAsync" /> with a short data chunk allowed: 46 files
///         of the 2002 disc and 57 of the GOTY disc declare more data than they hold (what they hold is whole blocks),
///         and the strict reader refuses exactly those. Shared's player, <see cref="XboxImaAdpcmAudioSource" />, then
///         admits the block geometry and at least one whole block, and its <see cref="XboxImaAdpcmAudioSource.FrameCount" />,
///         <see cref="XboxImaAdpcmAudioSource.CompleteDataBytes" /> and
///         <see cref="XboxImaAdpcmAudioSource.DroppedPartialBlockBytes" /> are the ones kept here, so nothing decodes
///         here that the player would refuse, and every whole block's header passes
///         <see cref="XboxImaAdpcm.ValidateHeaders" />. Bytes after the last whole block are not decoded, never padded
///         (no retail file has any).
///     </para>
///     <para>
///         The samples are <see cref="XboxImaAdpcm.DecodeBlocks" />'s: per block and channel the header sample, then 63
///         nibbles low first, the 64th unused; a stereo block interleaves 4-byte words after both headers. Measured on
///         envrn\cave_wind.wav (both discs): 135,104 samples whose best lag against the PC build's PCM twin is 0 at the
///         start and at the end (r 0.99997 and 0.99998 in 4,096-sample windows from frames 16 and 130,976), where the
///         PC IMA reading of the same block (65 samples) drifts off and 64 nibbles after an unused header land one
///         sample early (best lag 1).
///     </para>
/// </summary>
internal sealed class XboxAdpcmWave
{
    /// <summary>Decoded frames a block, Shared's <see cref="XboxImaAdpcm.SamplesPerBlock" />.</summary>
    public const int FramesPerBlock = XboxImaAdpcm.SamplesPerBlock;

    private readonly byte[] _riff;

    private XboxAdpcmWave(string name, byte[] riff, WaveContainerInfo container, XboxImaAdpcmAudioSource source)
    {
        Name = name;
        _riff = riff;
        Container = container;
        FrameCount = source.FrameCount.GetValueOrDefault();
        CompleteDataBytes = source.CompleteDataBytes;
        DroppedPartialBlockBytes = source.DroppedPartialBlockBytes;
    }

    /// <summary>Source name, for messages and the output file's stem.</summary>
    public string Name { get; }

    /// <summary>
    ///     The format fields as the file states them and the data extent Shared admitted: the declared data length
    ///     beside the length the file holds (<see cref="WaveContainerInfo.IsDataTruncated" />).
    /// </summary>
    public WaveContainerInfo Container { get; }

    /// <summary>Sample rate in Hz, as the format states it.</summary>
    public int SampleRate => Container.SampleRate;

    /// <summary>Channel count: 1 or 2.</summary>
    public int Channels => Container.Channels;

    /// <summary>Decoded sample frames, as Shared's player counts them: 64 a whole block.</summary>
    public long FrameCount { get; }

    /// <summary>Data bytes in whole blocks, the extent decoded, as Shared's player counts them.</summary>
    public long CompleteDataBytes { get; }

    /// <summary>Data bytes after the last whole block, which are not decoded, as Shared's player counts them.</summary>
    public int DroppedPartialBlockBytes { get; }

    /// <summary>Whole encoded blocks: <see cref="FrameCount" /> over <see cref="FramesPerBlock" />.</summary>
    public long BlockCount => FrameCount / FramesPerBlock;

    /// <summary>Seconds of audio, from the decoded frames and the rate.</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>
    ///     Reads an Xbox ADPCM sound through Shared's container reader and Shared's player, and checks every whole
    ///     block's header, without decoding. <paramref name="riff" /> is kept, not copied.
    ///     <para>
    ///         Synchronous, as every caller is: <c>audio decode</c> and <c>audio info</c> run inside the CLI's
    ///         synchronous action, and the Assets pane calls <c>AssetAudioSource.TryLoad</c> on a worker thread, as it
    ///         loads every other format. Over a <see cref="MemoryStream" /> the container read
    ///         completes before it returns, and so does the player's disposal: it borrows the stream (leaveOpen) and
    ///         only takes its own uncontended gate and marks itself retired, so the two waits below never block.
    ///     </para>
    /// </summary>
    /// <exception cref="NotSupportedException">The format before the data chunk is not Xbox ADPCM.</exception>
    /// <exception cref="InvalidDataException">
    ///     The container, the block geometry or a block header is malformed, or no whole block is held; the message names
    ///     the file.
    /// </exception>
    public static XboxAdpcmWave Read(byte[] riff, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(riff);
        ArgumentNullException.ThrowIfNull(name);
        WaveContainerInfo container;
        using var stream = new MemoryStream(riff, false);
        try
        {
            container = WaveContainerReader
                .ReadXboxAdpcmAsync(stream, allowShortDataChunk: true, riff.Length, cancellationToken)
                .GetAwaiter().GetResult();
        }
        catch (InvalidWaveContainerException e)
        {
            throw new InvalidDataException($"'{name}' is not a readable Xbox ADPCM WAVE file: {e.Message}", e);
        }
        catch (NotSupportedException e)
        {
            throw new NotSupportedException($"'{name}' does not declare Xbox ADPCM (0x0069) before its data.", e);
        }

        XboxImaAdpcmAudioSource source;
        try
        {
            source = new XboxImaAdpcmAudioSource(stream, container, 0, leaveOpen: true);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException($"'{name}': {e.Message}", e);
        }

        XboxAdpcmWave wave;
        try
        {
            wave = new XboxAdpcmWave(name, riff, container, source);
        }
        finally
        {
            // Synchronous on purpose (see the summary): the player borrows the stream and its disposal completes at once.
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        XboxImaAdpcm.ValidateHeaders(wave.WholeBlocks, wave.Channels, 0, cancellationToken);
        return wave;
    }

    /// <summary>The decoded samples, 16-bit, interleaved by channel: <see cref="FrameCount" /> x <see cref="Channels" />.</summary>
    public short[] Decode(CancellationToken cancellationToken = default)
    {
        var samples = new short[checked((int)(FrameCount * Channels))];
        XboxImaAdpcm.DecodeBlocks(WholeBlocks, Channels, samples, 0, cancellationToken);
        return samples;
    }

    /// <summary>The decoded sound as a 16-bit PCM RIFF/WAVE at the source's rate and channel count.</summary>
    public byte[] DecodeToPcmWave(CancellationToken cancellationToken = default)
    {
        var samples = Decode(cancellationToken);
        return WavWriter.BuildPcm(MemoryMarshal.AsBytes(samples.AsSpan()), SampleRate, 16, Channels);
    }

    /// <summary>The whole blocks Shared's player admitted, in the bytes the caller handed over.</summary>
    private ReadOnlySpan<byte> WholeBlocks =>
        _riff.AsSpan(checked((int)Container.DataOffset), checked((int)CompleteDataBytes));
}
