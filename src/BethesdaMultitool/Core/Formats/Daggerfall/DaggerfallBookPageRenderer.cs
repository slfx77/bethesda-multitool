using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>Draws a retail Daggerfall book page into its 320 by 200 indexed screen.</summary>
internal static class DaggerfallBookPageRenderer
{
    public const int Width = 320;
    public const int Height = 200;
    private const int ReadWindow = 16000;
    private const int FirstGlyph = 33;

    /// <summary>Uses the original file offsets and runtime font slots. Slot 2 is FONT0001 and slot 4 is FONT0003.</summary>
    public static byte[] Render(byte[] bookBytes, int pageIndex, byte[] background, IReadOnlyDictionary<int, byte[]> fonts)
    {
        ArgumentNullException.ThrowIfNull(bookBytes);
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(fonts);
        if (background.Length != Width * Height)
            throw new InvalidDataException("BOOK00I0.IMG must contain one 320 by 200 indexed screen.");
        var count = GetPageCount(bookBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, count);
        var endOfTable = DaggerfallBookFile.HeaderLength + count * sizeof(uint);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(bookBytes.AsSpan(DaggerfallBookFile.HeaderLength + pageIndex * 4));
        if (offset < endOfTable || offset >= bookBytes.Length)
            throw new InvalidDataException("The Daggerfall book page offset is outside its text.");

        var remaining = bookBytes.AsSpan((int)offset);
        var page = remaining[..Math.Min(remaining.Length, ReadWindow)];
        var pixels = (byte[])background.Clone();
        var font = FontForSlot(fonts, 4);
        var lineHeight = ReadWord(font, 2);
        var x = 10;
        var y = 20;
        byte ink = 0x91;
        var centered = false;
        var run = new List<byte>();

        void Flush()
        {
            if (run.Count > 0)
            {
                var left = centered ? Width / 2 - (Measure(run, font) >> 1) : x;
                DrawRun(pixels, font, run, left + 1, y + 1, 0x9C);
                DrawRun(pixels, font, run, left, y, ink);
                run.Clear();
            }

            centered = false;
        }

        for (var i = 0; i < page.Length;)
        {
            var token = page[i++];
            switch (token)
            {
                case 0x00:
                    Flush();
                    x = 10;
                    y += lineHeight;
                    lineHeight = ReadWord(font, 2);
                    break;
                case 0x01:
                    Flush();
                    break;
                case 0xF6:
                    Flush();
                    return pixels;
                case 0xF7:
                    // No retail book uses external illustration records. Preserve the text view for custom books.
                    throw new InvalidDataException("This page uses an external Daggerfall illustration.");
                case 0xF9:
                    Flush();
                    font = FontForSlot(fonts, ReadArgument(page, ref i));
                    lineHeight = Math.Max(lineHeight, ReadWord(font, 2));
                    break;
                case 0xFA:
                    ink = ReadArgument(page, ref i);
                    break;
                case 0xFB:
                    if (page.Length - i < 2)
                        throw new InvalidDataException("The Daggerfall book horizontal position is incomplete.");
                    x = BinaryPrimitives.ReadInt16LittleEndian(page[i..]);
                    i += 2;
                    break;
                case 0xFD:
                    centered = true;
                    break;
                default:
                    run.Add(token);
                    break;
            }
        }

        throw new InvalidDataException("The Daggerfall book page has no end marker in its 16,000-byte read window.");
    }

    /// <summary>Reads the original page count after checking that its full offset table is present.</summary>
    internal static int GetPageCount(byte[] bookBytes)
    {
        ArgumentNullException.ThrowIfNull(bookBytes);
        if (bookBytes.Length < DaggerfallBookFile.HeaderLength)
            throw new InvalidDataException("The Daggerfall book header is incomplete.");
        int count = ReadWord(bookBytes, 234);
        if (DaggerfallBookFile.HeaderLength + count * sizeof(uint) > bookBytes.Length)
            throw new InvalidDataException("The Daggerfall book offset table is incomplete.");
        return count;
    }

    private static byte ReadArgument(ReadOnlySpan<byte> page, ref int i)
    {
        if (i == page.Length)
            throw new InvalidDataException("The Daggerfall book formatting operand is incomplete.");
        return page[i++];
    }

    private static byte[] FontForSlot(IReadOnlyDictionary<int, byte[]> fonts, int slot)
    {
        if (!fonts.TryGetValue(slot, out var font) || font.Length < 4 || ReadWord(font, 2) is 0 or > 16)
            throw new InvalidDataException($"Daggerfall book font slot {slot} is unavailable or malformed.");
        return font;
    }

    private static ushort ReadWord(ReadOnlySpan<byte> bytes, int offset)
    {
        if ((uint)offset > bytes.Length || bytes.Length - offset < sizeof(ushort))
            throw new InvalidDataException("A Daggerfall book font or header field is incomplete.");
        return BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    }

    private static int Measure(List<byte> run, byte[] font)
    {
        var width = 0;
        foreach (var c in run)
        {
            if (c == ' ')
                width += ReadWord(font, 0);
            else if (c >= FirstGlyph)
                width += ReadWord(font, 6 + (c - FirstGlyph) * 4) + 1;
        }
        return width;
    }

    private static void DrawRun(byte[] pixels, byte[] font, List<byte> run, int left, int top, byte ink)
    {
        var x = left;
        var y = top;
        foreach (var c in run)
        {
            if (c == ' ')
                x += ReadWord(font, 0);
            else if (c == '\r')
                x = left;
            else if (c == '\n')
                y += ReadWord(font, 2) + 1;
            else if (c is >= FirstGlyph and < 128)
            {
                var entry = 4 + (c - FirstGlyph) * 4;
                var width = ReadWord(font, entry + 2);
                if (width is 0 or > 16)
                    throw new InvalidDataException("The Daggerfall book glyph width is outside its 16-bit row.");
                PaintGlyph(pixels, font, ReadWord(font, entry), width, x, y, ink);
                x += width + 1;
            }
        }
    }

    private static void PaintGlyph(byte[] pixels, byte[] font, int bitmap, int width, int x, int y, byte ink)
    {
        var height = ReadWord(font, 2);
        if (font.Length - bitmap < height * 2)
            throw new InvalidDataException("The Daggerfall book glyph bitmap is incomplete.");
        var firstBit = 0;
        if (x < 0)
        {
            var remaining = width + x;
            if (remaining <= 0)
                return;
            // FALL.EXE 0x12DCB7 adds 16 to the remaining width for both the shift and the
            // pixel loop. The remaining high bits of the row can draw past the glyph width.
            firstBit = remaining;
            width = 16 - firstBit;
            x = 0;
        }
        var right = Math.Min(x + width, Width);
        for (var row = Math.Max(y, 0); row < Math.Min(y + height, Height); row++)
        {
            var mask = ReadWord(font, bitmap + 2 * (row - y));
            for (var col = x; col < right; col++)
            {
                if ((mask & (0x8000 >> (firstBit + col - x))) != 0)
                    pixels[row * Width + col] = ink;
            }
        }
    }
}
