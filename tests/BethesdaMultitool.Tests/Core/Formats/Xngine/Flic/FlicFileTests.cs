using System.Globalization;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     Vectors for <see cref="FlicFile" />, built to the shapes the retail Arena animations use
///     (surveyed 2026-09-01 across all 20 loose .FLC/.CEL files: every one is 8-bit, every one
///     stores exactly header + 1 frame blocks, and chunk types are limited to COLOR_256, BYTE_RUN,
///     DELTA_FLC and a single thumbnail).
/// </summary>
public class FlicFileTests
{
    private const int Width = 4;
    private const int Height = 2;

    private static void WriteU16(List<byte> to, int value)
    {
        to.Add((byte)(value & 0xFF));
        to.Add((byte)((value >> 8) & 0xFF));
    }

    private static void WriteU32(List<byte> to, int value)
    {
        to.Add((byte)(value & 0xFF));
        to.Add((byte)((value >> 8) & 0xFF));
        to.Add((byte)((value >> 16) & 0xFF));
        to.Add((byte)((value >> 24) & 0xFF));
    }

    private static List<byte> Chunk(ushort type, IEnumerable<byte> data)
    {
        var body = data.ToList();
        var chunk = new List<byte>();
        WriteU32(chunk, body.Count + 6);
        WriteU16(chunk, type);
        chunk.AddRange(body);
        return chunk;
    }

    private static List<byte> FrameBlock(params List<byte>[] chunks)
    {
        var body = chunks.SelectMany(c => c).ToList();
        var block = new List<byte>();
        WriteU32(block, body.Count + 16);
        WriteU16(block, 0xF1FA);
        WriteU16(block, chunks.Length);
        block.AddRange(new byte[8]); // reserved
        block.AddRange(body);
        return block;
    }

    /// <summary>A COLOR_256 chunk whose entry i is (i, i, i) unless overridden.</summary>
    private static List<byte> PaletteChunk(byte? uniform = null)
    {
        var data = new List<byte>();
        WriteU16(data, 1); // one packet
        data.Add(0); // skip count
        data.Add(0); // colour count (0 means 256)
        for (var i = 0; i < Palette.EntryCount; i++)
        {
            var v = uniform ?? (byte)i;
            data.Add(v);
            data.Add(v);
            data.Add(v);
        }

        return Chunk(4, data);
    }

    /// <summary>Assembles a FLIC around the given frame blocks.</summary>
    private static byte[] BuildFlic(
        IEnumerable<List<byte>> frameBlocks,
        int declaredFrames,
        ushort magic = 0xAF12,
        int width = Width,
        int height = Height,
        int depth = 8,
        int speedMs = 100)
    {
        var body = frameBlocks.SelectMany(b => b).ToList();
        var header = new List<byte>();
        WriteU32(header, 128 + body.Count);
        WriteU16(header, magic);
        WriteU16(header, declaredFrames);
        WriteU16(header, width);
        WriteU16(header, height);
        WriteU16(header, depth);
        WriteU16(header, 0); // flags
        WriteU32(header, speedMs);
        header.AddRange(new byte[128 - header.Count]);

        return [.. header, .. body];
    }

    /// <summary>BYTE_RUN data: row 0 is four copies of 7, row 1 is the literals 1..4.</summary>
    private static List<byte> ByteRunChunk()
    {
        return Chunk(15, new byte[]
        {
            1, 4, 7, // row 0: one packet, repeat 7 four times
            1, 0xFC, 1, 2, 3, 4 // row 1: one packet, -4 = four literals
        });
    }

    /// <summary>BYTE_RUN data filling every row of a canvas up to 127 pixels wide with index 7.</summary>
    private static List<byte> SolidByteRunChunk(int width, int height)
    {
        var data = new List<byte>();
        for (var row = 0; row < height; row++)
        {
            data.Add(1); // one packet
            data.Add((byte)width); // repeat the next byte width times
            data.Add(7);
        }

        return Chunk(15, data);
    }

    /// <summary>
    ///     DELTA_FLC data for one line on <paramref name="row" /> (reached with a row-skip word) holding one repeat
    ///     packet: skip to <paramref name="column" />, then the pair (<paramref name="first" />,
    ///     <paramref name="second" />) <paramref name="pairs" /> times.
    /// </summary>
    private static List<byte> RepeatDeltaChunk(int row, int column, int pairs, byte first, byte second)
    {
        var data = new List<byte>();
        WriteU16(data, 1); // one line
        if (row > 0)
        {
            WriteU16(data, -row & 0xFFFF); // both high bits set: skip that many rows
        }

        WriteU16(data, 1); // one packet
        data.Add((byte)column);
        data.Add((byte)(-pairs & 0xFF)); // a negative count: a repeated pair
        data.Add(first);
        data.Add(second);
        return Chunk(7, data);
    }

    /// <summary>Parses a space-separated list of small integers, the shape the pair-fill rows are written in.</summary>
    private static byte[] Bytes(string values) => values.Length == 0
        ? []
        : [.. values.Split(' ').Select(static value => byte.Parse(value, CultureInfo.InvariantCulture))];

    [Fact]
    public void Parse_ByteRunFrame_DecodesRepeatAndLiteralPackets()
    {
        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1),
            "T.FLC");

        var frame = Assert.Single(flic.Frames);
        Assert.Equal([7, 7, 7, 7, 1, 2, 3, 4], frame.Image.Indices);
        Assert.Equal(Width, flic.Width);
        Assert.Equal(Height, flic.Height);
    }

    [Fact]
    public void Parse_PaletteChunk_IsReadAsFullRangeRgb()
    {
        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1),
            "T.FLC");

        var palette = Assert.Single(flic.Frames).Palette;

        // Entry 200 is (200,200,200): a 6-bit promotion would not round-trip it.
        Assert.Equal(((byte)200, (byte)200, (byte)200, (byte)255), palette.GetEntry(200));
        Assert.Equal(((byte)7, (byte)7, (byte)7, (byte)255), palette.GetEntry(7));
    }

    /// <summary>
    ///     A partial palette update shaped like the NCAA demo's LOGO1.FLC: one packet (skip 7, count
    ///     1) is 7 data bytes, so the chunk is 13 bytes and its size rounds up to 14 with a pad byte.
    ///     The pad here is 0x03, as in LOGO1's block 1: shipped pads are not zero.
    /// </summary>
    [Fact]
    public void Parse_PaddedPartialPaletteChunk_RewritesOnlyItsEntries()
    {
        var update = Chunk(4, new byte[] { 1, 0, 7, 1, 0x11, 0x22, 0x33, 0x03 });
        Assert.Equal(14, update.Count);

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(update), FrameBlock(ByteRunChunk())], 2),
            "LOGO.FLC");

        Assert.Equal(2, flic.Frames.Count);
        Assert.Equal(((byte)7, (byte)7, (byte)7, (byte)255), flic.Frames[0].Palette.GetEntry(7));
        Assert.Equal(((byte)0x11, (byte)0x22, (byte)0x33, (byte)255), flic.Frames[1].Palette.GetEntry(7));

        // The skip is honored and the rest of the palette in force carries over, neither reset nor
        // read from the update.
        Assert.Equal(((byte)6, (byte)6, (byte)6, (byte)255), flic.Frames[1].Palette.GetEntry(6));
        Assert.Equal(((byte)8, (byte)8, (byte)8, (byte)255), flic.Frames[1].Palette.GetEntry(8));
        Assert.Equal(((byte)255, (byte)255, (byte)255, (byte)255), flic.Frames[1].Palette.GetEntry(255));
    }

    /// <summary>The same update without its pad byte (an odd 13-byte chunk) decodes identically.</summary>
    [Fact]
    public void Parse_UnpaddedPartialPaletteChunk_DecodesLikeItsPaddedTwin()
    {
        var padded = Chunk(4, new byte[] { 1, 0, 7, 1, 0x11, 0x22, 0x33, 0x03 });
        var unpadded = Chunk(4, new byte[] { 1, 0, 7, 1, 0x11, 0x22, 0x33 });
        Assert.Equal(13, unpadded.Count);

        var withPad = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(padded), FrameBlock(ByteRunChunk())], 2),
            "PADDED.FLC");
        var withoutPad = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(unpadded), FrameBlock(ByteRunChunk())], 2),
            "UNPADDED.FLC");

        Assert.Equal(((byte)0x11, (byte)0x22, (byte)0x33, (byte)255), withoutPad.Frames[1].Palette.GetEntry(7));
        Assert.Equal(withPad.Frames[1].Palette.Rgba.ToArray(), withoutPad.Frames[1].Palette.Rgba.ToArray());
        Assert.Equal(withPad.Frames[1].Image.Indices, withoutPad.Frames[1].Image.Indices);
    }

    /// <summary>
    ///     A skip counts from where the previous packet ended, not from entry 0. The Delta-V demo's
    ///     INTRO5.FLC update chains 31 packets this way.
    /// </summary>
    [Fact]
    public void Parse_PalettePacketSkips_CountFromThePreviousPacket()
    {
        // Packet 1: skip 1, two colors (entries 1 and 2). Packet 2: skip 3 more, one color (entry 6).
        // 15 data bytes, so one pad byte.
        var update = Chunk(4, new byte[] { 2, 0, 1, 2, 10, 10, 10, 20, 20, 20, 3, 1, 30, 30, 30, 0 });

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(update), FrameBlock(ByteRunChunk())], 2),
            "INTRO.FLC");

        var palette = flic.Frames[1].Palette;
        Assert.Equal(((byte)10, (byte)10, (byte)10, (byte)255), palette.GetEntry(1));
        Assert.Equal(((byte)20, (byte)20, (byte)20, (byte)255), palette.GetEntry(2));
        Assert.Equal(((byte)3, (byte)3, (byte)3, (byte)255), palette.GetEntry(3));
        Assert.Equal(((byte)5, (byte)5, (byte)5, (byte)255), palette.GetEntry(5));
        Assert.Equal(((byte)30, (byte)30, (byte)30, (byte)255), palette.GetEntry(6));
    }

    /// <summary>
    ///     A chunk that declares one byte less than its packet needs is refused, although the missing
    ///     byte exists in the file: it belongs to the chunk after it, which the palette must not take.
    /// </summary>
    [Fact]
    public void Parse_PalettePacketRunningPastTheChunksDeclaredSize_Throws()
    {
        // The packet needs 7 data bytes (packet count, skip, count, three color bytes); 6 are declared.
        var shortChunk = new List<byte>();
        WriteU32(shortChunk, 6 + 6);
        WriteU16(shortChunk, 4);
        shortChunk.AddRange(new byte[] { 1, 0, 7, 1, 0x11, 0x22 });

        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(shortChunk, ByteRunChunk()),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC"));

        Assert.Contains("truncated palette chunk", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A chunk declaring two packets but holding one (and its pad byte) is refused, not cut short.</summary>
    [Fact]
    public void Parse_PaletteChunkShortOfItsDeclaredPackets_Throws()
    {
        var update = Chunk(4, new byte[] { 2, 0, 7, 1, 0x11, 0x22, 0x33, 0x00 });

        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(update), FrameBlock(ByteRunChunk())], 2),
            "T.FLC"));

        Assert.Contains("truncated palette chunk", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Skip 1 with count 0 (all 256) would write an entry 256. The whole-palette reader used to
    ///     ignore the skip and accept it; no shipped FLIC has such a packet, and it is refused.
    /// </summary>
    [Fact]
    public void Parse_PalettePacketPastEntry255_Throws()
    {
        var data = new List<byte> { 1, 0, 1, 0 };
        data.AddRange(new byte[Palette.RgbByteCount]);

        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(Chunk(4, data), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1), "T.FLC"));

        Assert.Contains("past entry 255", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Entries no palette chunk has written are black. That is an assumption, since the file does
    ///     not say (every shipped FLIC opens with a whole palette); it is pinned so a change is
    ///     deliberate.
    /// </summary>
    [Fact]
    public void Parse_PartialFirstPalette_LeavesUnwrittenEntriesBlack()
    {
        var first = Chunk(4, new byte[] { 1, 0, 7, 1, 0x11, 0x22, 0x33, 0x00 });

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(first, ByteRunChunk()), FrameBlock(ByteRunChunk())], 1), "T.FLC");

        var palette = Assert.Single(flic.Frames).Palette;
        Assert.Equal(((byte)0x11, (byte)0x22, (byte)0x33, (byte)255), palette.GetEntry(7));
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), palette.GetEntry(8));
    }

    [Fact]
    public void Parse_DeltaFrame_WritesLiteralPixelPairsAfterAColumnSkip()
    {
        // lineCount 1; control word 1 = one packet; packet skips one column then writes one pair.
        var delta = Chunk(7, new byte[] { 1, 0, 1, 0, 1, 1, 0xAA, 0xBB });

        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(delta),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal(2, flic.Frames.Count);
        Assert.Equal([7, 0xAA, 0xBB, 7, 1, 2, 3, 4], flic.Frames[1].Image.Indices);

        // The delta patches a copy — the earlier frame keeps its own pixels.
        Assert.Equal([7, 7, 7, 7, 1, 2, 3, 4], flic.Frames[0].Image.Indices);
    }

    [Fact]
    public void Parse_DeltaFrame_RepeatsAPairForANegativeCount()
    {
        // count -2 repeats the pair (0x0C, 0x0D) twice, filling the whole 4-pixel row.
        var delta = Chunk(7, new byte[] { 1, 0, 1, 0, 0, 0xFE, 0x0C, 0x0D });

        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(delta),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal([0x0C, 0x0D, 0x0C, 0x0D, 1, 2, 3, 4], flic.Frames[1].Image.Indices);
    }

    [Fact]
    public void Parse_DeltaFrame_SkipsRowsWhenBothHighBitsAreSet()
    {
        // 0xFFFF as int16 is -1, so the row cursor advances by one before the packet applies.
        var delta = Chunk(7, new byte[] { 1, 0, 0xFF, 0xFF, 1, 0, 0, 1, 0x33, 0x44 });

        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(delta),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        // Row 0 untouched; row 1's first pair replaced.
        Assert.Equal([7, 7, 7, 7, 0x33, 0x44, 3, 4], flic.Frames[1].Image.Indices);
    }

    [Fact]
    public void Parse_DeltaFrame_BitFifteenAloneSetsTheRowsLastPixel()
    {
        // 0x80AB: bit 15 set, bit 14 clear -> write 0xAB at the end of row 0; the row stays.
        var delta = Chunk(7, new byte[] { 1, 0, 0xAB, 0x80, 0, 0 });

        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(delta),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal([7, 7, 7, 0xAB, 1, 2, 3, 4], flic.Frames[1].Image.Indices);
    }

    /// <summary>
    ///     The last-pixel word does not advance the row: the packet count after it is for the same row,
    ///     as the Delta-V demo's player (D.EXE, 18D1:0989) reads it. Advancing the row, this decoder's
    ///     reading until 2026-10-13, put the pair on row 1: [7, 7, 7, 0xAB, 0x11, 0x22, 3, 4].
    /// </summary>
    [Fact]
    public void Parse_DeltaFrame_LastPixelWordDoesNotAdvanceTheRow()
    {
        // 0x80AB, then packet count 1: skip 0, one literal pair (0x11, 0x22).
        var delta = Chunk(7, new byte[] { 1, 0, 0xAB, 0x80, 1, 0, 0, 1, 0x11, 0x22 });

        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(delta),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal([0x11, 0x22, 7, 0xAB, 1, 2, 3, 4], flic.Frames[1].Image.Indices);
    }

    /// <summary>
    ///     The Delta-V demo's QT-BOTN.CEL in miniature (its blocks 17, 18 and 20): a last-pixel word on
    ///     an earlier row, then a line on the canvas's last row. Every line stays in the canvas and the
    ///     strict route decodes the same frames as the legacy route. Advancing the row put that last line
    ///     one row past the canvas, which the legacy route dropped and the strict route refused.
    /// </summary>
    [Fact]
    public void ParseBounded_LinesAfterALastPixelWord_StayInTheCanvasOnBothRoutes()
    {
        // Line 0: last pixel 0xAB, then one pair (0x11, 0x22). Line 1: one pair (0x33, 0x44) on row 1.
        var delta = Chunk(7, new byte[] { 2, 0, 0xAB, 0x80, 1, 0, 0, 1, 0x11, 0x22, 1, 0, 0, 1, 0x33, 0x44 });
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), ByteRunChunk()),
            FrameBlock(delta),
            FrameBlock(ByteRunChunk())
        ], 2);

        var legacy = FlicFile.Parse(bytes, "QT.CEL");
        var strict = FlicFile.ParseBounded(bytes, "QT.CEL", new FlicDecodeLimits());

        Assert.Equal([0x11, 0x22, 7, 0xAB, 0x33, 0x44, 3, 4], legacy.Frames[1].Image.Indices);
        Assert.Equal(legacy.Frames.Count, strict.Frames.Count);
        for (var i = 0; i < legacy.Frames.Count; i++)
        {
            Assert.Equal(legacy.Frames[i].Image.Indices, strict.Frames[i].Image.Indices);
        }
    }

    /// <summary>
    ///     A line past the canvas with no last-pixel word before it is still refused by the strict
    ///     route; the legacy route drops its pixels, as before.
    /// </summary>
    [Fact]
    public void ParseBounded_DeltaLinePastTheCanvas_IsStillRefused()
    {
        // Three lines on a two-row canvas: the third starts on row 2.
        var delta = Chunk(7, new byte[]
        {
            3, 0,
            1, 0, 0, 1, 0x11, 0x22,
            1, 0, 0, 1, 0x33, 0x44,
            1, 0, 0, 1, 0x55, 0x66
        });
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), ByteRunChunk()),
            FrameBlock(delta),
            FrameBlock(ByteRunChunk())
        ], 2);

        Assert.Equal([0x11, 0x22, 7, 7, 0x33, 0x44, 3, 4], FlicFile.Parse(bytes, "T.FLC").Frames[1].Image.Indices);
        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.ParseBounded(bytes, "T.FLC", new FlicDecodeLimits()));
        Assert.Contains("outside its canvas", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Arena's player fills a repeat packet through ACD.EXE 0000:77CE: from canvas offset o = row * width + column,
    ///     an odd o takes one byte of the pair's first value, then doublewords of first, second, first, second, then
    ///     the bytes left over as the first value. Each row is one packet of the pair (first, second) on a canvas of
    ///     index 7, decoded on both routes; the format's reading, the pair repeated, is the near miss, and the two
    ///     differ in exactly the listed columns. Every case of the rule: even and odd offsets, even and odd counts,
    ///     equal and different bytes, and an odd offset made by an odd width with an even column (ROGUE.CEL's and
    ///     WARRIOR.CEL's shape) beside the same packet on the row above, whose offset is even.
    /// </summary>
    [Theory]
    [InlineData(8, 0, 0, 2, 1, 2, "1 2 1 2 7 7 7 7", "")] // even offset, even count: right
    [InlineData(8, 0, 2, 1, 1, 2, "7 7 1 1 7 7 7 7", "3")] // even offset, one pair: the last byte is the first value
    [InlineData(8, 0, 0, 3, 1, 2, "1 2 1 2 1 1 7 7", "5")] // even offset, odd count: one doubleword, two tail bytes
    [InlineData(10, 0, 0, 5, 1, 2, "1 2 1 2 1 2 1 2 1 1", "9")] // even offset, five pairs: two doublewords
    [InlineData(8, 0, 1, 1, 1, 2, "7 1 1 7 7 7 7 7", "2")] // odd offset, one pair: the lead byte and one tail byte
    [InlineData(8, 0, 1, 2, 1, 2, "7 1 1 1 1 7 7 7", "2 4")] // odd offset, two pairs: lead byte, three tail bytes
    [InlineData(8, 0, 1, 3, 1, 2, "7 1 1 2 1 2 1 7", "2 3 4 5 6")] // odd offset, odd count: a shifted doubleword
    [InlineData(12, 1, 3, 4, 1, 2, "7 7 7 1 1 2 1 2 1 1 1 7", "4 5 6 7 8 10")] // odd offset, even count
    [InlineData(7, 1, 0, 2, 1, 2, "1 1 1 1 7 7 7", "1 3")] // odd width: row 1 starts at offset 7
    [InlineData(7, 0, 0, 2, 1, 2, "1 2 1 2 7 7 7", "")] // the same packet on row 0 starts at offset 0
    [InlineData(8, 0, 1, 3, 4, 4, "7 4 4 4 4 4 4 7", "")] // equal bytes come out right from any offset
    public void Parse_ArenaAcdRepeatFill_FollowsTheCanvasOffsetsParity(int width, int row, int column, int pairs,
        int first, int second, string arenaRow, string differingColumns)
    {
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), SolidByteRunChunk(width, 2)),
            FrameBlock(RepeatDeltaChunk(row, column, pairs, (byte)first, (byte)second)),
            FrameBlock(SolidByteRunChunk(width, 2))
        ], 2, width: width, height: 2);

        var arena = FlicFile.Parse(bytes, "PAIR.CEL", FlicPlayback.ArenaAcd).Frames[1].Image.Indices;
        var format = FlicFile.Parse(bytes, "PAIR.CEL").Frames[1].Image.Indices;

        var expectedFormat = Enumerable.Repeat((byte)7, width).ToArray();
        for (var i = 0; i < pairs * 2; i++)
        {
            expectedFormat[column + i] = (byte)(i % 2 == 0 ? first : second);
        }

        var differing = Enumerable.Range(0, width)
            .Where(c => arena[row * width + c] != format[row * width + c])
            .Select(static c => (byte)c)
            .ToArray();
        Assert.Equal(Bytes(arenaRow), arena.AsSpan(row * width, width).ToArray());
        Assert.Equal(expectedFormat, format.AsSpan(row * width, width).ToArray());
        Assert.Equal(Bytes(differingColumns), differing);
        var otherRow = (1 - row) * width;
        Assert.All(arena.AsSpan(otherRow, width).ToArray(), static pixel => Assert.Equal((byte)7, pixel));

        // The strict route draws the same pixels under each playback.
        Assert.Equal(arena,
            FlicFile.ParseBounded(bytes, "PAIR.CEL", new FlicDecodeLimits(), FlicPlayback.ArenaAcd).Frames[1].Image.Indices);
        Assert.Equal(format, FlicFile.ParseBounded(bytes, "PAIR.CEL", new FlicDecodeLimits()).Frames[1].Image.Indices);
    }

    /// <summary>
    ///     A pixel Arena's fill writes wrongly stands until a later chunk rewrites it, and the file's own loop-back block
    ///     need not rewrite it: the encoder wrote that block against the format's frames, so it restores frame 0 only as
    ///     the format reads the file (8 of Arena's 20 root FLICs are like this). The strict route verifies the loop-back
    ///     block on the format's reading and keeps the player's frames; a last block that restores frame 0 under neither
    ///     reading is still refused under both playbacks.
    /// </summary>
    [Fact]
    public void ParseBounded_ArenaAcd_VerifiesTheLoopBackBlockOnTheFormatsReading()
    {
        // Frame 0: 1 2 7 7 7 7. Frame 1: the pair (1, 2) once from offset 0 (the format rewrites 1 2, Arena's fill
        // writes 1 1), then the literal pair (9, 9) at column 2. The loop-back block restores columns 2 and 3 only.
        var frame0 = Chunk(15, new byte[] { 2, 0xFE, 1, 2, 4, 7 });
        var frame1 = Chunk(7, new byte[] { 1, 0, 2, 0, 0, 0xFF, 1, 2, 0, 1, 9, 9 });
        var loopBack = Chunk(7, new byte[] { 1, 0, 1, 0, 2, 1, 7, 7 });
        var notALoopBack = Chunk(7, new byte[] { 1, 0, 1, 0, 2, 1, 8, 8 });
        byte[] Movie(List<byte> last) => BuildFlic(
            [FrameBlock(PaletteChunk(), frame0), FrameBlock(frame1), FrameBlock(last)], 2, width: 6, height: 1);

        var ring = Movie(loopBack);
        var legacy = FlicFile.Parse(ring, "RING.FLC", FlicPlayback.ArenaAcd);
        var strict = FlicFile.ParseBounded(ring, "RING.FLC", new FlicDecodeLimits(), FlicPlayback.ArenaAcd);
        var format = FlicFile.ParseBounded(ring, "RING.FLC", new FlicDecodeLimits());

        Assert.Equal([1, 2, 7, 7, 7, 7], strict.Frames[0].Image.Indices);
        Assert.Equal([1, 1, 9, 9, 7, 7], strict.Frames[1].Image.Indices);
        Assert.Equal(legacy.Frames.Count, strict.Frames.Count);
        Assert.Equal(legacy.Frames[1].Image.Indices, strict.Frames[1].Image.Indices);
        Assert.Equal([1, 2, 9, 9, 7, 7], format.Frames[1].Image.Indices);

        var unrelated = Movie(notALoopBack);
        Assert.Equal(2, FlicFile.Parse(unrelated, "LAST.FLC", FlicPlayback.ArenaAcd).Frames.Count);
        Assert.Contains("loop-back", Assert.Throws<NotSupportedException>(() => FlicFile.ParseBounded(unrelated,
            "LAST.FLC", new FlicDecodeLimits(), FlicPlayback.ArenaAcd)).Message, StringComparison.Ordinal);
        Assert.Contains("loop-back", Assert.Throws<NotSupportedException>(() => FlicFile.ParseBounded(unrelated,
            "LAST.FLC", new FlicDecodeLimits())).Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The loop-back check's two extra canvases are charged to the strict route's allocation limit: the 6 x 1 file
    ///     above needs exactly 1,072 bytes as the format reads it (five canvases' worth up front, three frame blocks, one
    ///     palette) and 12 more under Arena's playback.
    /// </summary>
    [Fact]
    public void ParseBounded_ArenaAcd_ChargesItsLoopBackCanvases()
    {
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), Chunk(15, new byte[] { 2, 0xFE, 1, 2, 4, 7 })),
            FrameBlock(Chunk(7, new byte[] { 1, 0, 2, 0, 0, 0xFF, 1, 2, 0, 1, 9, 9 })),
            FrameBlock(Chunk(7, new byte[] { 1, 0, 1, 0, 2, 1, 7, 7 }))
        ], 2, width: 6, height: 1);
        var exact = new FlicDecodeLimits { MaximumDecodedBytes = 1072 };

        Assert.Equal(2, FlicFile.ParseBounded(bytes, "RING.FLC", exact).Frames.Count);
        Assert.Throws<NotSupportedException>(() => FlicFile.ParseBounded(bytes, "RING.FLC", exact, FlicPlayback.ArenaAcd));
        Assert.Equal(2, FlicFile.ParseBounded(bytes, "RING.FLC", exact with { MaximumDecodedBytes = 1084 },
            FlicPlayback.ArenaAcd).Frames.Count);
    }

    /// <summary>A playback outside the enumeration is a caller error on both routes, not a silent format decode.</summary>
    [Fact]
    public void Parse_UnknownPlayback_Throws()
    {
        var bytes = BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => FlicFile.Parse(bytes, "T.FLC", (FlicPlayback)7));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FlicFile.ParseBounded(bytes, "T.FLC", new FlicDecodeLimits(), (FlicPlayback)7));
    }

    [Fact]
    public void Parse_FrameBlockWithNoPictureChunk_StillCountsAsAFrame()
    {
        // 8 of KING.FLC's 90 frames carry only a palette. They hold the previous image and must
        // keep their slot, or the animation comes out short.
        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(PaletteChunk(9)),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal(2, flic.Frames.Count);
        Assert.Equal(flic.Frames[0].Image.Indices, flic.Frames[1].Image.Indices);
        Assert.Equal(((byte)9, (byte)9, (byte)9, (byte)255), flic.Frames[1].Palette.GetEntry(3));
    }

    [Fact]
    public void Parse_DropsTheTrailingLoopBackFrame_SoTheCountMatchesTheHeader()
    {
        // Every retail file stores header + 1 blocks; the extra one loops back to frame 0.
        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(ByteRunChunk()),
                FrameBlock(ByteRunChunk())
            ], 2),
            "T.FLC");

        Assert.Equal(2, flic.DeclaredFrameCount);
        Assert.Equal(flic.DeclaredFrameCount, flic.Frames.Count);
    }

    [Fact]
    public void Parse_PrefixBlock_IsNotAFrame()
    {
        var prefix = new List<byte>();
        WriteU32(prefix, 16);
        WriteU16(prefix, 0xF100);
        WriteU16(prefix, 0);
        prefix.AddRange(new byte[8]);

        var flic = FlicFile.Parse(
            BuildFlic([prefix, FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1),
            "T.CEL");

        Assert.Single(flic.Frames);
    }

    [Fact]
    public void SecondsPerFrame_ComesFromTheHeaderDelay()
    {
        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(ByteRunChunk())], 1, speedMs: 142),
            "T.FLC");

        Assert.Equal(0.142, flic.SecondsPerFrame, 6);
        Assert.Equal(0.142, flic.DurationSeconds, 6);
    }

    [Fact]
    public void IsFlic_RecognizesBothMagics()
    {
        Assert.True(FlicFile.IsFlic(BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1)));
        Assert.True(FlicFile.IsFlic(BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1, 0xAF11)));
        Assert.False(FlicFile.IsFlic("not a flic at all"u8.ToArray()));
    }

    [Fact]
    public void Parse_FliVariant_IsRejectedExplicitly()
    {
        var ex = Assert.Throws<NotSupportedException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1, 0xAF11), "OLD.FLI"));

        Assert.Contains("FLI", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownMagic_Throws()
    {
        Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1, 0x1234), "T.FLC"));
    }

    [Fact]
    public void Parse_NonEightBitDepth_Throws()
    {
        Assert.Throws<NotSupportedException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1, depth: 16), "T.FLC"));
    }

    [Fact]
    public void Parse_PictureBeforeAnyPalette_Throws()
    {
        Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(ByteRunChunk()), FrameBlock(ByteRunChunk())], 1), "T.FLC"));
    }

    [Fact]
    public void Parse_FrameClaimingMoreBytesThanTheFile_Throws()
    {
        var file = BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk())], 1).ToList();

        // Inflate the first frame block's size field.
        file[128] = 0xFF;
        file[129] = 0xFF;

        Assert.Throws<InvalidDataException>(() => FlicFile.Parse([.. file], "T.FLC"));
    }

    [Fact]
    public void Parse_TooSmallForAHeader_Throws()
    {
        Assert.Throws<InvalidDataException>(() => FlicFile.Parse(new byte[64], "T.FLC"));
    }

    /// <summary>
    ///     A COLOR_64 chunk carries the same packets as COLOR_256 with 6-bit components, each promoted as a VGA palette's
    ///     is, (v &lt;&lt; 2) | (v &gt;&gt; 4), into the running palette. Read as COLOR_256 entries 5 and 6 would hold the raw
    ///     (63, 32, 1) and (0, 16, 62); passed over, as the decoder did until 2026-10-14, they would keep (5, 5, 5) and
    ///     (6, 6, 6).
    /// </summary>
    [Fact]
    public void Parse_Color64Chunk_PromotesItsSixBitComponents()
    {
        // One packet: skip 5, two colors.
        var update = Chunk(11, new byte[] { 1, 0, 5, 2, 63, 32, 1, 0, 16, 62 });

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(update), FrameBlock(ByteRunChunk())], 2),
            "SIXBIT.FLC");

        var palette = flic.Frames[1].Palette;
        Assert.Equal(((byte)255, (byte)130, (byte)4, (byte)255), palette.GetEntry(5));
        Assert.Equal(((byte)0, (byte)65, (byte)251, (byte)255), palette.GetEntry(6));
        Assert.Equal(((byte)7, (byte)7, (byte)7, (byte)255), palette.GetEntry(7));
        Assert.Equal(((byte)5, (byte)5, (byte)5, (byte)255), flic.Frames[0].Palette.GetEntry(5));
        Assert.Empty(flic.SkippedChunkTypes);
    }

    /// <summary>A COLOR_64 component above 63 is no 6-bit color: it is refused, neither masked nor promoted past 255.</summary>
    [Fact]
    public void Parse_Color64ComponentAbove63_Throws()
    {
        var update = Chunk(11, new byte[] { 1, 0, 5, 1, 63, 64, 0, 0 });

        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(update), FrameBlock(ByteRunChunk())], 2),
            "T.FLC"));

        Assert.Contains("COLOR_64 component of 64", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A DELTA_FLI chunk leaves line 0 alone and updates line 1 with two packets: the literals (0xAA, 0xAB) at column
    ///     0, then, one column on from where they ended, 0xBB repeated once. Three near misses: one skip per line
    ///     (FALL.EXE's and GAME.EXE's reading) takes the second packet's skip for its size and writes 0xFF at column 2;
    ///     BYTE_RUN's sign repeats 0xAA twice; a skip counted from the row's start puts 0xBB at column 1. Passed over,
    ///     the frame would not change.
    /// </summary>
    [Fact]
    public void Parse_DeltaFliChunk_SkipsLinesAndWritesLiteralAndRepeatPackets()
    {
        // First line 1, one line; two packets: skip 0, +2 literals; skip 1, -1 = one repeated byte.
        var delta = Chunk(12, new byte[] { 1, 0, 1, 0, 2, 0, 2, 0xAA, 0xAB, 1, 0xFF, 0xBB });

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(delta), FrameBlock(ByteRunChunk())], 2),
            "LINES.FLC");

        Assert.Equal([7, 7, 7, 7, 0xAA, 0xAB, 3, 0xBB], flic.Frames[1].Image.Indices);
        Assert.Equal([7, 7, 7, 7, 1, 2, 3, 4], flic.Frames[0].Image.Indices);
    }

    /// <summary>A BLACK chunk sets every pixel of the frame to index 0; the frame before it keeps its own pixels.</summary>
    [Fact]
    public void Parse_BlackChunk_ClearsTheFrameToIndexZero()
    {
        var flic = FlicFile.Parse(
            BuildFlic(
            [
                FrameBlock(PaletteChunk(), ByteRunChunk()),
                FrameBlock(Chunk(13, Array.Empty<byte>())),
                FrameBlock(ByteRunChunk())
            ], 2),
            "BLACK.FLC");

        Assert.Equal(new byte[Width * Height], flic.Frames[1].Image.Indices);
        Assert.Equal([7, 7, 7, 7, 1, 2, 3, 4], flic.Frames[0].Image.Indices);
    }

    /// <summary>
    ///     A FLI_COPY chunk is the whole frame uncompressed, row by row; read column by column it would give
    ///     10 12 14 16 11 13 15 17. A chunk one byte short of the frame is refused.
    /// </summary>
    [Fact]
    public void Parse_FliCopyChunk_ReplacesTheFrameRowByRow()
    {
        var copy = Chunk(16, new byte[] { 10, 11, 12, 13, 14, 15, 16, 17 });
        var shortCopy = Chunk(16, new byte[] { 10, 11, 12, 13, 14, 15, 16 });

        var flic = FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(copy), FrameBlock(ByteRunChunk())], 2),
            "COPY.FLC");

        Assert.Equal([10, 11, 12, 13, 14, 15, 16, 17], flic.Frames[1].Image.Indices);
        var ex = Assert.Throws<InvalidDataException>(() => FlicFile.Parse(
            BuildFlic([FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(shortCopy), FrameBlock(ByteRunChunk())], 2),
            "SHORT.FLC"));
        Assert.Contains("FLI_COPY", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The strict route decodes the four chunks as the legacy route does, frame for frame: a line delta, a clear, a
    ///     copy and a 6-bit palette update, then a loop-back block that restores frame 0. It used to decline each of them
    ///     as an unsupported picture chunk.
    /// </summary>
    [Fact]
    public void ParseBounded_TheFormatsOtherPictureChunks_DecodeAsTheLegacyRouteDoes()
    {
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), ByteRunChunk()),
            FrameBlock(Chunk(12, new byte[] { 1, 0, 1, 0, 2, 0, 2, 0xAA, 0xAB, 1, 0xFF, 0xBB })),
            FrameBlock(Chunk(13, Array.Empty<byte>())),
            FrameBlock(Chunk(16, new byte[] { 10, 11, 12, 13, 14, 15, 16, 17 })),
            FrameBlock(Chunk(11, new byte[] { 1, 0, 5, 2, 63, 32, 1, 0, 16, 62 })),
            FrameBlock(PaletteChunk(), ByteRunChunk())
        ], 5);

        var legacy = FlicFile.Parse(bytes, "ALL.FLC");
        var strict = FlicFile.ParseBounded(bytes, "ALL.FLC", new FlicDecodeLimits());

        Assert.Equal(5, strict.Frames.Count);
        Assert.Equal(legacy.Frames.Count, strict.Frames.Count);
        for (var i = 0; i < legacy.Frames.Count; i++)
        {
            Assert.Equal(legacy.Frames[i].Image.Indices, strict.Frames[i].Image.Indices);
            Assert.Equal(legacy.Frames[i].Palette.Rgba.ToArray(), strict.Frames[i].Palette.Rgba.ToArray());
        }

        Assert.Equal([7, 7, 7, 7, 0xAA, 0xAB, 3, 0xBB], strict.Frames[1].Image.Indices);
        Assert.Equal(new byte[Width * Height], strict.Frames[2].Image.Indices);
        Assert.Equal([10, 11, 12, 13, 14, 15, 16, 17], strict.Frames[3].Image.Indices);
        Assert.Equal(((byte)255, (byte)130, (byte)4, (byte)255), strict.Frames[4].Palette.GetEntry(5));
    }

    /// <summary>
    ///     What the legacy route clips or ignores in the four chunks the strict route refuses as malformed: a line-delta
    ///     packet past its row's end, a line past the canvas, a packet of size 0, a BLACK chunk carrying data and a
    ///     FLI_COPY chunk longer than its frame and its pad. Each legacy frame is pinned.
    /// </summary>
    [Theory]
    [InlineData("fli-past-row", "7 7 7 85 1 2 3 4")]
    [InlineData("fli-line-past", "7 7 7 7 85 2 3 4")]
    [InlineData("fli-zero", "7 7 7 7 1 2 3 4")]
    [InlineData("black-data", "0 0 0 0 0 0 0 0")]
    [InlineData("copy-long", "10 11 12 13 14 15 16 17")]
    public void ParseBounded_MalformedOtherPictureChunks_AreRefusedWhereTheLegacyRouteClips(string kind, string legacyFrame)
    {
        var chunk = kind switch
        {
            // Line 0: skip 3, two literals; the second falls past the row.
            "fli-past-row" => Chunk(12, new byte[] { 0, 0, 1, 0, 1, 3, 2, 0x55, 0x66 }),
            // Lines 1 and 2 of a two-row canvas: the second is past it.
            "fli-line-past" => Chunk(12, new byte[] { 1, 0, 2, 0, 1, 0, 1, 0x55, 1, 0, 1, 0x66 }),
            "fli-zero" => Chunk(12, new byte[] { 0, 0, 1, 0, 1, 0, 0 }),
            "black-data" => Chunk(13, new byte[] { 0, 0 }),
            _ => Chunk(16, new byte[] { 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 })
        };
        var bytes = BuildFlic(
            [FrameBlock(PaletteChunk(), ByteRunChunk()), FrameBlock(chunk), FrameBlock(ByteRunChunk())], 2);

        Assert.Equal(Bytes(legacyFrame), FlicFile.Parse(bytes, "BAD.FLC").Frames[1].Image.Indices);
        Assert.Throws<InvalidDataException>(() => FlicFile.ParseBounded(bytes, "BAD.FLC", new FlicDecodeLimits()));
    }

    /// <summary>
    ///     A chunk type the format defines no picture for is passed over and counted, by type, on the legacy route (the
    ///     postage stamp, a known thumbnail, is not counted); the strict route refuses it.
    /// </summary>
    [Fact]
    public void Parse_ChunkTypesWithNoPictureData_AreCountedAsSkipped()
    {
        var bytes = BuildFlic(
        [
            FrameBlock(PaletteChunk(), ByteRunChunk(), Chunk(31, new byte[] { 1, 2 }), Chunk(18, new byte[4])),
            FrameBlock(Chunk(99, Array.Empty<byte>()), Chunk(31, Array.Empty<byte>())),
            FrameBlock(ByteRunChunk())
        ], 2);

        var flic = FlicFile.Parse(bytes, "LABELS.FLC");

        Assert.Equal([(31, 2), (99, 1)], flic.SkippedChunkTypes.Select(static pair => (pair.Key, pair.Value)));
        Assert.Equal(flic.Frames[0].Image.Indices, flic.Frames[1].Image.Indices);
        Assert.Throws<NotSupportedException>(() => FlicFile.ParseBounded(bytes, "LABELS.FLC", new FlicDecodeLimits()));
    }
}