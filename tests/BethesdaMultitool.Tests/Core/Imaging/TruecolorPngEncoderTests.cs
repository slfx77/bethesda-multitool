using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     <see cref="TruecolorPngEncoder" /> (slice S11): an RGB image is PNG color type 2 and an RGBA image color type 6, both
///     8-bit, and an independent decoder (Magick.NET through <see cref="PngImageDecoder" />) reads back every pixel.
/// </summary>
public sealed class TruecolorPngEncoderTests
{
    private static readonly byte[] Rgb = [255, 0, 0, 0, 255, 0, 0, 0, 255, 10, 20, 30];

    private static readonly byte[] Rgba = [255, 0, 0, 255, 0, 255, 0, 64, 0, 0, 255, 255, 10, 20, 30, 128];

    /// <summary>
    ///     ⚑ A 2 x 2 RGB image: IHDR says 8-bit color type 2 and the decoder returns every pixel opaque.
    ///     ⛔ Control: the RGBA image's IHDR says color type 6 and keeps its alpha.
    /// </summary>
    [Fact]
    public void Encode_WritesRgbAndRgbaTheDecoderReadsBack()
    {
        var rgb = TruecolorPngEncoder.Encode(2, 2, Rgb, false);
        var rgba = TruecolorPngEncoder.Encode(2, 2, Rgba, true);

        Assert.Equal((8, 2), ((int)rgb[24], (int)rgb[25]));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(rgb.AsSpan(16)));
        var decoded = PngImageDecoder.Decode(rgb).Pixels;
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal((Rgb[3 * i], Rgb[3 * i + 1], Rgb[3 * i + 2], (byte)255),
                (decoded[4 * i], decoded[4 * i + 1], decoded[4 * i + 2], decoded[4 * i + 3]));
        }

        // ⛔ Control: RGBA.
        Assert.Equal((8, 6), ((int)rgba[24], (int)rgba[25]));
        Assert.Equal(Rgba, PngImageDecoder.Decode(rgba).Pixels);
    }

    /// <summary>
    ///     ⚑ A pixel buffer that is not width x height x channels is refused.
    ///     ⛔ Control: the right length encodes.
    /// </summary>
    [Fact]
    public void Encode_RefusesAMismatchedBuffer()
    {
        Assert.Throws<ArgumentException>(() => TruecolorPngEncoder.Encode(2, 2, Rgb, true));

        // ⛔ Control.
        Assert.NotEmpty(TruecolorPngEncoder.Encode(2, 2, Rgb, false));
    }
}
