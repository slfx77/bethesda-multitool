using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The production <see cref="IXnGineTextureCodec" />: frame 0 through <see cref="DaggerfallTextureFile.DecodeRecord" />
///     (one record, the by-name refusal scoped to Daggerfall) or <see cref="BsiFile.Parse" />, and the PNG through
///     <see cref="IndexedPngEncoder" />. Nothing here maps an index to a color: the indices leave unchanged.
/// </summary>
internal sealed class XnGineTextureCodec : IXnGineTextureCodec
{
    /// <summary>The shared instance (the codec holds no state).</summary>
    public static XnGineTextureCodec Instance { get; } = new();

    /// <inheritdoc />
    public byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game)
    {
        var decoded = DaggerfallTextureFile.DecodeRecord(file, name, record, game);
        if (decoded.Frames.Count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' record {record} holds no frame."));
        }

        return decoded.Frames[0].Indices;
    }

    /// <inheritdoc />
    public byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image)
    {
        var file = BsiFile.Parse(entry, name);
        if (image < 0 || image >= file.Images.Count || file.Images[image].Frames.Count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds {file.Images.Count} image(s); image {image} has no frame to decode."));
        }

        return file.Images[image].Frames[0].Indices;
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency)
    {
        return IndexedPngEncoder.Encode(width, height, indices, paletteRgb, transparency);
    }
}
