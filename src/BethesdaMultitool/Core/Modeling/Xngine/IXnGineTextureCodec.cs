using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     Every pixel operation the XnGine readers perform on a texture (cut-1c plan decision D9): decoding a TEXTURE record's
///     or a BSI image's frame 0 into palette indices, and writing indices plus an expanded palette as an indexed PNG. The
///     readers call it only on a conversion read; an inspection read builds each image from record headers alone, so an
///     inspection that reached this interface would be decoding pixels, which the Shared reader contract forbids. The
///     seam exists so a test can prove exactly that with a spy.
/// </summary>
internal interface IXnGineTextureCodec
{
    /// <summary>The palette indices of frame 0 of a TEXTURE record, row-major, width x height bytes.</summary>
    /// <param name="file">The whole TEXTURE file.</param>
    /// <param name="name">Its file name.</param>
    /// <param name="record">The record index.</param>
    /// <param name="game">The game the file belongs to (Daggerfall alone refuses its three malformed names).</param>
    /// <exception cref="NotSupportedException">A Daggerfall file refused by name.</exception>
    /// <exception cref="InvalidDataException">The record does not decode, or has no frame.</exception>
    byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game);

    /// <summary>The palette indices of frame 0 of image <paramref name="image" /> of a BSI entry, row-major.</summary>
    /// <param name="entry">The whole (decompressed) BSI entry.</param>
    /// <param name="name">Its name.</param>
    /// <param name="image">The image index.</param>
    /// <exception cref="InvalidDataException">The entry does not decode, or has no such image.</exception>
    byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image);

    /// <summary>An indexed PNG (color type 3, 8-bit) of the indices, with the palette's RGB triples as PLTE.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="indices">Row-major palette indices.</param>
    /// <param name="paletteRgb">The expanded palette as RGB triples.</param>
    /// <param name="transparency">The tRNS alpha bytes, or empty for none.</param>
    byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency);
}
