using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     <c>BtdFile.ReadLevelWindow</c>: a window of level-L texels, texel g at FILE sample g &lt;&lt; L, built as the
///     game builds clipmap level L (the level-4 base arrays merged with the stored blocks of levels 3 down to L;
///     FO76-CLIPMAP VERDICT rows 1 and 2; FO76-CLIPMAP-DRAW design 9.1 and 15). On
///     <see cref="SyntheticOddFallout76Btd" /> (9 x 9 cells, res 1,152, every value a function of the file sample: raw
///     height 23 x + 31 y + 1, never 0 in the file; every block position past the file holds the sentinel 0xBEEF).
///     Every expected value is the fixture's function at the file sample, computed by this class (never by the
///     reader), with the hand-walked literals beside it. Each test names the wrong implementation it catches.
/// </summary>
public class BtdLevelWindowTests
{
    private const int Res = SyntheticOddFallout76Btd.Resolution;

    // The fixture's header walk (SyntheticOddFallout76Btd's summary): the level-1 block table (5 x 5 entries of
    // 8 bytes, no color pairing) at 0x91E8 and the block data at 0x97C0.
    private const int Level1TableOffset = 0x91E8;
    private const int Level1BlocksPerSide = 5;
    private const int BlockDataOffset = 0x97C0;

    /// <summary>
    ///     The whole file at each level, texels 0..(1,152 &gt;&gt; L) - 1 on both axes: every height and every stored
    ///     land-texture word equals the fixture at file sample (g &lt;&lt; L). Blocks read, each once: level 3 2 x 2 =
    ///     4, level 2 3 x 3 = 9, level 1 5 x 5 = 25, level 0 9 x 9 = 81; so 119 / 38 / 13 / 4 / 0 for L = 0..4. The
    ///     last texel is file sample 1,152 - 2^L on both axes: raw 54 (1,152 - 2^L) + 1 = 62,155 / 62,101 / 61,993 /
    ///     61,777 / 61,345.
    ///     Near misses: words reordered as GetCellLandTexture reorders them; the land-texture half read from the
    ///     height half; an even row read as 128 columns (LoadBlockLines16's order broken); the base row stride by
    ///     cells instead of 8 per cell; a block inflated once per row (blocks read above 4 / 9 / 25 / 81); finer
    ///     blocks than L read (a level-1 window reading level-0 blocks counts 119, not 38).
    /// </summary>
    [Theory]
    [InlineData(0, 119, 62_155)]
    [InlineData(1, 38, 62_101)]
    [InlineData(2, 13, 61_993)]
    [InlineData(3, 4, 61_777)]
    [InlineData(4, 0, 61_345)]
    public void WholeFile_EveryTexelEqualsTheFixtureAtItsFileSample(int level, int blocks, int lastRaw)
    {
        using var btd = Open();
        var side = Res >> level;
        var heights = new ushort[side * side];
        var words = new ushort[side * side];

        var result = btd.ReadLevelWindow(level, 0, 0, side, side, heights, words);

        Assert.Equal(0, result.FailedBlockCount);
        Assert.Null(result.FirstFailureMessage);
        Assert.Equal(blocks, result.BlocksRead);
        Assert.Equal(1, heights[0]); // file sample (0, 0): 23 x 0 + 31 x 0 + 1
        Assert.Equal(lastRaw, heights[^1]);
        var (expectedHeights, expectedWords) = Expected(level, 0, 0, side, side);
        Assert.Equal(expectedHeights, heights);
        Assert.Equal(expectedWords, words);
    }

    /// <summary>
    ///     The even-even texels of a level are not stored in its blocks: they hold the coarser level's value. Level 0,
    ///     texels (0..16, 0..16): file (1, 0) raw 24 (level 0's block), (2, 0) 47 (level 1), (4, 4) 217 (level 2),
    ///     (8, 8) 433 (level 3), (16, 16) 865 and (0, 0) 1 (the level-4 base). Level 1, texels (0..8, 0..8): texel
    ///     (1, 1) = file (2, 2) raw 109 (level 1's own block), texel (2, 2) = file (4, 4) 217 (level 2), texel (8, 8)
    ///     = file (16, 16) 865 (the base). No land-texture array: the heights alone are read.
    ///     Near miss: a reader of the level's own blocks only reads 0 at every even-even texel.
    /// </summary>
    [Fact]
    public void EvenEvenTexels_HoldTheCoarserLevelsValue()
    {
        using var btd = Open();
        var level0 = new ushort[17 * 17];
        var result0 = btd.ReadLevelWindow(0, 0, 0, 17, 17, level0, null);
        Assert.Equal(0, result0.FailedBlockCount);

        Assert.Equal(0, SyntheticOddFallout76Btd.OwnerLevel(1, 0));
        Assert.Equal(24, level0[(0 * 17) + 1]);
        Assert.Equal(1, SyntheticOddFallout76Btd.OwnerLevel(2, 0));
        Assert.Equal(47, level0[(0 * 17) + 2]);
        Assert.Equal(2, SyntheticOddFallout76Btd.OwnerLevel(4, 4));
        Assert.Equal(217, level0[(4 * 17) + 4]);
        Assert.Equal(3, SyntheticOddFallout76Btd.OwnerLevel(8, 8));
        Assert.Equal(433, level0[(8 * 17) + 8]);
        Assert.Equal(4, SyntheticOddFallout76Btd.OwnerLevel(16, 16));
        Assert.Equal(865, level0[(16 * 17) + 16]);
        Assert.Equal(1, level0[0]);
        Assert.Equal(Expected(0, 0, 0, 17, 17).Heights, level0);

        var level1 = new ushort[9 * 9];
        var result1 = btd.ReadLevelWindow(1, 0, 0, 9, 9, level1, null);
        Assert.Equal(0, result1.FailedBlockCount);
        Assert.Equal(109, level1[(1 * 9) + 1]);
        Assert.Equal(217, level1[(2 * 9) + 2]);
        Assert.Equal(865, level1[(8 * 9) + 8]);
        Assert.Equal(Expected(1, 0, 0, 9, 9).Heights, level1);
    }

    /// <summary>
    ///     A window starting at texel -3 on both axes, 8 x 8: the texels below 0 read 0 (heights and words), the rest
    ///     equal the fixture. Element (3, 3) is texel (0, 0), file (0, 0): raw 1; element (7, 7) is file
    ///     (4 &lt;&lt; L, 4 &lt;&lt; L): raw 54 x 4 x 2^L + 1 = 217 / 433 / 865 / 1,729 / 3,457.
    ///     Near misses: a negative texel clamped to 0 (reads raw 1 there, not 0); a negative position used as an index
    ///     (throws or reads another row).
    /// </summary>
    [Theory]
    [InlineData(0, 217)]
    [InlineData(1, 433)]
    [InlineData(2, 865)]
    [InlineData(3, 1_729)]
    [InlineData(4, 3_457)]
    public void WindowBelowTexelZero_ReadsZeroThere(int level, int raw77)
    {
        using var btd = Open();
        var heights = new ushort[8 * 8];
        var words = new ushort[8 * 8];

        var result = btd.ReadLevelWindow(level, -3, -3, 8, 8, heights, words);

        Assert.Equal(0, result.FailedBlockCount);
        Assert.Equal(0, heights[0]);
        Assert.Equal(0, heights[(3 * 8) + 2]);
        Assert.Equal(0, heights[(2 * 8) + 3]);
        Assert.Equal(1, heights[(3 * 8) + 3]);
        Assert.Equal(raw77, heights[(7 * 8) + 7]);
        var (expectedHeights, expectedWords) = Expected(level, -3, -3, 8, 8);
        Assert.Equal(expectedHeights, heights);
        Assert.Equal(expectedWords, words);
    }

    /// <summary>
    ///     A window ending past the file on one axis: 12 texels from (1,152 &gt;&gt; L) - 4, so 4 in the file and 8
    ///     past it, by 4 texels from (300 &gt;&gt; L) on the other axis. The 32 texels past the file read 0, heights
    ///     and words. The level 1 to 3 blocks reach past the file and hold 0xBEEF (raw 48,879) there: at level 1,
    ///     texel 577 is file 1,154 (owner level 1, by y = 300 a multiple of 4), inside block 4 (file 1,024..1,279).
    ///     Near misses: no sample limit (48,879 or 0x7FFF from a block; at level 0 and 4 the next row's block or base
    ///     entries); the limit taken as NCells x 128 + 128.
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public void WindowPastTheFile_ReadsZeroThere(int level, bool pastEast)
    {
        using var btd = Open();
        var along = (Res >> level) - 4;
        var across = 300 >> level;
        var x0 = pastEast ? along : across;
        var y0 = pastEast ? across : along;
        var width = pastEast ? 12 : 4;
        var height = pastEast ? 4 : 12;
        var heights = new ushort[width * height];
        var words = new ushort[width * height];

        var result = btd.ReadLevelWindow(level, x0, y0, width, height, heights, words);

        Assert.Equal(0, result.FailedBlockCount);
        var (expectedHeights, expectedWords) = Expected(level, x0, y0, width, height);
        Assert.Equal(32, expectedHeights.Count(value => value == 0)); // the 8 x 4 texels past the file
        Assert.Equal(expectedHeights, heights);
        Assert.Equal(expectedWords, words);
        if (level == 1 && pastEast)
        {
            Assert.Equal(0, heights[5]); // texel (577, 150): the block holds 0xBEEF there
        }
    }

    /// <summary>Raw-deflate blocks use the fallback decoder without losing their height or texture samples.</summary>
    [Fact]
    public void RawDeflateBlock_ReadsTheSameSamplesAsZlib()
    {
        var bytes = (byte[])SyntheticOddFallout76Btd.Bytes.Clone();
        var entry = Level1TableOffset + ((Level1BlocksPerSide + 1) << 3);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 4));
        Assert.Equal(0x78, bytes[BlockDataOffset + (int)offset]);
        Assert.True(size > 6);
        // Strip the two-byte zlib header and four-byte checksum by narrowing this entry's range.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry), offset + 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entry + 4), size - 6);
        using var btd = new BtdFile(bytes);
        var heights = new ushort[400 * 8];
        var words = new ushort[400 * 8];

        var result = btd.ReadLevelWindow(0, 200, 300, 400, 8, heights, words);

        Assert.Equal(0, result.FailedBlockCount);
        Assert.Equal(10, result.BlocksRead);
        var expected = Expected(0, 200, 300, 400, 8);
        Assert.Equal(expected.Heights, heights);
        Assert.Equal(expected.Words, words);
    }

    /// <summary>
    ///     One damaged block: level-1 block (1, 1) (file 256..511 on both axes; table entry 6 of the level-1 table)
    ///     has every compressed byte set to 0xFF, which neither zlib nor raw deflate accepts. A level-0 window over
    ///     file 200..599 touches level-3 block 1 x 1, level-2 2 x 2, level-1 3 x 3 and level-0 4 x 4 blocks (1 + 4 +
    ///     9 + 16 = 30): 29 read, 1 failed, no exception. The failed block's own samples read 0 (128 x 128 - 64 x 64 =
    ///     12,288 positions, heights and words); every other sample, its even-even positions included, equals the
    ///     fixture. Controls: the intact file gives 30 read and no zero there; the tile path over the same block
    ///     (GetCellHeightMap of cell (-3, -3), file 192..319) throws, so the damage is real.
    ///     Near misses: a throw for the bad block; the whole window zeroed; the block's even-even positions zeroed
    ///     too; the failure not counted.
    /// </summary>
    [Fact]
    public void CorruptedBlock_ReadsZeroInItsOwnSamplesOnlyAndIsCounted()
    {
        const int origin = 200;
        const int side = 400;
        var corrupted = WithCorruptedLevel1Block(1, 1);
        using var btd = new BtdFile(corrupted);
        var heights = new ushort[side * side];
        var words = new ushort[side * side];

        var result = btd.ReadLevelWindow(0, origin, origin, side, side, heights, words);

        Assert.Equal(1, result.FailedBlockCount);
        Assert.Equal(29, result.BlocksRead);
        Assert.NotNull(result.FirstFailureMessage);
        Assert.StartsWith("level 1 block (1, 1): ", result.FirstFailureMessage, StringComparison.Ordinal);

        var (expectedHeights, expectedWords) = Expected(0, origin, origin, side, side);
        var zeroed = 0;
        for (var y = origin; y < origin + side; y++)
        {
            for (var x = origin; x < origin + side; x++)
            {
                if (x is >= 256 and < 512 && y is >= 256 and < 512 && SyntheticOddFallout76Btd.OwnerLevel(x, y) == 1)
                {
                    var index = ((y - origin) * side) + (x - origin);
                    expectedHeights[index] = 0;
                    expectedWords[index] = 0;
                    zeroed++;
                }
            }
        }

        Assert.Equal(12_288, zeroed);
        Assert.Equal(expectedHeights, heights);
        Assert.Equal(expectedWords, words);

        using var intact = Open();
        var intactHeights = new ushort[side * side];
        var intactResult = intact.ReadLevelWindow(0, origin, origin, side, side, intactHeights, null);
        Assert.Equal(0, intactResult.FailedBlockCount);
        Assert.Equal(30, intactResult.BlocksRead);
        Assert.DoesNotContain((ushort)0, intactHeights);

        var cell = new ushort[128 * 128];
        Assert.Throws<InvalidDataException>(() => btd.GetCellHeightMap(cell, -3, -3));
    }

    /// <summary>
    ///     Cell (1, -2)'s window at each level, from the reader's own origin: texel (CellOriginSampleX(1) &gt;&gt; L,
    ///     CellOriginSampleY(-2) &gt;&gt; L), 128 &gt;&gt; L a side, equals the fixture from the game's origin res/2 +
    ///     128c = (704, 320) (both multiples of 16, so element 0 is file (704, 320) at every level: raw 23 x 704 + 31 x
    ///     320 + 1 = 26,113). The control windows must differ, or this test could not catch them: the old origin
    ///     128 (c - CellMin) = (640, 256) reads raw 22,657 first; one texel east reads 26,113 + 23 x 2^L first.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void CellWindow_IsAtTheGameOrigin_NotTheOldOriginNorOneTexelOff(int level)
    {
        using var btd = Open();
        var side = 128 >> level;
        var x0 = btd.CellOriginSampleX(1) >> level;
        var y0 = btd.CellOriginSampleY(-2) >> level;
        var (expected, _) = Expected(level, SyntheticOddFallout76Btd.Origin(1) >> level,
            SyntheticOddFallout76Btd.Origin(-2) >> level, side, side);

        var heights = new ushort[side * side];
        Assert.Equal(0, btd.ReadLevelWindow(level, x0, y0, side, side, heights, null).FailedBlockCount);
        Assert.Equal(26_113, heights[0]);
        Assert.Equal(expected, heights);

        var oldOrigin = new ushort[side * side];
        _ = btd.ReadLevelWindow(level, (128 * (1 - SyntheticOddFallout76Btd.CellMin)) >> level,
            (128 * (-2 - SyntheticOddFallout76Btd.CellMin)) >> level, side, side, oldOrigin, null);
        Assert.Equal(22_657, oldOrigin[0]);
        Assert.NotEqual(expected, oldOrigin);

        var oneTexelEast = new ushort[side * side];
        _ = btd.ReadLevelWindow(level, x0 + 1, y0, side, side, oneTexelEast, null);
        Assert.Equal(26_113 + (23 << level), oneTexelEast[0]);
        Assert.NotEqual(expected, oneTexelEast);
    }

    /// <summary>
    ///     A Starfield-style file (four zero cell bounds; a header-only file as BtdCellOriginTests builds it) is
    ///     refused: its terrain program is not read. Near miss: a Starfield file read by the Fallout 76 block layout.
    /// </summary>
    [Fact]
    public void StarfieldStyleFile_IsRefused()
    {
        var bytes = new byte[44 + 8 + 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -500f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 1_152);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 1_152);
        using var btd = new BtdFile(bytes);
        Assert.True(btd.IsStarfield);

        var heights = new ushort[4];
        Assert.Throws<NotSupportedException>(() => btd.ReadLevelWindow(0, 0, 0, 2, 2, heights, null));
    }

    /// <summary>
    ///     A block cache shared by two windows of the same block rows (fix pass BEH-1 part a): level-0 windows (200,
    ///     200) and (200, 208), 400 x 8 each, touch the same 10 blocks (by hand: level 0 x 200..599, row 200..215:
    ///     blocks 1 to 4 of block row 1; level 1 texels x 100..299, rows 100..107: blocks 0 to 2 of row 0; level 2
    ///     50..149: blocks 0 and 1; level 3 25..74: block 0). The first read inflates 10, the second none and takes 10
    ///     from the cache; both read the texels a read without the cache reads. Near miss: no reuse (20 inflations).
    /// </summary>
    [Fact]
    public void BlockCache_WindowsSharingABlockRow_InflateEachBlockOnce()
    {
        using var btd = Open();
        var cache = new BtdBlockCache(64);
        var first = new ushort[400 * 8];
        var second = new ushort[400 * 8];
        var secondWords = new ushort[400 * 8];

        Assert.Equal(10, btd.ReadLevelWindow(0, 200, 200, 400, 8, first, null, cache).BlocksRead);
        Assert.Equal((10L, 0L, 10), (cache.Inflations, cache.Hits, cache.Count));
        Assert.Equal(10, btd.ReadLevelWindow(0, 200, 208, 400, 8, second, secondWords, cache).BlocksRead);
        Assert.Equal((10L, 10L), (cache.Inflations, cache.Hits));

        var (expected, expectedWords) = Expected(0, 200, 208, 400, 8);
        Assert.Equal(expected, second);
        Assert.Equal(expectedWords, secondWords);
        var uncached = new ushort[400 * 8];
        _ = btd.ReadLevelWindow(0, 200, 200, 400, 8, uncached, null);
        Assert.Equal(uncached, first);
    }

    /// <summary>
    ///     A block is keyed by its OWN level: a level-1 window (0, 0) 192 x 4 stores level-1 blocks 0 and 1, level-2
    ///     block 0 and level-3 block 0 (4 inflations); a level-0 window (0, 0) 384 x 8 then needs level-0 blocks 0, 1
    ///     and 2 (3 inflations: indices that level 1 also has) and takes the other four from the cache. Its texels are
    ///     the fixture's. Near miss: a cache keyed by the index alone (level-0 blocks 0 and 1 served from level 1's:
    ///     wrong texels, 5 inflations).
    /// </summary>
    [Fact]
    public void BlockCache_KeysABlockByItsOwnLevel()
    {
        using var btd = Open();
        var cache = new BtdBlockCache(64);
        var level1 = new ushort[192 * 4];
        var level0 = new ushort[384 * 8];

        _ = btd.ReadLevelWindow(1, 0, 0, 192, 4, level1, null, cache);
        Assert.Equal(4L, cache.Inflations);
        Assert.Equal(7, btd.ReadLevelWindow(0, 0, 0, 384, 8, level0, null, cache).BlocksRead);
        Assert.Equal((7L, 4L), (cache.Inflations, cache.Hits));
        Assert.Equal(Expected(0, 0, 0, 384, 8).Heights, level0);
        Assert.Equal(Expected(1, 0, 0, 192, 4).Heights, level1);
    }

    /// <summary>
    ///     A block that fails to decode is never stored: with level-1 block (1, 1) corrupted, a level-0 window (200,
    ///     300) 400 x 8 touches 10 blocks (as the first cache test, one block row up at levels 0 and 1), reads 9; the
    ///     cache holds those 9. Read again, the bad block fails again (counted) and the 9 come from the cache; the
    ///     texels are the same as without the cache. Near miss: the failed block stored as good (the second read
    ///     failing nothing).
    /// </summary>
    [Fact]
    public void BlockCache_DoesNotStoreACorruptedBlock()
    {
        using var btd = new BtdFile(WithCorruptedLevel1Block(1, 1));
        var cache = new BtdBlockCache(64);
        var first = new ushort[400 * 8];
        var second = new ushort[400 * 8];
        var uncached = new ushort[400 * 8];

        var firstRead = btd.ReadLevelWindow(0, 200, 300, 400, 8, first, null, cache);
        Assert.Equal((9, 1), (firstRead.BlocksRead, firstRead.FailedBlockCount));
        Assert.Equal((9L, 9), (cache.Inflations, cache.Count));
        var secondRead = btd.ReadLevelWindow(0, 200, 300, 400, 8, second, null, cache);
        Assert.Equal((9, 1), (secondRead.BlocksRead, secondRead.FailedBlockCount));
        Assert.StartsWith("level 1 block (1, 1): ", secondRead.FirstFailureMessage, StringComparison.Ordinal);
        Assert.Equal((9L, 9L), (cache.Inflations, cache.Hits));
        _ = btd.ReadLevelWindow(0, 200, 300, 400, 8, uncached, null);
        Assert.Equal(uncached, first);
        Assert.Equal(uncached, second);
    }

    /// <summary>
    ///     The cache never holds more than its capacity: a cache of 3 over the 10-block window of the first cache test
    ///     holds 3 after one read and after a second, and the texels are the fixture's. Near miss: an unbounded cache
    ///     (10 held).
    /// </summary>
    [Fact]
    public void BlockCache_HoldsNoMoreThanItsCapacity()
    {
        using var btd = Open();
        var cache = new BtdBlockCache(3);
        var heights = new ushort[400 * 8];

        _ = btd.ReadLevelWindow(0, 200, 200, 400, 8, heights, null, cache);
        Assert.Equal(3, cache.Count);
        _ = btd.ReadLevelWindow(0, 200, 200, 400, 8, heights, null, cache);
        Assert.Equal(3, cache.Count);
        Assert.Equal(Expected(0, 200, 200, 400, 8).Heights, heights);
    }

    private static BtdFile Open()
    {
        return new BtdFile(SyntheticOddFallout76Btd.Bytes);
    }

    /// <summary>
    ///     The fixture's heights and stored land-texture words for a level window, element (i, j) at j x width + i: the
    ///     function at file sample ((x0 + i) &lt;&lt; level, (y0 + j) &lt;&lt; level), 0 past the file.
    /// </summary>
    private static (ushort[] Heights, ushort[] Words) Expected(int level, int x0, int y0, int width, int height)
    {
        var heights = new ushort[width * height];
        var words = new ushort[width * height];
        for (var j = 0; j < height; j++)
        {
            for (var i = 0; i < width; i++)
            {
                var x = (x0 + i) << level;
                var y = (y0 + j) << level;
                if (!SyntheticOddFallout76Btd.InFile(x, y))
                {
                    continue;
                }

                heights[(j * width) + i] = (ushort)SyntheticOddFallout76Btd.RawHeight(x, y);
                words[(j * width) + i] = StoredLandTextureWord(x, y);
            }
        }

        return (heights, words);
    }

    /// <summary>
    ///     The stored land-texture word at an in-file sample: the fixture's decoded word with its five 3-bit groups in
    ///     reverse order (the fixture's own storage rule; the reader returns stored words unreordered).
    /// </summary>
    private static ushort StoredLandTextureWord(int x, int y)
    {
        var decoded = SyntheticOddFallout76Btd.LandTextureWord(x, y);
        var stored = 0;
        for (var group = 0; group < 5; group++)
        {
            stored |= ((decoded >> (3 * group)) & 7) << (3 * (4 - group));
        }

        return (ushort)stored;
    }

    /// <summary>
    ///     A copy of the fixture with every compressed byte of level-1 block (<paramref name="blockX" />,
    ///     <paramref name="blockY" />) set to 0xFF: a zlib header that fails its check, and as raw deflate a block of
    ///     the reserved type 3. The entry must point at a zlib stream (first byte 0x78), or the table offset is wrong.
    /// </summary>
    private static byte[] WithCorruptedLevel1Block(int blockX, int blockY)
    {
        var bytes = (byte[])SyntheticOddFallout76Btd.Bytes.Clone();
        var entry = Level1TableOffset + (((blockY * Level1BlocksPerSide) + blockX) << 3);
        var offset = BlockDataOffset + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry));
        var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 4));
        Assert.True(size > 2, "the table entry names a compressed block");
        Assert.Equal(0x78, bytes[offset]);
        bytes.AsSpan(offset, size).Fill(0xFF);
        return bytes;
    }
}
