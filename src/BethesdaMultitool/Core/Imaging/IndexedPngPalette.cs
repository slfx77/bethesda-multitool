using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Imaging;

/// <summary>
///     Draws an indexed PNG (color type 3) through another palette of the same length by replacing its <c>PLTE</c> chunk
///     and keeping every other byte: the signature, <c>IHDR</c>, <c>tRNS</c>, the image data (so every pixel keeps its
///     index exactly, with no decode and no re-encode) and <c>IEND</c>, in their order.
/// </summary>
/// <remarks>
///     <para>
///         The replaced chunk is written as <see cref="IndexedPngEncoder" /> writes one: big-endian length, type, data and
///         the CRC-32 of type and data (<see cref="PkZipParser.ComputeCrc32" />). So a replacement palette equal to the old
///         one returns the input byte for byte, which is what makes a full-light Battlespire variant the very image the
///         unlit document carries (<c>BsiDisplayPalette.FromLightRampRow</c> at row 31).
///     </para>
///     <para>
///         Refused (<see cref="InvalidDataException" />): bytes that are not a PNG, an <c>IHDR</c> that is not first or not
///         color type 3, a chunk that runs past the end, no <c>PLTE</c> or two of them, no <c>IEND</c>, or bytes after
///         <c>IEND</c>. A replacement of another length is refused (<see cref="ArgumentException" />): a shorter palette
///         could leave an index without an entry and a longer one would disagree with <c>tRNS</c>.
///     </para>
/// </remarks>
internal static class IndexedPngPalette
{
    /// <summary>Bytes in the PNG signature.</summary>
    private const int SignatureLength = 8;

    /// <summary>A chunk's length, type and CRC around its data.</summary>
    private const int ChunkOverhead = 12;

    /// <summary>Bytes in an <c>IHDR</c> payload.</summary>
    private const int HeaderLength = 13;

    /// <summary>The 8-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Replaces the palette of an indexed PNG (see the type remarks).</summary>
    /// <param name="png">The complete PNG file.</param>
    /// <param name="paletteRgb">The replacement PLTE payload: RGB triples, exactly as long as the PNG's own.</param>
    /// <returns>The PNG drawn through the replacement palette.</returns>
    /// <exception cref="InvalidDataException">The bytes are not an indexed PNG this type can rewrite.</exception>
    /// <exception cref="ArgumentException">The replacement is not the PNG's own PLTE length.</exception>
    public static byte[] Replace(ReadOnlySpan<byte> png, ReadOnlySpan<byte> paletteRgb)
    {
        if (png.Length < SignatureLength || !png[..SignatureLength].SequenceEqual(Signature))
        {
            throw new InvalidDataException("The bytes are not a PNG: the signature is missing.");
        }

        using var output = new MemoryStream(png.Length);
        output.Write(Signature);
        var position = SignatureLength;
        var sawHeader = false;
        var replaced = false;
        var ended = false;
        while (position < png.Length)
        {
            if (position + ChunkOverhead > png.Length)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The PNG ends inside the chunk header at {position}."));
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(png[position..]);
            if (length > int.MaxValue || position + ChunkOverhead + (long)length > png.Length)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The PNG chunk at {position} declares {length} bytes, past the end of the file."));
            }

            var type = png.Slice(position + 4, 4);
            var data = png.Slice(position + 8, (int)length);
            var chunkLength = ChunkOverhead + (int)length;
            if (!sawHeader)
            {
                if (!type.SequenceEqual("IHDR"u8) || data.Length != HeaderLength ||
                    data[9] != IndexedPngEncoder.PaletteColorType)
                {
                    throw new InvalidDataException("The PNG does not open with the IHDR of an indexed (color type 3) image.");
                }

                sawHeader = true;
            }

            if (type.SequenceEqual("PLTE"u8))
            {
                if (replaced)
                {
                    throw new InvalidDataException("The PNG carries two PLTE chunks.");
                }

                if (paletteRgb.Length != data.Length)
                {
                    throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                        $"The replacement palette is {paletteRgb.Length} bytes; the PNG's own PLTE is {data.Length}."),
                        nameof(paletteRgb));
                }

                WriteChunk(output, "PLTE"u8, paletteRgb);
                replaced = true;
            }
            else
            {
                output.Write(png.Slice(position, chunkLength));
            }

            position += chunkLength;
            if (type.SequenceEqual("IEND"u8))
            {
                ended = true;
                break;
            }
        }

        if (!replaced || !ended || position != png.Length)
        {
            throw new InvalidDataException(
                "The PNG lacks a PLTE or an IEND chunk, or carries bytes after IEND, so its palette is not replaced.");
        }

        return output.ToArray();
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
