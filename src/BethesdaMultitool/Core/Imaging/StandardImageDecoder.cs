using System.Globalization;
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
    ///     The file is not one of the formats, an edge exceeds <see cref="MaximumEdge" /> (refused from the header, before
    ///     any pixel is decoded), or the decode produced no pixels.
    /// </exception>
    public static DecodedTexture Decode(ReadOnlySpan<byte> data, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var format = FormatOf(data, fileName)
                     ?? throw new InvalidDataException($"'{fileName}' is not a TGA, BMP, TIFF, JPEG or GIF image.");
        try
        {
            var settings = new MagickReadSettings { Format = format };

            // The size first, from the header alone (a ping decodes no pixel): the edge limit DdsTextureDecoder keeps.
            // Starfield's Data\Source holds a 10,500 x 12,400 TIFF (TestRocksRoughWorld01.tif, 2,170,994 bytes) that
            // would otherwise decode whole on the single thumbnail worker, about 130 million pixels.
            var info = new MagickImageInfo();
            info.Read(data, settings);
            if (info.Width > MaximumEdge || info.Height > MaximumEdge)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{fileName}' is {info.Width} x {info.Height} pixels, over the {MaximumEdge}-pixel edge limit."));
            }

            using var image = new MagickImage(data, settings);

            // Rows top first whatever the file stores. ImageMagick's TGA reader already writes a bottom-left TGA (every
            // retail TGA counted) top row first and reports TopLeft (ImageMagick 7.1.1-41, measured 2026-10-21 by
            // TestOutput/thumbnails-wave1-20261021/receipts/tga_orientation.py); AutoOrient applies what a reader leaves
            // as a property instead, a JPEG's EXIF orientation.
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
}
