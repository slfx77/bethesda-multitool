using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     A synthetic AUTOMAP.IMG for the automap tests, written from the layout ACD.EXE reads (0000:2D9D..2DB4): the 12-byte
///     .IMG header (x, y, width, height, flags, data length), the data, then the 768-byte 6-bit palette at 12 + the data
///     length. Entry i is (i &amp; 0x3F, (i &gt;&gt; 2) &amp; 0x3F, 63 - (i &amp; 0x3F)), so every index the automap draws has
///     its own color.
/// </summary>
internal static class ArenaAutomapTestData
{
    /// <summary>The image's width and height (2 x 1, two pixel bytes).</summary>
    public const int ImageWidth = 2;

    /// <summary>The 6-bit components of palette entry <paramref name="index" />.</summary>
    /// <param name="index">The entry.</param>
    /// <param name="shift">Added to every component, modulo 64 (a second, different palette).</param>
    /// <returns>The components.</returns>
    public static (byte R, byte G, byte B) Vga(int index, int shift = 0)
    {
        return ((byte)((index + shift) & 0x3F), (byte)(((index >> 2) + shift) & 0x3F),
            (byte)((63 - (index & 0x3F) + shift) & 0x3F));
    }

    /// <summary>Entry <paramref name="index" /> promoted to 8 bits, <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>.</summary>
    /// <param name="index">The entry.</param>
    /// <param name="shift">As <see cref="Vga" />.</param>
    /// <returns>The 8-bit color.</returns>
    public static (byte R, byte G, byte B) Rgb(int index, int shift = 0)
    {
        var (red, green, blue) = Vga(index, shift);
        return (Promote(red), Promote(green), Promote(blue));
    }

    /// <summary>
    ///     The image: header x 0, y 0, 2 x 1, flags 0x0100, the given data length, that many data bytes (each 0x77), then the
    ///     palette.
    /// </summary>
    /// <param name="dataLength">The header's data length (the palette follows that many bytes).</param>
    /// <param name="shift">As <see cref="Vga" />.</param>
    /// <returns>The file.</returns>
    public static byte[] Image(int dataLength = ImageWidth, int shift = 0)
    {
        var bytes = new byte[12 + dataLength + 768];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), ImageWidth);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 0x0100);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), (ushort)dataLength);
        bytes.AsSpan(12, dataLength).Fill(0x77);
        for (var index = 0; index < 256; index++)
        {
            var (red, green, blue) = Vga(index, shift);
            var offset = 12 + dataLength + index * 3;
            bytes[offset] = red;
            bytes[offset + 1] = green;
            bytes[offset + 2] = blue;
        }

        return bytes;
    }

    private static byte Promote(byte value)
    {
        return (byte)((value << 2) | (value >> 4));
    }
}
