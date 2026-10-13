using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The two readings of a Shadowkey <c>.zsk</c> sky image that SETTINGS-SKY slice B1 tells apart, written here without
///     any reader's code: the cut-2 reading (width x height little-endian 0x0RGB words, each 4-bit channel times 17, the
///     skin <c>ShadowkeyMesh</c> parses), and the retired legacy viewer reading (the same stored bytes as 512 x 256
///     one-byte indices through the zone's 768-byte RGB8 <c>.pal</c>); and the two measures that separate them, the
///     count of words whose top nibble is clear and the mean absolute difference between horizontally adjacent pixels
///     over the three color channels. The Python receipt
///     <c>TestOutput/cut2-small-slices-20261003/B1/measure/sky_encoding.py</c> computes the same sums.
/// </summary>
internal static class ShadowkeySkyEncoding
{
    /// <summary>The legacy reading's width: 512 one-byte indices per row.</summary>
    public const int LegacyWidth = 512;

    /// <summary>The legacy reading's height.</summary>
    public const int LegacyHeight = 256;

    /// <summary>
    ///     The smoothness bound of the cut-2 reading: the roughest of the eight painted retail skies measures 3.074 as the
    ///     sky drawer's window shows it (3.072 on the stored block; drgnfld, ghstpass, snowline and stouttp share one
    ///     image).
    /// </summary>
    public const double SmoothBound = 3.2;

    /// <summary>
    ///     The floor of the legacy reading: the smoothest of the eight painted retail skies read that way measures 6.451
    ///     (azra, window and stored block alike), twice the smoothness bound; the others measure 68 to 73.
    /// </summary>
    public const double LegacyFloor = 6.45;

    /// <summary>The cut-2 reading: RGBA8 of little-endian 0x0RGB words, each channel nibble times 17, alpha 255.</summary>
    public static byte[] Rgb444ToRgba(ReadOnlySpan<byte> words)
    {
        var count = words.Length / 2;
        var rgba = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            var texel = BinaryPrimitives.ReadUInt16LittleEndian(words[(2 * i)..]);
            rgba[i * 4] = (byte)(((texel >> 8) & 0xF) * 17);
            rgba[i * 4 + 1] = (byte)(((texel >> 4) & 0xF) * 17);
            rgba[i * 4 + 2] = (byte)((texel & 0xF) * 17);
            rgba[i * 4 + 3] = 255;
        }

        return rgba;
    }

    /// <summary>The legacy reading: RGBA8 of every stored byte as an index into a 768-byte RGB8 palette, alpha 255.</summary>
    public static byte[] LegacyRgba(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> palette)
    {
        if (palette.Length != 768)
        {
            throw new ArgumentException("A zone palette is 768 bytes.", nameof(palette));
        }

        var rgba = new byte[bytes.Length * 4];
        for (var i = 0; i < bytes.Length; i++)
        {
            rgba[i * 4] = palette[bytes[i] * 3];
            rgba[i * 4 + 1] = palette[bytes[i] * 3 + 1];
            rgba[i * 4 + 2] = palette[bytes[i] * 3 + 2];
            rgba[i * 4 + 3] = 255;
        }

        return rgba;
    }

    /// <summary>
    ///     The exact sum of absolute differences between horizontally adjacent pixels over R, G and B, and the number of
    ///     terms (3 x (width - 1) x height).
    /// </summary>
    public static (long Sum, long Count) HorizontalDifferences(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException("The RGBA buffer does not hold width x height pixels.", nameof(rgba));
        }

        long sum = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x + 1 < width; x++)
            {
                var at = (y * width + x) * 4;
                for (var channel = 0; channel < 3; channel++)
                {
                    sum += Math.Abs(rgba[at + channel] - rgba[at + 4 + channel]);
                }
            }
        }

        return (sum, 3L * (width - 1) * height);
    }

    /// <summary>The mean of <see cref="HorizontalDifferences" />.</summary>
    public static double HorizontalMean(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var (sum, count) = HorizontalDifferences(rgba, width, height);
        return (double)sum / count;
    }

    /// <summary>How many little-endian 16-bit words have a clear top nibble (below 0x1000), of how many.</summary>
    public static (int Clear, int Words) TopNibbleClear(ReadOnlySpan<byte> words)
    {
        var count = words.Length / 2;
        var clear = 0;
        for (var i = 0; i < count; i++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(words[(2 * i)..]) < 0x1000)
            {
                clear++;
            }
        }

        return (clear, count);
    }
}
