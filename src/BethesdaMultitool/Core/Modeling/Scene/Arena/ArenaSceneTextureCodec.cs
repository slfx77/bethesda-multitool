using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The production <see cref="IArenaSceneTextureCodec" />: images through <see cref="ArenaImgDecoder.Decode" />, the
///     decoder the 3D pane and <c>classic level export</c> use, a flat's <c>.DFA</c> frames through
///     <see cref="ArenaDfaDecoder.Decode" />, the decoder <c>sprite render</c> uses, and the PNG through
///     <see cref="IndexedPngEncoder" />. Nothing here maps an index to a color: the indices leave unchanged.
/// </summary>
internal sealed class ArenaSceneTextureCodec : IArenaSceneTextureCodec
{
    /// <summary>The shared instance (the codec holds no state).</summary>
    public static ArenaSceneTextureCodec Instance { get; } = new();

    /// <inheritdoc />
    public IndexedBitmap DecodeImage(ReadOnlySpan<byte> file, string fileName, int image)
    {
        var decoded = ArenaImgDecoder.Decode(file, fileName);
        if (image < 0 || image >= decoded.Images.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' holds {decoded.Images.Count} image(s); image {image} does not exist."));
        }

        return decoded.Images[image];
    }

    /// <inheritdoc />
    public IndexedBitmap DecodeDfaFrame(ReadOnlySpan<byte> file, string fileName, int frame)
    {
        var frames = ArenaDfaDecoder.Decode(file);
        if (frame < 0 || frame >= frames.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' holds {frames.Count} frame(s); frame {frame} does not exist."));
        }

        return frames[frame];
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency)
    {
        return IndexedPngEncoder.Encode(width, height, indices, paletteRgb, transparency);
    }
}
