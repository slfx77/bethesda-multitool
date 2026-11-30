using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using ImageMagick;

namespace BethesdaMultitool.Core.Imaging;

/// <summary>
///     Reads the published still-image formats some game trees ship beside their own: TGA (Morrowind's splash screens,
///     Fallout 3 and New Vegas Xbox 360 texture stubs), TIFF (Starfield's <c>Data\Source</c>), JPEG (Fallout Tactics),
///     BMP and GIF. Like <see cref="Formats.Png.PngImageDecoder" />, the pixel decode is Magick.NET's, since these are standards
///     rather than game formats; this class only decides which format a file is and returns RGBA.
///     <para>
///         A format is admitted only when the name and the content agree, so no game format that happens to share a
///         few leading bytes is ever routed here: JPEG by name (<c>.jpg</c>, <c>.jpeg</c>) and its SOI marker
///         <c>FF D8 FF</c>, GIF by name and <c>GIF87a</c>/<c>GIF89a</c>, TIFF by name (<c>.tif</c>, <c>.tiff</c>) and a
///         byte-order mark with 42, BMP by name and <c>BM</c>, and TGA, which has no magic, by name and a header whose
///         color-map type, image type, size and depth are TGA values. Only the first frame of a multi-frame GIF or
///         TIFF is read.
///     </para>
///     <para>
///         A TGA reaches ImageMagick without its image ID field (<see cref="WithoutTgaImageId" />): the TGA reader of
///         the ImageMagick that Magick.NET 15.0.0 ships reads that field as pixels.
///     </para>
/// </summary>
internal static class StandardImageDecoder
{
    /// <summary>
    ///     The largest edge decoded, in pixels: <c>DdsTextureDecoder</c>'s limit, so a still image is no larger than the
    ///     largest texture the gallery and the preview pane decode.
    /// </summary>
    internal const int MaximumEdge = 4096;

    /// <summary>The 18-byte TGA header.</summary>
    private const int TgaHeaderLength = 18;

    /// <summary>
    ///     The 26-byte TGA 2.0 footer: the extension area's offset, the developer directory's offset (each a
    ///     little-endian 32-bit file offset, 0 for none) and the 18-byte signature.
    /// </summary>
    private const int TgaFooterLength = 26;

    /// <summary>The footer's signature before its final NUL, as ImageMagick's TGA reader compares it.</summary>
    private static ReadOnlySpan<byte> TgaFooterSignature => "TRUEVISION-XFILE."u8;

    /// <summary>A JPEG's start-of-image marker and the first byte of the marker after it.</summary>
    private static ReadOnlySpan<byte> JpegStart => [0xFF, 0xD8, 0xFF];

    /// <summary>A little-endian TIFF's byte-order mark and 42.</summary>
    private static ReadOnlySpan<byte> TiffLittleEndian => [0x49, 0x49, 0x2A, 0x00];

    /// <summary>A big-endian TIFF's byte-order mark and 42.</summary>
    private static ReadOnlySpan<byte> TiffBigEndian => [0x4D, 0x4D, 0x00, 0x2A];

    /// <summary>
    ///     The format a file is, by its name and its first bytes, or null when it is none of them (or the two disagree).
    /// </summary>
    /// <param name="data">The file's bytes.</param>
    /// <param name="fileName">Its name; only the extension is read.</param>
    /// <returns>"TGA", "BMP", "TIFF", "JPEG" or "GIF", or null.</returns>
    public static string? FormatName(ReadOnlySpan<byte> data, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return FormatOf(data, fileName) switch
        {
            MagickFormat.Tga => "TGA",
            MagickFormat.Bmp => "BMP",
            MagickFormat.Tiff => "TIFF",
            MagickFormat.Jpeg => "JPEG",
            MagickFormat.Gif => "GIF",
            _ => null
        };
    }

    /// <summary>
    ///     Decodes the file's first frame to a single-level RGBA texture (straight alpha; opaque without one), in sRGB.
    /// </summary>
    /// <param name="data">The file's bytes.</param>
    /// <param name="fileName">Its name; only the extension is read.</param>
    /// <returns>The texture.</returns>
    /// <exception cref="InvalidDataException">
    ///     The file is not one of the formats, a TGA's image ID field runs past the end of the file
    ///     (<see cref="WithoutTgaImageId" />), an edge exceeds <see cref="MaximumEdge" /> (refused from the header,
    ///     before any pixel is decoded), or the decode produced no pixels.
    /// </exception>
    public static DecodedTexture Decode(ReadOnlySpan<byte> data, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var format = FormatOf(data, fileName)
                     ?? throw new InvalidDataException($"'{fileName}' is not a TGA, BMP, TIFF, JPEG or GIF image.");

        // A TGA's image ID field is left out before ImageMagick reads the file (WithoutTgaImageId): with it, the
        // Construction Set's TX_Guar_Body.tga drew purple where the file is tan.
        var source = format == MagickFormat.Tga ? WithoutTgaImageId(data, fileName) : data;
        try
        {
            var settings = new MagickReadSettings { Format = format };

            // The size first, from the header alone (a ping decodes no pixel): the edge limit DdsTextureDecoder keeps.
            // Starfield's Data\Source holds a 10,500 x 12,400 TIFF (TestRocksRoughWorld01.tif, 2,170,994 bytes) that
            // would otherwise decode whole on the single thumbnail worker, about 130 million pixels.
            var info = new MagickImageInfo();
            info.Read(source, settings);
            if (info.Width > MaximumEdge || info.Height > MaximumEdge)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{fileName}' is {info.Width} x {info.Height} pixels, over the {MaximumEdge}-pixel edge limit."));
            }

            using var image = new MagickImage(source, settings);

            // Rows top first whatever the file stores. ImageMagick's TGA reader already writes a bottom-left TGA (every
            // retail TGA counted) top row first and reports TopLeft (ImageMagick 7.1.1-41, measured 2026-10-21 by
            // TestOutput/thumbnails-wave1-20261021/receipts/tga_orientation.py; the orientation code of the 7.1.2-33
            // reader Magick.NET 15.0.0 ships is the same, read from its source); AutoOrient applies what a reader
            // leaves as a property instead, a JPEG's EXIF orientation.
            image.AutoOrient();

            // ImageMagick keeps a CMYK JPEG, and a CMYK or CIELab TIFF, in that color space, and its RGBA export would hand
            // cyan, magenta and yellow (or L, a and b) back as red, green and blue. Anything that is not sRGB or gray
            // (whose export repeats the gray in red, green and blue) is converted to sRGB first. Every retail file in
            // scope is sRGB or gray (Starfield's 463 TIFFs 8-bit gray, Fallout Tactics' 18 JPEGs three-component;
            // TestOutput/thumbnails-wave1-20261021/receipts/review_still_image_shapes.py).
            if (image.ColorSpace is not (ColorSpace.sRGB or ColorSpace.Gray))
            {
                image.ColorSpace = ColorSpace.sRGB;
            }

            if (!image.HasAlpha)
            {
                image.Alpha(AlphaAction.Opaque);
            }

            using var pixels = image.GetPixels();
            var rgba = pixels.ToByteArray(PixelMapping.RGBA)
                       ?? throw new InvalidDataException($"'{fileName}' decoded to no pixels.");
            var width = (int)image.Width;
            var height = (int)image.Height;
            if (rgba.LongLength != (long)width * height * 4)
            {
                throw new InvalidDataException(
                    $"'{fileName}' decoded to {rgba.LongLength} bytes for {width}x{height} RGBA.");
            }

            return DecodedTexture.FromBaseLevel(rgba, width, height, false);
        }
        catch (MagickException error)
        {
            throw new InvalidDataException($"'{fileName}' is not a readable {FormatName(data, fileName)} image: " +
                                           error.Message, error);
        }
    }

    /// <summary>The Magick.NET format a file's name and first bytes agree on, or null.</summary>
    private static MagickFormat? FormatOf(ReadOnlySpan<byte> data, string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".jpg" or ".jpeg" when data.StartsWith(JpegStart) => MagickFormat.Jpeg,
            ".gif" when data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8) => MagickFormat.Gif,
            ".tif" or ".tiff" when data.StartsWith(TiffLittleEndian) || data.StartsWith(TiffBigEndian)
                => MagickFormat.Tiff,
            ".bmp" when data.StartsWith("BM"u8) => MagickFormat.Bmp,
            ".tga" when IsTgaHeader(data) => MagickFormat.Tga,
            _ => null
        };
    }

    /// <summary>
    ///     Whether the first 18 bytes read as a TGA header: color-map type 0 or 1, image type 1, 2, 3, 9, 10 or 11, a
    ///     non-zero width and height, and a pixel depth of 8, 15, 16, 24 or 32.
    /// </summary>
    private static bool IsTgaHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < TgaHeaderLength || data[1] is not (0 or 1) || data[2] is not (1 or 2 or 3 or 9 or 10 or 11))
        {
            return false;
        }

        var width = data[12] | (data[13] << 8);
        var height = data[14] | (data[15] << 8);
        return width > 0 && height > 0 && data[16] is 8 or 15 or 16 or 24 or 32;
    }

    /// <summary>
    ///     The TGA as ImageMagick is handed it: the file itself when it has no image ID field (byte 0, the field's
    ///     length, is 0), else a copy of the same image without the field.
    ///     <para>
    ///         ImageMagick 7.1.2-32 to 7.1.2-35 clear the header record right after they read its first byte, the ID
    ///         length (coders/tga.c, ReadTGAImage: <c>memset(&amp;tga_info, 0, ...)</c> follows
    ///         <c>ReadBlob(image, 1, &amp;tga_info.id_length)</c>; 7.1.2-31 has no clear, 7.1.2-36 clears before the
    ///         read). They therefore never skip the field and read it as the first pixels, so every pixel is read from
    ///         the bytes one ID length before its own: in a 24-bit file, with an ID of 3k + 1 bytes the drawn red,
    ///         green and blue are the stored green, blue and the previous pixel's red (the Construction Set's
    ///         TX_Guar_Body.tga, ID 16, tan 158, 123, 93 on average, drew 123, 93, 158), with 3k + 2 bytes they are
    ///         the stored blue, red and green, and with 3k bytes the picture moves by k pixels with no change of hue.
    ///         Magick.NET 15.0.0 ships 7.1.2-33. Each Construction Set disc holds 75 such files, all in Data
    ///         Files\Textures (70 with a length that is no multiple of 3).
    ///     </para>
    ///     <para>
    ///         The field is free text of 0 to 255 bytes that no pixel depends on, so the copy decodes to the file's own
    ///         image under any ImageMagick: byte 0 is 0, the field after the 18-byte header is left out, and a TGA 2.0
    ///         footer's two offsets move back by the field's length (<see cref="MoveTgaOffset" />). ImageMagick seeks
    ///         the extension area by its offset and reads its attributes type there, which keeps or drops the alpha
    ///         channel; the developer directory's offset moves with it, unread. The offsets inside the extension area
    ///         (color correction, postage stamp, scan-line table) and the developer tags are copied as stored:
    ///         ImageMagick's reader reads none of them.
    ///     </para>
    /// </summary>
    /// <param name="data">A file whose first 18 bytes <see cref="IsTgaHeader" /> admits.</param>
    /// <param name="fileName">Its name, for the message.</param>
    /// <returns>The file, or the copy without its image ID field.</returns>
    /// <exception cref="InvalidDataException">The ID field runs past the end of the file.</exception>
    internal static ReadOnlySpan<byte> WithoutTgaImageId(ReadOnlySpan<byte> data, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (data.Length < TgaHeaderLength || data[0] == 0)
        {
            return data;
        }

        var idLength = data[0];
        var fieldEnd = TgaHeaderLength + idLength;
        if (data.Length < fieldEnd)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' is a TGA whose {idLength}-byte image ID field runs past its {data.Length} bytes."));
        }

        var copy = new byte[data.Length - idLength];
        data[..TgaHeaderLength].CopyTo(copy);
        copy[0] = 0;
        data[fieldEnd..].CopyTo(copy.AsSpan(TgaHeaderLength));

        // ImageMagick looks for the footer only when the 26 bytes before the end start at or after byte 18, so a
        // footer found here lies wholly after the dropped field.
        if (HasTgaFooter(copy))
        {
            var footer = copy.AsSpan(copy.Length - TgaFooterLength);
            MoveTgaOffset(footer[..4], idLength);
            MoveTgaOffset(footer[4..8], idLength);
        }

        return copy;
    }

    /// <summary>
    ///     Whether the file ends in a TGA 2.0 footer that ImageMagick's reader finds: at least 18 bytes before it, then
    ///     the two offsets, <c>TRUEVISION-XFILE.</c> in any letter case (the reader's comparison) and a NUL.
    /// </summary>
    private static bool HasTgaFooter(ReadOnlySpan<byte> data) =>
        data.Length >= TgaHeaderLength + TgaFooterLength && data[^1] == 0 &&
        Ascii.EqualsIgnoreCase(data[^18..^1], TgaFooterSignature);

    /// <summary>
    ///     Rewrites one footer offset for a copy without an <paramref name="idLength" />-byte image ID field: an offset
    ///     at or past the field's end moves back by its length, an offset inside the field is cleared (the bytes it
    ///     named are gone, and 0 is the format's "none"), and any other (0, or a header byte) is kept.
    /// </summary>
    /// <param name="word">The offset's four bytes, little-endian.</param>
    /// <param name="idLength">The dropped field's length.</param>
    private static void MoveTgaOffset(Span<byte> word, int idLength)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(word);
        if (offset >= (uint)(TgaHeaderLength + idLength))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(word, offset - (uint)idLength);
        }
        else if (offset >= TgaHeaderLength)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(word, 0);
        }
    }
}
