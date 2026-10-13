using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>A PCM track the format decoder produced whole, before playback, read in place from any sample frame.</summary>
/// <remarks>The array is owned by this track until the owning adapter retires; its length must be whole frames.</remarks>
internal sealed class MaterializedPcmTrack : ClassicPcmTrack
{
    private byte[] _pcm;

    /// <summary>Takes the decoder's complete PCM.</summary>
    /// <param name="pcm">Whole interleaved frames in <paramref name="encoding" />; retained, not copied.</param>
    /// <param name="sampleRate">Positive sample frames per second.</param>
    /// <param name="channels">One or two interleaved channels.</param>
    /// <param name="encoding">Unsigned 8-bit or signed little-endian 16-bit.</param>
    internal MaterializedPcmTrack(byte[] pcm, int sampleRate, int channels, PcmSampleEncoding encoding)
        : base(sampleRate, channels, encoding, FramesIn(pcm, channels, encoding))
    {
        _pcm = pcm;
    }

    /// <inheritdoc />
    internal override void Release()
    {
        _pcm = [];
    }

    /// <inheritdoc />
    protected override ReadOnlySpan<byte> Encoded(long firstFrame, int maximumFrames, CancellationToken cancellationToken)
    {
        var frames = (int)Math.Min(maximumFrames, FrameCount - firstFrame);
        return _pcm.AsSpan(checked((int)(firstFrame * FrameBytes)), frames * FrameBytes);
    }

    /// <summary>Counts whole frames, rejecting a partial trailing frame.</summary>
    private static long FramesIn(byte[] pcm, int channels, PcmSampleEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(pcm);
        var frameBytes = channels * (encoding == PcmSampleEncoding.Unsigned8 ? 1 : 2);
        if (frameBytes <= 0 || pcm.Length % frameBytes != 0)
        {
            throw new ArgumentException("Materialized PCM must hold whole interleaved frames.", nameof(pcm));
        }

        return pcm.Length / frameBytes;
    }
}
