namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>Which of its forms <see cref="ArenaImgDecoder.Decode" /> reads a file as.</summary>
internal enum ArenaImgForm
{
    /// <summary>A <c>.SET</c>: concatenated raw 64 x 64 tiles.</summary>
    SetTiles,

    /// <summary>A headerless <c>.IMG</c> whose dimensions the reference's raw-dimension table names.</summary>
    HeaderlessTable,

    /// <summary>Any other 4,096-byte file: a raw 64 x 64 wall texture.</summary>
    RawWall,

    /// <summary>A <c>.IMG</c> with the 12-byte positioned header.</summary>
    Headered
}

/// <summary>
///     How <see cref="ArenaImgDecoder.Decode" /> would lay a file out, read without decoding a pixel
///     (<see cref="ArenaImgDecoder.ReadLayout" />): the scene readers build an image's descriptor from it on an inspection
///     read, which must decode nothing.
/// </summary>
/// <param name="Form">The form the decoder dispatches to.</param>
/// <param name="Width">The width of every image the decoder returns.</param>
/// <param name="Height">The height of every image the decoder returns.</param>
/// <param name="ImageCount">The images the decoder returns: a .SET's tile count, else 1.</param>
/// <param name="Compression">A headered image's compression type (0 raw, 2 RLE, 4 LZSS, 8 LZHUF); 0 otherwise.</param>
/// <param name="DataOffset">Where the pixel data starts (12 for a headered image, else 0).</param>
/// <param name="DataLength">A headered image's declared data length; the pixel bytes of the other forms.</param>
/// <param name="PaletteOffset">Where a headered image's embedded 768-byte palette starts, or null when it has none.</param>
internal sealed record ArenaImgLayout(
    ArenaImgForm Form,
    int Width,
    int Height,
    int ImageCount,
    int Compression,
    int DataOffset,
    int DataLength,
    int? PaletteOffset);
