namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     Converts a decoded 4:2:0 picture to opaque RGBA with the ITU-R BT.601 matrix at studio range (luma 16 to 235,
///     chroma centered on 128), repeating each chroma sample over its 2 x 2 block.
/// </summary>
/// <remarks>
///     Of the Brotherhood of Steel disc's 1,811 sequence headers, 1,605 have a sequence display extension and every one
///     of those declares this matrix (<c>matrix_coefficients</c> 5); the other 206 declare none and take it too. The
///     weights are the standard's in 16.16 fixed point, rounded to nearest, and chroma is repeated rather than
///     smoothed, as BMT's Bink converter does. The program itself decodes through Sony's libmpeg and libipu on the
///     console's image processor; that converter's rounding has not been measured.
/// </remarks>
internal static class Mpeg2ColorConverter
{
    private const int Half = 1 << 15;

    // 255/219 and, from Kr = 0.299 and Kb = 0.114, the chroma weights over the 224-step chroma range, times 65,536.
    private const int LumaWeight = 76309;
    private const int RedFromCr = 104597;
    private const int GreenFromCb = 25675;
    private const int GreenFromCr = 53279;
    private const int BlueFromCb = 132201;

    /// <summary>The bytes one 4:2:0 picture takes: the luma plane, then the two quarter-size chroma planes.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>The byte count.</returns>
    internal static int PlanarBytes(int width, int height) =>
        checked((width * height) + (2 * ChromaSize(width) * ChromaSize(height)));

    /// <summary>Converts one picture.</summary>
    /// <param name="planar">The luma plane, the Cb plane and the Cr plane, each without row padding.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="rgba">The destination, four bytes a pixel.</param>
    internal static void ToRgba(ReadOnlySpan<byte> planar, int width, int height, Span<byte> rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(planar.Length, PlanarBytes(width, height));
        ArgumentOutOfRangeException.ThrowIfNotEqual(rgba.Length, checked(width * height * 4));
        var chromaWidth = ChromaSize(width);
        var chromaBytes = chromaWidth * ChromaSize(height);
        var cb = planar.Slice(width * height, chromaBytes);
        var cr = planar.Slice((width * height) + chromaBytes, chromaBytes);
        for (var y = 0; y < height; y++)
        {
            var lumaRow = planar.Slice(y * width, width);
            var cbRow = cb.Slice((y >> 1) * chromaWidth, chromaWidth);
            var crRow = cr.Slice((y >> 1) * chromaWidth, chromaWidth);
            var row = rgba.Slice(y * width * 4, width * 4);
            for (var x = 0; x < width; x++)
            {
                var luma = ((lumaRow[x] - 16) * LumaWeight) + Half;
                var blue = cbRow[x >> 1] - 128;
                var red = crRow[x >> 1] - 128;
                var at = x * 4;
                row[at] = Clamp((luma + (red * RedFromCr)) >> 16);
                row[at + 1] = Clamp((luma - (blue * GreenFromCb) - (red * GreenFromCr)) >> 16);
                row[at + 2] = Clamp((luma + (blue * BlueFromCb)) >> 16);
                row[at + 3] = byte.MaxValue;
            }
        }
    }

    /// <summary>Half a size, rounded up as 4:2:0 stores it.</summary>
    private static int ChromaSize(int size) => (size + 1) / 2;

    /// <summary>Clamps a channel to a byte.</summary>
    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, byte.MaxValue);
}
