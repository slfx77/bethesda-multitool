using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>A selected poster's owned pixels and the actual player frame's timestamp.</summary>
/// <param name="Image">Detached RGBA pixels, independent of the decoder's next read.</param>
/// <param name="Timestamp">The selected frame's start, which can precede the initial position within its display slot.</param>
internal readonly record struct VideoPosterFrame(RgbaThumbnail Image, TimeSpan Timestamp);

/// <summary>Reads a bounded successor to a near-black, low-contrast default poster without collecting frames.</summary>
internal static class VideoPosterFrameReader
{
    /// <summary>Maximum read calls after the initial seek, including any frames before the default position.</summary>
    internal const int MaximumFrameReads = 32;

    /// <summary>Successor frame starts may be at most two seconds after the initial position, inclusive.</summary>
    internal static readonly TimeSpan MaximumLookAhead = TimeSpan.FromSeconds(2);

    private const int MaximumDarkMean = 2;
    private const int MaximumDarkRange = 24;
    private const int PixelCheckInterval = 4096;
    private const int CopyChunkBytes = PixelCheckInterval * 4;

    /// <summary>
    ///     Returns the first useful frame, or the original frame when every bounded candidate is near-black.
    ///     Decoder errors and cancellation propagate; the owning poster source retains its strict failure policy.
    /// </summary>
    /// <param name="decoder">The retained strict decoder, already sought once when supported.</param>
    /// <param name="position">The unchanged default poster position.</param>
    /// <param name="cancellationToken">Cancels reads, scoring and detached copies.</param>
    /// <returns>Owned pixels and their timestamp, or null if no default candidate is reached.</returns>
    internal static VideoPosterFrame? Read(IDecodedMediaDecoder decoder, TimeSpan position,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        ArgumentOutOfRangeException.ThrowIfLessThan(position, TimeSpan.Zero);
        cancellationToken.ThrowIfCancellationRequested();
        VideoPosterFrame? fallback = null;
        for (var read = 0; read < MaximumFrameReads; read++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frame = decoder.ReadVideoAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            cancellationToken.ThrowIfCancellationRequested();
            if (frame is null)
            {
                return fallback;
            }
            if (frame.Timestamp + frame.Duration <= position)
            {
                continue;
            }
            // Its timestamp is only available after reading. This one out-of-window read consumes the call budget,
            // but its pixels are neither scored nor selected. This bounds media time, not decoder wall-clock cost.
            if (frame.Timestamp > position && frame.Timestamp - position > MaximumLookAhead)
            {
                return fallback;
            }
            if (!IsNearBlackLowContrast(frame.Image, cancellationToken))
            {
                return Copy(frame, cancellationToken);
            }
            // Decoder memory expires on its next call; retain only the original candidate as a stable fallback.
            fallback ??= Copy(frame, cancellationToken);
        }
        return fallback;
    }

    /// <summary>
    ///     Skips only frames with mean luma at most 2 and range at most 24 on an 8-bit scale, composited over black.
    ///     Bright solid artwork and high-contrast dark scenes remain eligible; this is not a scene-quality estimator.
    /// </summary>
    /// <param name="image">The decoder's validated straight-alpha RGBA8 frame.</param>
    /// <param name="cancellationToken">Cancels the bounded pixel walk.</param>
    /// <returns>True only for a near-black, low-contrast frame.</returns>
    internal static bool IsNearBlackLowContrast(DecodedImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        cancellationToken.ThrowIfCancellationRequested();
        var pixels = image.Pixels.Span;
        var count = pixels.Length / 4;
        var maximumSum = (long)MaximumDarkMean * count;
        long sum = 0;
        var minimum = 255;
        var maximum = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (index % CopyChunkBytes == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            var luma = (54 * pixels[index] + 183 * pixels[index + 1] + 19 * pixels[index + 2] + 128) / 256;
            luma = (luma * pixels[index + 3] + 127) / 255;
            sum += luma;
            minimum = Math.Min(minimum, luma);
            maximum = Math.Max(maximum, luma);
            if (sum > maximumSum || maximum - minimum > MaximumDarkRange)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>Detaches one chosen image in cancellable chunks; no candidate list is retained.</summary>
    private static VideoPosterFrame Copy(VideoFrame frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var source = frame.Image.Pixels.Span;
        var pixels = new byte[source.Length];
        for (var offset = 0; offset < source.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(CopyChunkBytes, source.Length - offset);
            source.Slice(offset, length).CopyTo(pixels.AsSpan(offset, length));
            offset += length;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new VideoPosterFrame(new RgbaThumbnail(frame.Image.Width, frame.Image.Height, pixels), frame.Timestamp);
    }
}
