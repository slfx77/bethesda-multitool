using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Imaging;

/// <summary>
///     Writes 8-bit palette images as PNG color type 3 (cut-1c plan section 2, <c>Imaging/IndexedPngEncoder.cs</c>): the
///     signature, <c>IHDR</c>, <c>PLTE</c>, <c>tRNS</c> only when the caller declares transparency, one <c>IDAT</c> and
///     <c>IEND</c>, each chunk closed by its CRC-32. The indices are written unchanged, one byte per pixel, and the palette
///     colors exactly as the caller expanded them, so a classic indexed texture becomes a standard image without any
///     color quantization or pixel conversion.
/// </summary>
/// <remarks>
///     <para>
///         Layout (PNG specification, second edition): <c>IHDR</c> holds the width and height (big-endian), bit depth 8,
///         color type 3, compression 0, filter 0 and interlace 0. <c>PLTE</c> holds 1 to 256 RGB triples in index order.
///         <c>tRNS</c>, when present, holds one alpha byte for each of the first entries (at most as many as the palette
///         has); the entries it omits stay opaque. The image data is every row prefixed with filter type 0 (None),
///         compressed as one zlib stream. The CRC-32 is the ISO 3309 polynomial over each chunk's type and data
///         (<see cref="PkZipParser.ComputeCrc32" />, the same CRC PKZIP stores).
///     </para>
///     <para>
///         Every index must name a palette entry: a PNG decoder may reject or blacken an out-of-range index, so the
///         encoder refuses one instead of writing an image whose pixels depend on the decoder.
///     </para>
/// </remarks>
internal static class IndexedPngEncoder
{
    /// <summary>The most palette entries an 8-bit PNG can index.</summary>
    public const int MaximumEntries = 256;

    /// <summary>The PNG color type of a palette image.</summary>
    public const byte PaletteColorType = 3;

    /// <summary>The bit depth this encoder writes.</summary>
    public const byte BitDepth = 8;

    /// <summary>The 8-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Encodes an indexed image (see the type remarks).</summary>
    /// <param name="width">The positive width in pixels.</param>
    /// <param name="height">The positive height in pixels.</param>
    /// <param name="indices">Row-major palette indices, exactly <paramref name="width" /> x <paramref name="height" /> bytes.</param>
    /// <param name="paletteRgb">The palette as RGB triples in index order: 1 to 256 entries.</param>
    /// <param name="transparency">
    ///     The <c>tRNS</c> alpha bytes for the first entries, or empty to write no <c>tRNS</c> chunk (every entry opaque).
    /// </param>
    /// <returns>The complete PNG file.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive, or an index names no palette entry.</exception>
    /// <exception cref="ArgumentException">The index count, palette length or transparency length is inconsistent.</exception>
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height != indices.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"An indexed image of {width}x{height} needs {(long)width * height} indices, not {indices.Length}."),
                nameof(indices));
        }

        if (paletteRgb.Length == 0 || paletteRgb.Length % 3 != 0 || paletteRgb.Length / 3 > MaximumEntries)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A PLTE holds 1 to {MaximumEntries} RGB triples; {paletteRgb.Length} bytes is not that."),
                nameof(paletteRgb));
        }

        var entries = paletteRgb.Length / 3;
        if (transparency.Length > entries)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A tRNS chunk holds at most one alpha byte per palette entry ({entries}), not {transparency.Length}."),
                nameof(transparency));
        }

        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] >= entries)
            {
                throw new ArgumentOutOfRangeException(nameof(indices), indices[i], string.Create(
                    CultureInfo.InvariantCulture,
                    $"Pixel {i} names palette entry {indices[i]}, but the palette has {entries} entries."));
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = BitDepth;
        header[9] = PaletteColorType;
        using var output = new MemoryStream();
        output.Write(Signature);
        WriteChunk(output, "IHDR"u8, header);
        WriteChunk(output, "PLTE"u8, paletteRgb);
        if (!transparency.IsEmpty)
        {
            WriteChunk(output, "tRNS"u8, transparency);
        }

        WriteChunk(output, "IDAT"u8, Deflate(width, height, indices));
        WriteChunk(output, "IEND"u8, ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    /// <summary>The zlib stream of every row, each prefixed with filter type 0.</summary>
    private static byte[] Deflate(int width, int height, ReadOnlySpan<byte> indices)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[width + 1];
            for (var y = 0; y < height; y++)
            {
                row[0] = 0;
                indices.Slice(y * width, width).CopyTo(row.AsSpan(1));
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
