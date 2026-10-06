using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Bounds pixel preparation for one distinct placed model or sprite before the production codec allocates.
///     The BSI codec decodes every image and frame, even when only frame zero is requested, so admission counts all
///     of them. The 16-byte-per-pixel charge covers index buffers, encoder scanlines, PNG storage and retained copies;
///     128 bytes per frame account for small arrays, bitmap objects and reference slots, with 4 KiB per image for
///     palettes and image metadata. Original companion bytes are charged separately. Inspection never calls this codec.
/// </summary>
internal sealed class Bs6SceneTextureCodec : IXnGineTextureCodec
{
    private readonly IXnGineTextureCodec _inner;
    private readonly CancellationToken _cancellationToken;
    private long _chargedBytes;

    /// <summary>Creates one codec budget for one distinct placed source document.</summary>
    /// <param name="inner">The actual pixel codec.</param>
    /// <param name="cancellationToken">Cancels before header admission or pixel operations.</param>
    public Bs6SceneTextureCodec(IXnGineTextureCodec inner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _cancellationToken = cancellationToken;
    }

    /// <inheritdoc />
    public byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("Battlespire scene textures require bounded BSI records.");
    }

    /// <inheritdoc />
    public byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var headers = BsiFile.ReadHeaders(entry, name);
        long charge = 0;
        foreach (var header in headers.Images)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (header.Width <= 0 || header.Height <= 0 || header.FrameCount <= 0)
            {
                throw new InvalidDataException("A BSI image has invalid dimensions or frame count.");
            }

            var pixels = checked((long)header.Width * header.Height * header.FrameCount);
            charge = checked(charge + pixels * 16 + (long)header.FrameCount * 128 + 4096);
            if (charge > Bs6SceneMemory.TextureWorkingAllowance - _chargedBytes)
            {
                throw new NotSupportedException("BSI pixel preparation exceeds the scene texture allocation budget.");
            }
        }

        _chargedBytes += charge;
        var decoded = _inner.DecodeBsiImageFrame0(entry, name, image);
        _cancellationToken.ThrowIfCancellationRequested();
        return decoded;
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (width <= 0 || height <= 0 || (long)width * height != indices.Length ||
            (long)indices.Length * 16 > _chargedBytes)
        {
            throw new NotSupportedException("The PNG dimensions have no matching admitted BSI pixel budget.");
        }

        var encoded = _inner.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        _cancellationToken.ThrowIfCancellationRequested();
        return encoded;
    }
}
