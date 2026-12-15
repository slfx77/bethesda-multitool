namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     Admission limits for the strict classic movie adapters (Daggerfall VID, Smacker, Bink, Interplay MVE and
///     MPEG-2). An input over any limit is declined with <see cref="NotSupportedException" /> before the adapter
///     allocates for it.
/// </summary>
/// <remarks>
///     These bound what an adapter adds to the caller's encoded bytes: the produced RGBA frame, materialized frames,
///     materialized or indexed PCM and the per-frame indexes. They are not a process working-set guarantee: the encoded
///     input itself, a format decoder's own working planes (charged only through <see cref="MaximumCanvasPixels" />),
///     Shared's retained sample copies and native buffers are additional costs.
/// </remarks>
internal sealed record ClassicVideoDecodeLimits
{
    /// <summary>
    ///     Maximum encoded input bytes. Brotherhood of Steel's skin.smg (193,812,480 bytes) is the largest retail
    ///     classic movie.
    /// </summary>
    internal int MaximumEncodedBytes { get; init; } = 512 * 1024 * 1024;

    /// <summary>Maximum pixels in one produced frame, the stored width times the produced height.</summary>
    internal int MaximumCanvasPixels { get; init; } = 4 * 1024 * 1024;

    /// <summary>Maximum display frames (or Interplay display ticks) one movie may present.</summary>
    internal int MaximumFrames { get; init; } = 1 << 20;

    /// <summary>Maximum indexed-frame bytes an adapter materializes (Daggerfall VID keeps every frame it paints).</summary>
    internal long MaximumMaterializedFrameBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Maximum encoded PCM bytes one audio track may materialize or index; an over-limit track is described as unsupported.</summary>
    internal long MaximumAudioBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Rejects limits that cannot admit any movie or cannot describe a normalized RGBA frame.</summary>
    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumEncodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumCanvasPixels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaximumCanvasPixels, int.MaxValue / 4);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumFrames);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumMaterializedFrameBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumAudioBytes);
    }
}
