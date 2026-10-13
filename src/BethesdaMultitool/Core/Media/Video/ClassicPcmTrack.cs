using System.Buffers.Binary;
using System.Globalization;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     One classic movie's selected PCM track: complete interleaved sample frames in the format decoder's own sample
///     container, read from any sample frame and converted to the decoded-media contract's interleaved float PCM.
/// </summary>
/// <remarks>
///     The conversion is exactly the one Shared's <c>PcmStreamAudioSource</c> applies to the same containers: unsigned
///     8-bit <c>(b - 128) / 128</c> and signed little-endian 16-bit <c>s / 32768</c>. Both are exact in single precision,
///     so the float samples carry the decoder's integers without rounding, and channel order is left as decoded.
/// </remarks>
internal abstract class ClassicPcmTrack
{
    /// <summary>Validates the sample format the subclass will deliver.</summary>
    /// <param name="sampleRate">Positive sample frames per second.</param>
    /// <param name="channels">One or two interleaved channels.</param>
    /// <param name="encoding">Unsigned 8-bit or signed little-endian 16-bit.</param>
    /// <param name="frameCount">The nonnegative complete sample frames in the track.</param>
    protected ClassicPcmTrack(int sampleRate, int channels, PcmSampleEncoding encoding, long frameCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channels, 2);
        if (encoding is not (PcmSampleEncoding.Unsigned8 or PcmSampleEncoding.Signed16LittleEndian))
        {
            throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Classic movie audio is unsigned 8-bit or signed 16-bit PCM.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        SampleRate = sampleRate;
        Channels = channels;
        Encoding = encoding;
        FrameCount = frameCount;
        FrameBytes = channels * (encoding == PcmSampleEncoding.Unsigned8 ? 1 : 2);
    }

    /// <summary>Sample frames per second.</summary>
    internal int SampleRate { get; }

    /// <summary>Interleaved channels per sample frame.</summary>
    internal int Channels { get; }

    /// <summary>The decoder's sample container.</summary>
    internal PcmSampleEncoding Encoding { get; }

    /// <summary>Complete sample frames in the track.</summary>
    internal long FrameCount { get; }

    /// <summary>Encoded bytes in one sample frame.</summary>
    internal int FrameBytes { get; }

    /// <summary>The track's end on the movie timeline, which starts at its first sample frame.</summary>
    internal TimeSpan End => MediaSampleTime.FromFrames(FrameCount, SampleRate);

    /// <summary>The normalized format this track describes; channel labels stay unknown.</summary>
    internal DecodedAudioFormat Format => new(SampleRate, Channels);

    /// <summary>Converts sample frames <paramref name="firstFrame" /> onward into the whole-frame destination.</summary>
    /// <param name="firstFrame">The first sample frame to read.</param>
    /// <param name="samples">The interleaved float destination; its frames must lie inside the track.</param>
    /// <param name="cancellationToken">Cancels between the decoder's contiguous runs.</param>
    internal void Read(long firstFrame, Span<float> samples, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstFrame);
        if (samples.Length % Channels != 0)
        {
            throw new ArgumentException("PCM output requires whole interleaved frames.", nameof(samples));
        }

        var remaining = samples.Length / Channels;
        if (firstFrame + remaining > FrameCount)
        {
            // The exception ArgumentOutOfRangeException.ThrowIfGreaterThan builds, named for the destination.
            throw new ArgumentOutOfRangeException(nameof(samples), firstFrame + remaining, string.Create(
                CultureInfo.CurrentCulture,
                $"{nameof(samples)} ('{firstFrame + remaining}') must be less than or equal to '{FrameCount}'."));
        }
        var frame = firstFrame;
        var written = 0;
        while (remaining > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var encoded = Encoded(frame, remaining, cancellationToken);
            var frames = encoded.Length / FrameBytes;
            if (frames <= 0 || frames > remaining || encoded.Length != frames * FrameBytes)
            {
                throw new InvalidDataException("The audio decoder returned an incomplete or oversized PCM run.");
            }

            Convert(encoded, samples.Slice(written, frames * Channels));
            frame += frames;
            written += frames * Channels;
            remaining -= frames;
        }
    }

    /// <summary>Releases decoder state when the owning adapter retires; reads are not made afterwards.</summary>
    internal virtual void Release()
    {
    }

    /// <summary>
    ///     The encoded bytes of between one and <paramref name="maximumFrames" /> complete sample frames starting at
    ///     <paramref name="firstFrame" />, contiguous in the decoder's output and borrowed until the next call.
    /// </summary>
    /// <param name="firstFrame">A sample frame inside the track.</param>
    /// <param name="maximumFrames">The positive number of frames still wanted.</param>
    /// <param name="cancellationToken">Cancels decoding that has not started.</param>
    /// <returns>The run of whole sample frames.</returns>
    protected abstract ReadOnlySpan<byte> Encoded(long firstFrame, int maximumFrames, CancellationToken cancellationToken);

    /// <summary>Applies Shared's sample conversion for this track's container.</summary>
    private void Convert(ReadOnlySpan<byte> encoded, Span<float> destination)
    {
        if (Encoding == PcmSampleEncoding.Unsigned8)
        {
            for (var index = 0; index < destination.Length; index++)
            {
                destination[index] = (encoded[index] - 128) / 128f;
            }

            return;
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = BinaryPrimitives.ReadInt16LittleEndian(encoded[(index * 2)..]) / 32768f;
        }
    }
}
