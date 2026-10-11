using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosWorldTextureCodec" /> (implementation plan S3; docs/formats/bos-level-worlds.md
///     9.5 to 9.7): a hand-packed block whose canonical code has three lengths and covers a literal, all five back-copies
///     and two context symbols decodes to a pinned 16 x 16 image; the CSM1 and linear palette orders differ on the same
///     bytes; placement is row-major (an asymmetric block shows the transposed reading fails); a partial grid leaves
///     uncovered index-0 texels; and malformed streams are refused rather than read out of bounds. Every expected value
///     is written out here, never read back from the code under test.
/// </summary>
public sealed class BosWorldTextureCodecTests
{
    /// <summary>
    ///     The three-length canonical code of the pinned block. Lengths 2, 3 and 4; first codes 00, 010 and 1010, so
    ///     first-index = 0 - 0, 1 - 2 and 4 - 10, and the largest codes are 0, 4 and 15.
    /// </summary>
    private static readonly Code ThreeLengthCode = new(
        [0x2A, 0x101, 0x104, 0x105, 0x100, 0x102, 0x103, 0x106, 7, 9],
        FirstIndexAt((2, 0), (3, -1), (4, -6)),
        LargestAt((2, 0), (3, 4), (4, 15)));

    /// <summary>
    ///     The pinned image, one row per string. Row 0: literal 0x2A then context 0 (previous + 3) fifteen times.
    ///     Row 1: copy 16 back (row 0 again). Row 2: context 1 (previous 0x57 doubled is 0xAE), then copy 17 back (row 1
    ///     shifted right). Row 3: copy 15 back fifteen times (row 2 shifted left), then copy 1 back. Row 4: literals 7 and
    ///     9, then copy 2 back. Rows 5 to 15: copy 16 back (row 4 again).
    /// </summary>
    private static readonly string[] PinnedRows =
    [
        "2A2D303336393C3F4245484B4E515457",
        "2A2D303336393C3F4245484B4E515457",
        "AE2A2D303336393C3F4245484B4E5154",
        "2A2D303336393C3F4245484B4E515454",
        .. Enumerable.Repeat("07090709070907090709070907090709", 12)
    ];

    /// <summary>The bits of each symbol of <see cref="ThreeLengthCode" />.</summary>
    private static string Bits(int symbol)
    {
        return symbol switch
        {
            0x2A => "00",
            0x101 => "010",
            0x104 => "011",
            0x105 => "100",
            0x100 => "1010",
            0x102 => "1011",
            0x103 => "1100",
            0x106 => "1101",
            7 => "1110",
            9 => "1111",
            _ => throw new ArgumentOutOfRangeException(nameof(symbol))
        };
    }

    /// <summary>Symbol k of the long-code test: k ones then a zero, except k = 16, sixteen ones.</summary>
    private static string LongBits(int k)
    {
        return k < 16 ? new string('1', k) + "0" : new string('1', 16);
    }

    /// <summary>The symbols of the pinned block, row by row (801 bits: 51 words).</summary>
    private static int[] PinnedSymbols()
    {
        return
        [
            0x2A, .. Enumerable.Repeat(0x105, 15),
            .. Enumerable.Repeat(0x101, 16),
            0x106, .. Enumerable.Repeat(0x102, 15),
            .. Enumerable.Repeat(0x103, 15), 0x100,
            7, 9, .. Enumerable.Repeat(0x104, 14),
            .. Enumerable.Repeat(0x101, 176)
        ];
    }

    /// <summary>Context row p: slot 0 holds p + 3, slot 1 holds 2 p, every other slot 0xEE (so a wrong slot shows).</summary>
    private static byte[] Context()
    {
        var context = new byte[BosWorldTexturePalette.ContextTableLength];
        Array.Fill(context, (byte)0xEE);
        for (var p = 0; p < 256; p++)
        {
            context[p * 8] = (byte)(p + 3);
            context[p * 8 + 1] = (byte)(p * 2);
        }

        return context;
    }

    private static byte[] Pinned()
    {
        return Convert.FromHexString(string.Concat(PinnedRows));
    }

    /// <summary>One descriptor of <paramref name="width" /> x <paramref name="height" /> over one palette and the given groups.</summary>
    private static BosWorldTextureChunk OneTexture(BosPlatform platform, int width, int height, byte[] palette,
        Func<ChunkBuilder, Group[]> blocks)
    {
        var builder = new ChunkBuilder(platform, 1);
        builder.SetDescriptor(0, width, height);
        var paletteAt = builder.Append(palette);
        var groups = blocks(builder);
        builder.AppendDataArea(0, paletteAt, groups);
        return ReadSingleChunk(builder.Build(), platform);
    }

    private static BosWorldTextureImage Decode(BosWorldTextureChunk chunk)
    {
        var descriptor = Assert.Single(chunk.Descriptors);
        Assert.True(BosWorldTextureCodec.TryDecode(chunk, descriptor, out var image, out var error), error);
        return image;
    }

    private static byte[] PinnedPalette()
    {
        return PaletteBlock(DistinctColours(_ => 0x80), Context(), ThreeLengthCode);
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void HandPackedBlock_DecodesALiteralFiveBackCopiesAndTwoContextSymbolsToThePinnedImage(
        BosPlatform platform)
    {
        var stream = PackBits(PinnedSymbols().Select(Bits));
        Assert.Equal(102, stream.Length);
        var blockAt = 0;
        var chunk = OneTexture(platform, 16, 16, PinnedPalette(), b =>
        {
            blockAt = b.Append(stream);
            return [new Group(0, 0, 0, 0, blockAt)];
        });

        var image = Decode(chunk);

        Assert.Equal(Pinned(), image.Indices);
        Assert.Equal(0, image.MissingBlocks);

        // ⚑ The stream is 801 bits, so the block ends one past its 51st 16-bit word.
        Assert.Equal(blockAt + 102, image.BlockEnds[0]);

        // Control: reading the bits through the bytes in file order (each word's two bytes swapped) is a different
        // stream; it must not reproduce the pinned image.
        var swapped = (byte[])stream.Clone();
        for (var i = 0; i < swapped.Length; i += 2)
        {
            (swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
        }

        var rival = OneTexture(platform, 16, 16, PinnedPalette(), b => [new Group(0, 0, 0, 0, b.Append(swapped))]);
        var rivalDecodes = BosWorldTextureCodec.TryDecode(rival, rival.Descriptors[0], out var misread, out _);
        Assert.False(rivalDecodes && misread.Indices.SequenceEqual(Pinned()));
    }

    [Fact]
    public void LongCodes_UpToSixteenBits_DecodeAcrossWordBoundaries()
    {
        // One code of each length 1..15 ("0", "10", "110", ...) and two of 16 bits: complete and canonical. Code
        // length L starts at 2^L - 2, so first-index[L] = (L - 1) - (2^L - 2); the 16-bit pair is 65534 and 65535.
        var first = new List<(int Length, int Value)>();
        var largest = new List<(int Length, int Value)>();
        for (var length = 1; length <= 15; length++)
        {
            first.Add((length, length - 1 - ((1 << length) - 2)));
            largest.Add((length, (1 << length) - 2));
        }

        first.Add((16, 15 - 65534));
        largest.Add((16, 65535));
        var code = new Code([.. Enumerable.Range(0, 17).Select(k => (ushort)(100 + k))], FirstIndexAt([.. first]),
            LargestAt([.. largest]));

        // Texel i is symbol i mod 17: 15 cycles of 152 bits plus one 1-bit code, 2,281 bits in 143 words.
        var stream = PackBits(Enumerable.Range(0, 256).Select(i => LongBits(i % 17)));
        Assert.Equal(286, stream.Length);
        var blockAt = 0;
        var chunk = OneTexture(BosPlatform.Xbox, 16, 16, PaletteBlock(DistinctColours(_ => 0x80), Context(), code), b =>
        {
            blockAt = b.Append(stream);
            return [new Group(0, 0, 0, 0, blockAt)];
        });

        var image = Decode(chunk);

        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)(100 + i % 17)), image.Indices);
        Assert.Equal(blockAt + 286, image.BlockEnds[0]);
    }

    [Fact]
    public void ContextSymbol_TakesThePreviousTexelOfItsOwnBlockAndZeroAtTheBlockStart()
    {
        // Block 1 opens with context 0, so its first texel is context row 0, slot 0 = 3, then copies it. Had "previous"
        // carried over from block 0 (whose last texel is 9) the texel would be 12.
        var second = PackBits([Bits(0x105), .. Enumerable.Repeat(Bits(0x100), 255)]);
        var chunk = OneTexture(BosPlatform.Ps2, 32, 16, PinnedPalette(), b =>
        {
            var first = b.Append(PackBits(PinnedSymbols().Select(Bits)));
            return [new Group(0, 0, 1, 0, first, b.Append(second))];
        });

        var image = Decode(chunk);

        Assert.All(Enumerable.Range(0, 16), y => Assert.Equal(3, image.Indices[y * 32 + 16]));
        Assert.Equal(0x09, image.Indices[15 * 32 + 15]);
        Assert.Equal(0xAE, image.Indices[2 * 32]);
    }

    [Fact]
    public void Palette_Ps2ReadsTheCsm1OrderAndXboxTheLinearOrder_OnTheSameBytes()
    {
        var stored = DistinctColours(i => i & 0x7F);
        var palette = PaletteBlock(stored, new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode);
        var block = RawBlock(i => i);

        var ps2 = Decode(OneTexture(BosPlatform.Ps2, 16, 16, palette, b => [new Group(0, 0, 0, 0, b.Append(block))]));
        var xbox = Decode(OneTexture(BosPlatform.Xbox, 16, 16, palette, b => [new Group(0, 0, 0, 0, b.Append(block))]));

        // ⚑ PS2 logical index 8 is stored position 16 and 16 is 8 (bits 3 and 4 swapped); 0 and 24 stay put.
        Assert.Equal(stored[16], ps2.Palette[8]);
        Assert.Equal(stored[8], ps2.Palette[16]);
        Assert.Equal(stored[0], ps2.Palette[0]);
        Assert.Equal(stored[24], ps2.Palette[24]);

        // The Xbox reads the same bytes linearly.
        Assert.Equal(stored[8], xbox.Palette[8]);
        Assert.Equal(stored[16], xbox.Palette[16]);

        // Same indices, different pictures: texel (8, 0) is index 8 on both, coloured by stored 16 on the PS2 only.
        Assert.Equal(ps2.Indices, xbox.Indices);
        Assert.Equal(8, ps2.Indices[8]);
        Assert.NotEqual(ps2.ToRgba(), xbox.ToRgba());
        Assert.Equal((byte)16, ps2.ToRgba()[8 * 4]);
        Assert.Equal((byte)8, xbox.ToRgba()[8 * 4]);

        // Alpha stays raw on both (0..0x7F here), with each console's scale recorded.
        Assert.Equal((byte)(16 & 0x7F), ps2.ToRgba()[8 * 4 + 3]);
        Assert.Equal(BosWorldTextureImage.Ps2AlphaScale, ps2.AlphaScale);
        Assert.Equal(BosWorldTextureImage.XboxAlphaScale, xbox.AlphaScale);
    }

    [Fact]
    public void Placement_IsRowMajorInsideABlockAndRowsOuterAcrossAGroup()
    {
        // Block k (storage order) carries texel i = (i + 64 k) mod 256: asymmetric inside the block, distinct per block.
        var chunk = OneTexture(BosPlatform.Ps2, 32, 32, PaletteBlock(DistinctColours(_ => 0x80),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode), b =>
        {
            var offsets = Enumerable.Range(0, 4).Select(k => b.Append(RawBlock(i => i + 64 * k))).ToArray();
            return [new Group(0, 0, 1, 1, offsets)];
        });

        var image = Decode(chunk);

        // ⚑ Spec 9.6: block (bx, by) texel i lands at (16 bx + i mod 16, 16 by + i div 16); the offsets list rows outer.
        var expected = new byte[32 * 32];
        var transposed = new byte[32 * 32];
        var columnsOuter = new byte[32 * 32];
        for (var k = 0; k < 4; k++)
        {
            var bx = k % 2;
            var by = k / 2;
            for (var i = 0; i < 256; i++)
            {
                var value = (byte)(i + 64 * k);
                expected[(16 * by + i / 16) * 32 + 16 * bx + i % 16] = value;
                transposed[(16 * by + i % 16) * 32 + 16 * bx + i / 16] = value;
                columnsOuter[(16 * bx + i / 16) * 32 + 16 * by + i % 16] = value;
            }
        }

        Assert.Equal(expected, image.Indices);
        Assert.Equal(19, image.Indices[1 * 32 + 3]);
        Assert.Equal(19 + 64, image.Indices[1 * 32 + 19]);
        Assert.Equal(19 + 128, image.Indices[17 * 32 + 3]);

        // Controls: the transposed placement (texel (3, 1) would read 49) and the columns-outer block order both fail.
        Assert.NotEqual(transposed, image.Indices);
        Assert.Equal(49, transposed[1 * 32 + 3]);
        Assert.NotEqual(columnsOuter, image.Indices);
    }

    [Fact]
    public void PartialGrid_LeavesOmittedBlocksAtIndexZeroUncoveredAndCounted()
    {
        // 40 x 20 texels is a 3 x 2 grid; the groups list (0, 0), (1, 0) and (2, 1), so (2, 0), (0, 1), (1, 1) are
        // omitted. Palette entry 0 has alpha 0x80, so an uncovered texel's alpha 0 comes from coverage alone.
        var chunk = OneTexture(BosPlatform.Ps2, 40, 20, PaletteBlock(DistinctColours(_ => 0x80),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode), b =>
        {
            var a = b.Append(RawBlock(_ => 0x11));
            var c = b.Append(RawBlock(i => i));
            var d = b.Append(RawBlock(_ => 0x33));
            return [new Group(0, 0, 1, 0, a, c), new Group(2, 1, 2, 1, d)];
        });
        var descriptor = chunk.Descriptors[0];

        var image = Decode(chunk);

        Assert.Equal((3, 2), (descriptor.BlockColumns, descriptor.BlockRows));
        Assert.Equal(3, descriptor.MissingBlocks);
        Assert.Equal(3, image.MissingBlocks);
        Assert.Equal([true, true, false, false, false, true], image.BlockPresent);
        Assert.Equal(-1, image.BlockEnds[2]);
        Assert.Equal(40 * 20, image.Indices.Length);

        // Covered: block (1, 0) holds i, block (2, 1) is cropped to 8 x 4 texels of 0x33.
        Assert.Equal(16 * 3 + 5, image.Indices[3 * 40 + 21]);
        Assert.Equal(0x33, image.Indices[19 * 40 + 39]);
        Assert.True(image.IsCovered(39, 19));

        // Omitted: index 0, uncovered, alpha 0; covered texels keep the raw PS2 alpha 0x80 (no rescale, no polarity).
        Assert.Equal(0, image.Indices[5 * 40 + 35]);
        Assert.False(image.IsCovered(35, 5));
        Assert.False(image.IsCovered(5, 17));
        var rgba = image.ToRgba();
        Assert.Equal(0, rgba[(5 * 40 + 35) * 4 + 3]);
        Assert.Equal(0x80, rgba[(3 * 40 + 21) * 4 + 3]);
    }

    [Fact]
    public void GroupTerminator_MayBeTheChunksLastByte_AndAListWithoutOneIsRefused()
    {
        var builder = new ChunkBuilder(BosPlatform.Xbox, 1);
        builder.SetDescriptor(0, 16, 16);
        var paletteAt = builder.Append(PinnedPalette());
        var blockAt = builder.Append(PackBits(PinnedSymbols().Select(Bits)));
        builder.AppendDataArea(0, paletteAt, new Group(0, 0, 0, 0, blockAt));
        var bytes = builder.Build();

        // ⚑ The data area is laid out last, so its 0xFF terminator is the chunk's final byte: only that byte is read.
        Assert.Equal(BosWorldTexturePack.GroupListTerminator, bytes[^1]);
        var chunk = ReadSingleChunk(bytes, BosPlatform.Xbox);
        var descriptor = chunk.Descriptors[0];
        Assert.Null(descriptor.Problem);
        Assert.Equal(bytes.Length, descriptor.DataEnd);
        Assert.Equal(Pinned(), Decode(chunk).Indices);

        // Control: the same chunk without its terminator is refused, naming the missing 0xFF.
        var cut = ReadSingleChunk(bytes[..^1], BosPlatform.Xbox);
        Assert.Contains("no 0xFF terminator", cut.Descriptors[0].Problem, StringComparison.Ordinal);
        Assert.False(BosWorldTextureCodec.TryDecode(cut, cut.Descriptors[0], out _, out var error));
        Assert.Contains("no 0xFF terminator", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0x100)]
    [InlineData(1, 0x104)]
    [InlineData(5, 0x101)]
    [InlineData(14, 0x103)]
    [InlineData(16, 0x102)]
    public void BackCopy_ReachingBeforeTheBlockStart_IsRefused(int literals, int copy)
    {
        // `literals` texels of 7, then a copy reaching one texel before the block start.
        var symbols = Enumerable.Repeat(7, literals).Append(copy).Concat(Enumerable.Repeat(9, 255 - literals));
        var chunk = OneTexture(BosPlatform.Ps2, 16, 16, PinnedPalette(),
            b => [new Group(0, 0, 0, 0, b.Append(PackBits(symbols.Select(Bits))))]);

        Assert.False(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[0], out _, out var error));
        Assert.Contains("before the block start", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 0x100)]
    [InlineData(2, 0x104)]
    [InlineData(15, 0x103)]
    [InlineData(16, 0x101)]
    [InlineData(17, 0x102)]
    public void BackCopy_ReachingTheBlockStartExactly_Decodes(int literals, int copy)
    {
        // Control for the refusal above: one more literal and the same copy lands on texel 0 or later.
        var symbols = Enumerable.Repeat(7, literals).Append(copy).Concat(Enumerable.Repeat(9, 255 - literals));
        var chunk = OneTexture(BosPlatform.Ps2, 16, 16, PinnedPalette(),
            b => [new Group(0, 0, 0, 0, b.Append(PackBits(symbols.Select(Bits))))]);

        var image = Decode(chunk);

        Assert.Equal(7, image.Indices[literals]);
    }

    [Fact]
    public void Bitstream_RunningOffTheChunk_IsRefused()
    {
        // Lay the block out LAST and cut it short: 40 of its 51 words. The data area is written first with a
        // placeholder block offset, then pointed at the block.
        var builder = new ChunkBuilder(BosPlatform.Ps2, 1);
        builder.SetDescriptor(0, 16, 16);
        var paletteAt = builder.Append(PinnedPalette());
        var data = builder.AppendDataArea(0, paletteAt, new Group(0, 0, 0, 0, paletteAt));
        var blockAt = builder.Append(PackBits(PinnedSymbols().Select(Bits))[..80]);
        builder.WriteU32(data + 8, (uint)(blockAt - builder.DescriptorOffset(0)));
        var chunk = ReadSingleChunk(builder.Build(), BosPlatform.Ps2);

        Assert.False(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[0], out _, out var error));
        Assert.Contains("runs off the chunk", error, StringComparison.Ordinal);
    }

    [Fact]
    public void MalformedCodeTables_AreRefused()
    {
        var block = PackBits(PinnedSymbols().Select(Bits));
        var context = Context();
        var colours = DistinctColours(_ => 0x80);

        // A first-index entry pointing past the 10-symbol table.
        var pastTable = new Code(ThreeLengthCode.Symbols, FirstIndexAt((2, 100), (3, -1), (4, -6)),
            ThreeLengthCode.LargestCode);
        // No code of any length.
        var noCode = new Code(ThreeLengthCode.Symbols, ThreeLengthCode.FirstIndex, LargestAt());
        // Context symbol 0x10D would read slot 8 of an 8-slot row.
        var ninthContext = new Code([0x10D, .. ThreeLengthCode.Symbols[1..]], ThreeLengthCode.FirstIndex,
            ThreeLengthCode.LargestCode);

        foreach (var (code, message) in new[]
                 {
                     (pastTable, "outside the 10-symbol table"),
                     (noCode, "no code of 16 bits or fewer"),
                     (ninthContext, "context symbol 0x10D")
                 })
        {
            var chunk = OneTexture(BosPlatform.Xbox, 16, 16, PaletteBlock(colours, context, code),
                b => [new Group(0, 0, 0, 0, b.Append(block))]);

            Assert.False(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[0], out _, out var error));
            Assert.Contains(message, error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PaletteBlock_WhoseTablesLeaveTheChunk_IsRefused()
    {
        // S = 0x10000 symbols cannot fit; the palette is the last thing in the chunk.
        var palette = PinnedPalette();
        BinaryPrimitives.WriteInt32LittleEndian(palette.AsSpan(BosWorldTexturePalette.SymbolCountOffset), 0x10000);
        var builder = new ChunkBuilder(BosPlatform.Ps2, 1);
        builder.SetDescriptor(0, 16, 16);
        var blockAt = builder.Append(PackBits(PinnedSymbols().Select(Bits)));
        var data = builder.AppendDataArea(0, blockAt, new Group(0, 0, 0, 0, blockAt));
        var paletteAt = builder.Append(palette);
        builder.WriteU32(data, (uint)(paletteAt - builder.DescriptorOffset(0)));
        var chunk = ReadSingleChunk(builder.Build(), BosPlatform.Ps2);

        Assert.False(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[0], out _, out var error));
        Assert.Contains("declares 65536 symbols", error, StringComparison.Ordinal);

        // Control: the same palette with its real count decodes.
        builder.WriteU32(paletteAt + BosWorldTexturePalette.SymbolCountOffset, 10);
        Assert.Equal(Pinned(), Decode(ReadSingleChunk(builder.Build(), BosPlatform.Ps2)).Indices);
    }
}
