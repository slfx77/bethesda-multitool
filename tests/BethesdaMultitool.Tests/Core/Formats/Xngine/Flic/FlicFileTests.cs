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
}