using BethesdaMultitool.Core.Formats.Ddx;
using DDXConv;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The production <see cref="INifTextureCodec" />: Shared's <see cref="DdsImageDecoder.Inspect" /> and DDXConv's
///     in-memory <see cref="DdxParser.ConvertDdxToDds(byte[], ConversionOptions?)" /> with a caller-supplied
///     <see cref="DecodeDiagnostics" /> (<c>ConversionOptions.cs:18</c>).
/// </summary>
internal sealed class NifTextureCodec : INifTextureCodec
{
    private NifTextureCodec()
    {
    }

    /// <summary>The shared stateless instance.</summary>
    public static NifTextureCodec Instance { get; } = new();

    /// <inheritdoc />
    public DdsImageInfo InspectDds(ReadOnlySpan<byte> content, CancellationToken cancellationToken)
    {
        return DdsImageDecoder.Inspect(content, cancellationToken);
    }

    /// <inheritdoc />
    public byte[] RelayoutDdx(byte[] ddx, DecodeDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(ddx);
        ArgumentNullException.ThrowIfNull(diagnostics);
        return DdxConverter.ConvertXbox(ddx, new ConversionOptions { Diagnostics = diagnostics });
    }

    /// <inheritdoc />
    public byte[] EncodeHalfExr(int width, int height, ReadOnlyMemory<byte> pixels, long maximumBytes,
        CancellationToken cancellationToken)
    {
        return OpenExrHalfEncoder.EncodeRgbaHalf(width, height, pixels, maximumBytes, cancellationToken);
    }
    /// <inheritdoc />
    public byte[] EncodeBc5SnormFloatExr(ReadOnlyMemory<byte> content, long maximumDecodedBytes,
        long maximumEncodedBytes, CancellationToken cancellationToken)
    {
        var decoded = DdsImageDecoder.DecodeRgbaFloat(content.Span, maximumDecodedBytes, cancellationToken);
        return OpenExrFloatEncoder.EncodeRgbaFloat(decoded.Width, decoded.Height, decoded.Pixels,
            maximumEncodedBytes, cancellationToken);
    }
}
