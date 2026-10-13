using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Imaging;

/// <summary>
///     Writes 8-bit RGB or RGBA images as PNG color type 2 or 6, the truecolor counterpart of
///     <see cref="IndexedPngEncoder" />: the signature, <c>IHDR</c>, one <c>IDAT</c> and <c>IEND</c>, each chunk closed by
///     its CRC-32. The pixels are written unchanged.
/// </summary>
/// <remarks>
///     <para>
///         Layout (PNG specification, second edition): <c>IHDR</c> holds the width and height (big-endian), bit depth 8,
///         color type 2 (RGB) or 6 (RGBA), compression 0, filter 0 and interlace 0. The image data is every row prefixed
///         with filter type 0 (None), compressed as one zlib stream, and the CRC-32 is the ISO 3309 polynomial over each
///         chunk's type and data (<see cref="PkZipParser.ComputeCrc32" />), as the indexed encoder writes them.
///     </para>
///     <para>
///         Filter None, measured (S11 scratch/scripts/bake_sizes.py, the lit Brotherhood of Steel world bakes, zlib level
///         6): on BAR's 41 lit textures it writes 1,160,710 bytes, against 1,357,952 under Sub, 1,494,049 under Up,
///         1,424,802 under Paeth and 1,443,341 for the per-row minimum-sum heuristic: the dithered palette textures gain
///         nothing from prediction.
///     </para>
/// </remarks>
internal static class TruecolorPngEncoder
{
    /// <summary>The PNG color type of an RGB image.</summary>
    public const byte RgbColorType = 2;

    /// <summary>The PNG color type of an RGBA image.</summary>
    public const byte RgbaColorType = 6;

    /// <summary>The bit depth this encoder writes.</summary>
    public const byte BitDepth = 8;

    /// <summary>The 8-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Encodes a truecolor image (see the type remarks).</summary>
    /// <param name="width">The positive width in pixels.</param>
    /// <param name="height">The positive height in pixels.</param>
    /// <param name="pixels">Row-major RGB triples, or RGBA quadruples with <paramref name="alpha" />.</param>
    /// <param name="alpha">True for RGBA (color type 6), false for RGB (color type 2).</param>
    /// <returns>The complete PNG file.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    /// <exception cref="ArgumentException">The pixel count is not width x height x channels.</exception>
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> pixels, bool alpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var channels = alpha ? 4 : 3;
        if ((long)width * height * channels != pixels.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width}x{height} image of {channels} channels needs {(long)width * height * channels} bytes, not {pixels.Length}."),
                nameof(pixels));
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = BitDepth;
        header[9] = alpha ? RgbaColorType : RgbColorType;
        using var output = new MemoryStream();
        output.Write(Signature);
        WriteChunk(output, "IHDR"u8, header);
        WriteChunk(output, "IDAT"u8, Deflate(width * channels, height, pixels));
        WriteChunk(output, "IEND"u8, ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    /// <summary>The zlib stream of every row, each prefixed with filter type 0.</summary>
    private static byte[] Deflate(int rowBytes, int height, ReadOnlySpan<byte> pixels)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[rowBytes + 1];
            for (var y = 0; y < height; y++)
            {
                row[0] = 0;
                pixels.Slice(y * rowBytes, rowBytes).CopyTo(row.AsSpan(1));
                zlib.Write(row, 0, row.Length);
            }
        }

        return compressed.ToArray();
    }

    /// <summary>Writes one chunk: big-endian length, type, data, and the CRC-32 of type and data.</summary>
    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var body = new byte[4 + data.Length];
        type.CopyTo(body);
        data.CopyTo(body.AsSpan(4));
        var word = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word, 0, 4);
        output.Write(body, 0, body.Length);
        BinaryPrimitives.WriteUInt32BigEndian(word, PkZipParser.ComputeCrc32(body));
        output.Write(word, 0, 4);
    }
}
