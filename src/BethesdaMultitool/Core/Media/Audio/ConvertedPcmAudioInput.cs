using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;
using Slfx77.Multitool.Media.Playback;

namespace BethesdaMultitool.Core.Media.Audio;

/// <summary>Opens independent bounded cursors over the exact canonical RIFF produced for classic audio playback.</summary>
internal static class ConvertedPcmAudioInput
{
    /// <summary>The stable single-track occurrence, independent of temporary paths or selection generations.</summary>
    internal const string TrackId = "bmt.converted-pcm:0";

    /// <summary>The error-data key preserving a cleanup failure beside its original opening failure.</summary>
    internal const string CleanupFailureDataKey = "ConvertedPcmAudioInput.CleanupFailure";

    /// <summary>The error-data key retaining the prerequisite-safe owner for a cleanup retry.</summary>
    internal const string RetirementDataKey = "ConvertedPcmAudioInput.Retirement";

    /// <summary>Includes the actual adapter and PCM producer revisions without paths, source generations or display text.</summary>
    internal static string CacheRecipe =>
        $"bmt.converted-pcm.v1/{typeof(ConvertedPcmAudioInput).Assembly.ManifestModule.ModuleVersionId:N}/{typeof(PcmStreamAudioSource).Assembly.ManifestModule.ModuleVersionId:N}";

    /// <summary>Transfers an independent source lease on entry, including cancellation and invalid-header failure.</summary>
    /// <param name="preparedPath">The exact immutable file produced by the retained preview owner.</param>
    /// <param name="inputOwner">The file/source lease to release only after this cursor drains.</param>
    /// <param name="cancellationToken">Cancels header reading and source preparation.</param>
    /// <returns>A frame-zero decoded session with its own file position and bounded PCM storage.</returns>
    internal static async ValueTask<IDecodedMediaSession> OpenAsync(string preparedPath, IAsyncDisposable inputOwner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputOwner);
        IAsyncDisposable retirement = inputOwner;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stream = new FileStream(preparedPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                PcmStreamAudioSource.MaximumBufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
            retirement = new MediaInputOwner(stream, inputOwner);
            var header = new byte[WavWriter.HeaderLength];
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            var sampleRate = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(24));
            var channels = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(22));
            var bits = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(34));
            var alignment = channels * (bits / 8);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(40));
            if (!header.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !header.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16)) != 16 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(20)) != 1 ||
                !header.AsSpan(36, 4).SequenceEqual("data"u8) || sampleRate <= 0 || channels is < 1 or > 32 ||
                bits is not (8 or 16 or 24 or 32) || alignment == 0 || length % alignment != 0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32)) != alignment ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(28)) != (long)sampleRate * alignment ||
                (long)length + WavWriter.HeaderLength != stream.Length ||
                (long)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) + 8 != stream.Length)
            {
                throw new InvalidDataException("Converted playback requires the exact canonical complete-frame PCM RIFF.");
            }
            var encoding = bits switch
            {
                8 => PcmSampleEncoding.Unsigned8,
                16 => PcmSampleEncoding.Signed16LittleEndian,
                24 => PcmSampleEncoding.Signed24LittleEndian,
                32 => PcmSampleEncoding.Signed32LittleEndian,
                _ => throw new InvalidDataException("Unsupported canonical PCM sample width.")
            };
            var source = new PcmStreamAudioSource(stream, sampleRate, channels, encoding, length);
            retirement = new MediaInputOwner(source, inputOwner);
            var decoder = new PcmDecodedMediaDecoder(source, TrackId, "pcm", TimeSpan.Zero, inputOwner);
            retirement = decoder;
            cancellationToken.ThrowIfCancellationRequested();
            return new DecodedMediaSession(decoder);
        }
        catch (Exception failure)
        {
            try
            {
                await retirement.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                failure.Data[CleanupFailureDataKey] = cleanupFailure;
                failure.Data[RetirementDataKey] = retirement;
                // Shared's native preparation and waveform hosts retain unsafe owners under this public decoder contract.
                failure.Data[DecodedMediaProviderChain.RetirementDataKey] = retirement;
                failure.Data[DecodedMediaProviderChain.CleanupFailureDataKey] = cleanupFailure;
            }
            throw;
        }
    }

    /// <summary>Defers content hashing and bounded persistence; converted RIFF bytes fully determine this PCM source.</summary>
    /// <param name="directory">Dedicated application waveform cache storage.</param>
    /// <param name="preparedPath">The same retained bytes used by playback and waveform cursors.</param>
    /// <param name="description">The actual decoded source description.</param>
    /// <param name="track">The selected original single audio occurrence.</param>
    /// <returns>A request keyed by content, actual producer revisions, track format and envelope options.</returns>
    internal static AudioWaveformCacheRequest CreateCache(string directory, string preparedPath,
        DecodedMediaDescription description, DecodedMediaTrack track)
    {
        return AudioWaveformCacheRequest.FromPreparedMediaFile(directory, preparedPath, track, description, CacheRecipe);
    }
}
