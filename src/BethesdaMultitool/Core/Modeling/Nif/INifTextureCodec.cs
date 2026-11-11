using DDXConv;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The texture source's complete image-processing surface (plan section 4, "Inspection must not"): header inspection
///     with the BC1 selector scan, and the DDX block relayout. Neither decodes a pixel. Inspection may run both (the owner
///     ruled on 2026-09-24 that the block-only relayout is not pixel decoding); inspection does not invoke the conversion-only pixel methods. Tests count calls to establish that boundary.
///     Finite HALF recontainerization and signed BC5 Float32 preparation must not run during inspection or preview.
/// </summary>
internal interface INifTextureCodec
{
    /// <summary>Inspects a DDS header and level-zero extent without decoding pixels.</summary>
    /// <exception cref="InvalidDataException">The header is malformed.</exception>
    /// <exception cref="NotSupportedException">The surface or layout is outside Shared's admitted set.</exception>
    DdsImageInfo InspectDds(ReadOnlySpan<byte> content, CancellationToken cancellationToken);

    /// <summary>Relayouts a DDX into a DDS (LZX decompression, untiling and endian swap; no pixel change).</summary>
    /// <param name="ddx">The DDX file.</param>
    /// <param name="diagnostics">A fresh per-conversion counter sink.</param>
    /// <returns>The DDS bytes.</returns>
    byte[] RelayoutDdx(byte[] ddx, DecodeDiagnostics diagnostics);

    /// <summary>Conversion-only forwarding to the Shared finite raw-HALF EXR encoder; never decodes or transfers values.</summary>
    byte[] EncodeHalfExr(int width, int height, ReadOnlyMemory<byte> pixels, long maximumBytes,
        CancellationToken cancellationToken);
    /// <summary>Conversion-only signed BC5 level-zero decoding into raw Float32 EXR storage.</summary>
    /// <param name="content">Stable original DDS with complete admitted level zero.</param>
    /// <param name="maximumDecodedBytes">Inclusive decoded Float32 buffer allowance.</param>
    /// <param name="maximumEncodedBytes">Inclusive complete EXR allowance.</param>
    /// <param name="cancellationToken">Cancels decoding and encoding before publication.</param>
    /// <returns>Owned derived bytes; original source samples are never rewritten.</returns>
    byte[] EncodeBc5SnormFloatExr(ReadOnlyMemory<byte> content, long maximumDecodedBytes,
        long maximumEncodedBytes, CancellationToken cancellationToken);
}
