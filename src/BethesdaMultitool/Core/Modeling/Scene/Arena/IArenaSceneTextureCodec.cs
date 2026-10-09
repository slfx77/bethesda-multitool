using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     Every pixel operation the Arena scene readers perform: decoding one image of an <c>.IMG</c> or one tile of a
///     <c>.SET</c>, or one frame of a flat's <c>.DFA</c>, into palette indices, and writing indices plus an expanded palette
///     as an indexed PNG. The readers call it only on a conversion read; an inspection read builds every image from
///     <c>ArenaImgDecoder.ReadLayout</c> or the <c>.DFA</c> header alone, and the seam lets a test prove that with a spy.
/// </summary>
internal interface IArenaSceneTextureCodec
{
    /// <summary>The palette indices of image <paramref name="image" /> of a file, as <c>ArenaImgDecoder.Decode</c> returns it.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="fileName">Its name, which selects the .SET and raw-dimension handling.</param>
    /// <param name="image">The image (a .SET's tile) index.</param>
    /// <returns>The image.</returns>
    /// <exception cref="InvalidDataException">The file does not decode, or holds no such image.</exception>
    IndexedBitmap DecodeImage(ReadOnlySpan<byte> file, string fileName, int image);

    /// <summary>The palette indices of frame <paramref name="frame" /> of a <c>.DFA</c>, as <c>ArenaDfaDecoder.Decode</c> returns it.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="fileName">Its name, for messages.</param>
    /// <param name="frame">The frame index.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">The file does not decode, or holds no such frame.</exception>
    IndexedBitmap DecodeDfaFrame(ReadOnlySpan<byte> file, string fileName, int frame);

    /// <summary>An indexed PNG (color type 3, 8-bit) of the indices, with the palette's RGB triples as PLTE.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="indices">Row-major palette indices.</param>
    /// <param name="paletteRgb">The expanded palette as RGB triples.</param>
    /// <param name="transparency">The tRNS alpha bytes, or empty for none.</param>
    /// <returns>The PNG.</returns>
    byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency);
}
