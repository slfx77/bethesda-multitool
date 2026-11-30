using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     TGA-IDFIELD: a TGA's image ID field (as many bytes of free text after the 18-byte header as header byte 0 says)
///     is skipped, never read as pixels. ImageMagick 7.1.2-32 to 7.1.2-35 (Magick.NET 15.0.0 ships 7.1.2-33) read it as
///     pixels, which drew the Construction Set's TX_Guar_Body.tga (ID 16) purple where the file is tan, so
///     <see cref="StandardImageDecoder" /> hands ImageMagick the file without the field. Synthetic files only.
/// </summary>
public sealed class StandardImageDecoderTgaImageIdTests
{
    // A 2 x 2 24-bit image stored bottom row first (descriptor 0: origin bottom left), B G R per pixel.
    private static readonly byte[] BottomRowFirstBgr =
    [
        93, 123, 158, 107, 145, 73, // the bottom row: tan, then green
        85, 114, 150, 77, 107, 128 // the top row
    ];

    // Its RGBA, top row first: what the file decodes to whatever the length of its ID field.
    private static readonly byte[] ExpectedRgba =
    [
        150, 114, 85, 255, 128, 107, 77, 255,
        158, 123, 93, 255, 73, 145, 107, 255
    ];

    /// <summary>
    ///     The same 2 x 2 image behind an ID field of 0 to 255 bytes decodes to the same pixels. The rows that
    ///     discriminate are the ones the broken ImageMagick reader read wrong: 1 and 16 bytes (3k + 1,
    ///     TX_Guar_Body.tga's 16), 2 and 17 (3k + 2), 3 (a whole pixel) and the largest, 255; a reader that starts the
    ///     pixels at byte 18 draws the ID text there instead. The 0 row is a control, the file without the field,
    ///     which the broken reader and the fixed decoder both read right.
    /// </summary>
    /// <param name="idLength">The ID field's length, header byte 0.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(255)]
    public void Decode_SkipsTheImageIdField(int idLength)
    {
        var file = Tga24(2, 2, IdText(idLength), BottomRowFirstBgr);

        Assert.Equal("TGA", StandardImageDecoder.FormatName(file, "TX_Guar_Body.tga"));
        var texture = StandardImageDecoder.Decode(file, "TX_Guar_Body.tga");

        Assert.Equal((2, 2), (texture.Width, texture.Height));
        Assert.Equal(ExpectedRgba, texture.Pixels);
    }

    /// <summary>
    ///     A 32-bit TGA with a TGA 2.0 extension area and footer: ImageMagick reads the extension area at the offset
    ///     the footer states, and its attributes type (the area's last byte) keeps the alpha channel (3, straight
    ///     alpha) or drops it (0, no alpha: the pixel draws opaque). With a 5-byte ID field the copy handed to
    ///     ImageMagick has that offset moved back by 5, so the area is found and the ID bytes are no pixel. The rows
    ///     without an ID field are controls: they show the reader honors the attributes type at all. The rows with
    ///     one discriminate: a copy that kept the stated offset would miss the area (its first word is no longer 495
    ///     there), keep the alpha and draw 64 in the (5, 0) row; a reader that reads the ID as pixels draws the ID
    ///     text in both.
    /// </summary>
    /// <param name="idLength">The ID field's length.</param>
    /// <param name="attributesType">The extension area's attributes type.</param>
    /// <param name="alpha">The alpha the pixel decodes to.</param>
    [Theory]
    [InlineData(0, 0, 255)]
    [InlineData(0, 3, 64)]
    [InlineData(5, 0, 255)]
    [InlineData(5, 3, 64)]
    public void Decode_FindsTheExtensionAreaBehindAnImageIdField(int idLength, byte attributesType, byte alpha)
    {
        var id = IdText(idLength);
        byte[] pixel = [10, 20, 30, 64]; // B G R A
        var extensionOffset = 18 + id.Length + pixel.Length;
        var file = Tga32WithExtension(id, pixel, extensionOffset, attributesType);

        var texture = StandardImageDecoder.Decode(file, "alpha.tga");

        Assert.Equal((1, 1), (texture.Width, texture.Height));
        Assert.Equal(new byte[] { 30, 20, 10, alpha }, texture.Pixels);
    }

    /// <summary>
    ///     The copy without the field, byte for byte: byte 0 cleared, the 4 ID bytes gone, the pixel after the header,
    ///     and the footer's extension offset moved from 25 to 21 while its developer offset, which named a byte of the
    ///     dropped field (19), is cleared. A file without an ID field comes back as it is. Near miss: a copy that kept
    ///     the offsets would name byte 25, 4 bytes into the copy's footer (which starts at 21 there, where the file's
    ///     started at 25), and byte 19, a byte of the copy's pixel; one that moved the developer offset rather than
    ///     clearing it would name byte 15, inside the header.
    /// </summary>
    [Fact]
    public void WithoutTgaImageId_DropsTheFieldAndMovesTheFooterOffsets()
    {
        var id = IdText(4);
        byte[] pixel = [1, 2, 3];
        var file = WithFooter([.. Header24(1, 1, id.Length), .. id, .. pixel], 25, 19);

        var copy = StandardImageDecoder.WithoutTgaImageId(file, "a.tga").ToArray();

        byte[] expected = WithFooter([.. Header24(1, 1, 0), .. pixel], 21, 0);
        Assert.Equal(expected, copy);
        Assert.Equal(file.Length - 4, copy.Length);

        var plain = Tga24(1, 1, [], pixel);
        Assert.Equal(plain, StandardImageDecoder.WithoutTgaImageId(plain, "b.tga").ToArray());
    }

    /// <summary>
    ///     An ID field longer than the file: refused with the reason, as an <see cref="InvalidDataException" />. Near
    ///     miss: a reader that starts the pixels at byte 18 decodes a pixel from the ID bytes and returns an image.
    /// </summary>
    [Fact]
    public void Decode_RefusesAnImageIdFieldThatRunsPastTheEnd()
    {
        var file = Header24(1, 1, 40).Concat(IdText(12)).ToArray();

        var error = Assert.Throws<InvalidDataException>(() => StandardImageDecoder.Decode(file, "short.tga"));
        Assert.Contains("image ID field", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The ID text: TX_Guar_Body.tga's own ID, repeated or cut to <paramref name="length" /> bytes.</summary>
    private static byte[] IdText(int length)
    {
        var text = Encoding.ASCII.GetBytes("TX_Guar_Body.tga");
        var id = new byte[length];
        for (var i = 0; i < length; i++)
        {
            id[i] = text[i % text.Length];
        }

        return id;
    }

    /// <summary>The 18-byte header of an uncompressed 24-bit true-color TGA, origin bottom left.</summary>
    private static byte[] Header24(int width, int height, int idLength)
    {
        var header = new byte[18];
        header[0] = (byte)idLength;
        header[2] = 2; // uncompressed true color
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)height);
        header[16] = 24;
        return header;
    }

    /// <summary>An uncompressed 24-bit TGA: header, ID field, then the bottom-row-first B G R pixels.</summary>
    private static byte[] Tga24(int width, int height, byte[] id, byte[] bottomRowFirstBgr) =>
        [.. Header24(width, height, id.Length), .. id, .. bottomRowFirstBgr];

    /// <summary>
    ///     A 1 x 1 uncompressed 32-bit TGA (descriptor 0x08: eight alpha bits, origin bottom left), then a 495-byte TGA
    ///     2.0 extension area (its size word first, its attributes type last) and the footer naming it.
    /// </summary>
    private static byte[] Tga32WithExtension(byte[] id, byte[] bgra, int extensionOffset, byte attributesType)
    {
        var header = new byte[18];
        header[0] = (byte)id.Length;
        header[2] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), 1);
        header[16] = 32;
        header[17] = 0x08;
        var extension = new byte[495];
        BinaryPrimitives.WriteUInt16LittleEndian(extension, 495);
        extension[494] = attributesType;
        return WithFooter([.. header, .. id, .. bgra, .. extension], (uint)extensionOffset, 0);
    }

    /// <summary>The bytes followed by a TGA 2.0 footer with the two offsets.</summary>
    private static byte[] WithFooter(byte[] body, uint extensionOffset, uint developerOffset)
    {
        var footer = new byte[26];
        BinaryPrimitives.WriteUInt32LittleEndian(footer, extensionOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(footer.AsSpan(4), developerOffset);
        "TRUEVISION-XFILE."u8.CopyTo(footer.AsSpan(8));
        return [.. body, .. footer];
    }
}
