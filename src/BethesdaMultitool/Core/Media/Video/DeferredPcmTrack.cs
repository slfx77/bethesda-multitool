using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     A movie's sound that is decoded whole, as 16-bit samples, when the player first asks for one, so a poster or a
///     look at the tracks decodes none.
/// </summary>
/// <remarks>A canceled read leaves the decoding running for the next one; a failed decoding fails every read.</remarks>
internal sealed class DeferredPcmTrack : ClassicPcmTrack
{
    private Func<Task<byte[]>>? _decode;
    private Task<byte[]>? _pcm;

    /// <summary>Takes a track the caller found supported.</summary>
    /// <param name="sampleRate">Sample frames per second.</param>
    /// <param name="channels">One or two interleaved channels.</param>
    /// <param name="pcmBytes">The size the decoding gives.</param>
    /// <param name="decode">Decodes the whole track; called once, on a thread of the pool.</param>
    internal DeferredPcmTrack(int sampleRate, int channels, long pcmBytes, Func<Task<byte[]>> decode)
        : base(sampleRate, channels, PcmSampleEncoding.Signed16LittleEndian, pcmBytes / (sizeof(short) * channels))
    {
        ArgumentNullException.ThrowIfNull(decode);
        _decode = decode;
    }

    /// <inheritdoc />
    internal override void Release()
    {
        _decode = null;
        _pcm = null;
    }

    /// <inheritdoc />
    protected override ReadOnlySpan<byte> Encoded(long firstFrame, int maximumFrames,
        CancellationToken cancellationToken)
    {
        var decode = _decode ?? throw new ObjectDisposedException(nameof(DeferredPcmTrack));
        _pcm ??= Task.Run(decode, CancellationToken.None);
        var pcm = _pcm.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        var frames = (int)Math.Min(maximumFrames, FrameCount - firstFrame);
        return pcm.AsSpan(checked((int)(firstFrame * FrameBytes)), frames * FrameBytes);
    }
}
