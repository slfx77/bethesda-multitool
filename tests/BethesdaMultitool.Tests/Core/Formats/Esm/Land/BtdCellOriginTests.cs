using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     Where <c>BtdFile</c> places a Fallout 76 cell in the terrain file: cell c starts at file sample res/2 + 128c on
///     each axis (the game's rule: Fallout76.exe 0x073A245, 0x0735C2D, 0x074F350; FO76-CLIPMAP VERDICT row 4), not at
///     128 (c - CellMin). On <see cref="SyntheticOddFallout76Btd" /> (9 x 9 cells, res 1,152) the two differ by D = 64
///     samples on both axes, as on Appalachia. The other Fallout 76 fixtures that read samples or the header maps
///     (SyntheticFallout76Btd, BtdFileTests' 2 x 2 header) have D = 0 and stay the even-grid pins; the header-only
///     TerrainLodRingPlanTests.HeaderOnlyBtd (res 128, cell (1, 1): D = 192) and TerrainLodSelectionTests.HeaderOnlyBtd
///     (res 512 x 1,024, cells (-2, -3) to (1, 4): D = 0 on x, 128 on y) read no samples.
///     Every literal is derived from the fixture's layout rule (raw H = 23 x + 31 y + 1 at FILE sample (x, y), height =
///     -700 + raw / 2), in the comment beside it and in FO76-BTD-ORIGIN package/notes/s2_literals.py, never from the
///     reader. FO76-BTD-ORIGIN design 6.2; each test names the wrong implementation it catches.
/// </summary>
public class BtdCellOriginTests
{
    private const int Res = SyntheticOddFallout76Btd.Resolution;

    /// <summary>
    ///     Origin = 576 + 128c. Near miss: 128 (c - CellMin) gives 0, 512, 896, 1,024; a single-axis origin fails the
    ///     other axis's assertion.
    /// </summary>
    [Theory]
    [InlineData(-4, 64)] // 576 - 512
    [InlineData(0, 576)] // 1,152 / 2
    [InlineData(3, 960)] // 576 + 384: the cell whose window crosses from tile 0 into tile 1
    [InlineData(4, 1_088)] // 576 + 512: half of the window lies past the file
    public void CellOrigin_IsHalfResolutionPlus128c(int cell, int expected)
    {
        using var btd = Open();
        Assert.Equal(Res, btd.SampleResolutionX);
        Assert.Equal(Res, btd.SampleResolutionY);
        Assert.Equal(expected, btd.CellOriginSampleX(cell));
        Assert.Equal(expected, btd.CellOriginSampleY(cell));
    }

    /// <summary>
    ///     Cell (0, 0) local (1, 1) at every lod: file sample 576 + (1 &lt;&lt; lod) on both axes, raw 54 s + 1 for
    ///     s = 577, 578, 580, 584, 592. Read through GetCellHeightSample and through GetCellHeightMap (the window copy).
    ///     Near miss, the old origin 512: raw 27,703 / 27,757 / 27,865 / 28,081 / 28,513.
    /// </summary>
    [Theory]
    [InlineData(0, 31_159, 14_879.5f)] // 54 x 577 + 1
    [InlineData(1, 31_213, 14_906.5f)] // 54 x 578 + 1
    [InlineData(2, 31_321, 14_960.5f)] // 54 x 580 + 1
    [InlineData(3, 31_537, 15_068.5f)] // 54 x 584 + 1
    [InlineData(4, 31_969, 15_284.5f)] // 54 x 592 + 1: a level-4 base position (592 = 16 x 37)
    public void HeightSample_AtTheGameOrigin(int lod, int raw, float height)
    {
        using var btd = Open();
        Assert.Equal(height, btd.GetCellHeightSample(0, 0, 1, 1, lod));

        var n = 128 >> lod;
        var map = new ushort[n * n];
        btd.GetCellHeightMap(map, 0, 0, lod);
        Assert.Equal(raw, map[n + 1]);
    }

    /// <summary>
    ///     Cell (-1, 2) local (0, 0): file (448, 832), raw 23 x 448 + 31 x 832 + 1 = 36,097 = 17,348.5. Near misses: the
    ///     old origin (384, 768) 15,620.5; a shift on x only (x old 384, y game 832) 16,612.5; on y only (x game 448,
    ///     y old 768) 16,356.5.
    /// </summary>
    [Fact]
    public void HeightSample_OnBothAxes()
    {
        using var btd = Open();
        Assert.Equal(17_348.5f, btd.GetCellHeightSample(-1, 2, 0, 0));

        var map = new ushort[128 * 128];
        btd.GetCellHeightMap(map, -1, 2);
        Assert.Equal(36_097, map[0]);
    }

    /// <summary>
    ///     The first cell (-4, -4) local (0, 0): file (64, 64), raw 54 x 64 + 1 = 3,457 = 1,028.5. File samples 0..63
    ///     belong to no cell. Near miss: the old origin reads file (0, 0), raw 1 = -699.5.
    /// </summary>
    [Fact]
    public void HeightSample_FirstCell()
    {
        using var btd = Open();
        Assert.Equal(1_028.5f, btd.GetCellHeightSample(-4, -4, 0, 0));
    }

    /// <summary>
    ///     Cell (3, 3) starts at 960: its 128-sample window covers file 960..1,087 on both axes, so it reads from four
    ///     tiles (tile 0 = 0..1,023, tile 1 = 1,024..). Every one of the 16,384 samples equals H(960 + i, 960 + j);
    ///     spot values: (63, 63) file (1,023, 1,023) tile (0, 0) raw 55,243 = 26,921.5; (64, 0) file (1,024, 960) tile
    ///     (1, 0) raw 53,313 = 25,956.5; (0, 64) file (960, 1,024) tile (0, 1) raw 53,825 = 26,212.5; (64, 64) file
    ///     (1,024, 1,024) tile (1, 1) raw 55,297 = 26,948.5. Near miss: a single-tile reader reads local 64..127 past
    ///     its tile's row end (the next row, or another tile's data). Not caught here: a run copied after the next tile
    ///     loads, because a fresh file's four slots hold all four tiles and none is recycled (SetTileCacheSize only
    ///     grows the cache); StraddlingCell_AfterRingWrap_CopiesEachRunBeforeTheNextLoad catches it.
    /// </summary>
    [Fact]
    public void StraddlingCell_ReadsFourTiles()
    {
        using var btd = Open();
        var map = new ushort[128 * 128];
        btd.GetCellHeightMap(map, 3, 3);

        Assert.Equal(55_243, map[63 * 128 + 63]);
        Assert.Equal(53_313, map[0 * 128 + 64]);
        Assert.Equal(53_825, map[64 * 128 + 0]);
        Assert.Equal(55_297, map[64 * 128 + 64]);

        var wrong = new List<string>();
        for (var j = 0; j < 128; j++)
        {
            for (var i = 0; i < 128; i++)
            {
                var expected = SyntheticOddFallout76Btd.RawHeight(960 + i, 960 + j);
                if (map[(j << 7) | i] != expected)
                {
                    wrong.Add($"({i},{j}): {map[(j << 7) | i]} != {expected}");
                }
            }
        }

        Assert.Empty(wrong);
        Assert.Equal(26_948.5f, btd.GetCellHeightSample(3, 3, 64, 64));
    }

    /// <summary>
    ///     The copy-each-run-before-the-next-load rule at the four-slot cache, on the 17 x 17-cell
    ///     <see cref="SyntheticOddFallout76Btd.WideBytes" /> (res 2,176, CellMin -8, D 64; raw H = 13 x + 17 y + 1).
    ///     A fresh file reads cells (-4, -4), (8, -4), (8, 4) and (8, 8) (origins 576, 2,112 and 1,600: tiles (0, 0),
    ///     (2, 0), (2, 1), (2, 2)), so the FIFO ring holds [T00, T20, T21, T22] with its index back at slot 0. Cell
    ///     (-1, -1) starts at 960 and needs T00, T10, T01, T11 in that order: T00 hits slot 0, then T10 misses and takes
    ///     slot 0, reassigned without clearing (notes/s5_review_literals.py walks the ring). Every one of the 16,384
    ///     samples equals H(960 + i, 960 + j); spot values (0, 0) 28,801, (63, 63) 30,691, (64, 0) 29,633, (0, 64)
    ///     29,889, (127, 127) 32,611. Near miss: a reader that loads the window's tiles first and copies afterwards reads
    ///     the T00 run from slot 0 after T10's blocks overwrote it: local (0, 0) reads 42,113 (file (1,984, 960)), and
    ///     all 4,096 samples of the T00 run differ. The 9 x 9 file has only four tiles, so it cannot build this state
    ///     (FO76-BTD-ORIGIN review finding F2).
    /// </summary>
    [Fact]
    public void StraddlingCell_AfterRingWrap_CopiesEachRunBeforeTheNextLoad()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.WideBytes);
        Assert.Equal(SyntheticOddFallout76Btd.WideResolution, btd.SampleResolutionX);
        Assert.Equal(960, btd.CellOriginSampleX(-1));

        var map = new ushort[128 * 128];
        btd.GetCellHeightMap(map, -4, -4);
        btd.GetCellHeightMap(map, 8, -4);
        btd.GetCellHeightMap(map, 8, 4);
        btd.GetCellHeightMap(map, 8, 8);
        Array.Clear(map);
        btd.GetCellHeightMap(map, -1, -1);

        Assert.Equal(28_801, map[0]);
        Assert.Equal(30_691, map[63 * 128 + 63]);
        Assert.Equal(29_633, map[0 * 128 + 64]);
        Assert.Equal(29_889, map[64 * 128 + 0]);
        Assert.Equal(32_611, map[127 * 128 + 127]);

        var wrong = new List<string>();
        for (var j = 0; j < 128; j++)
        {
            for (var i = 0; i < 128; i++)
            {
                var expected = SyntheticOddFallout76Btd.WideRawHeight(960 + i, 960 + j);
                if (map[(j << 7) | i] != expected)
                {
                    wrong.Add($"({i},{j}): {map[(j << 7) | i]} != {expected}");
                }
            }
        }

        Assert.Empty(wrong);
    }

    /// <summary>
    ///     The edge cell (4, 4) starts at 1,088: local 64..127 lies past the file (1,152) on each axis, where every read
    ///     is 0 (the game's reader zero-fills a request there; FO76-CLIPMAP re/REPORT line 28).
    ///     <para>
    ///         Discriminating literals (positions whose tile slot holds a fixture sentinel, so only a zero fill reads
    ///         0; FO76-BTD-ORIGIN d6_edge_owners.txt, d7_edge_literals.txt): height lod 0 local (72, 64) = file
    ///         (1,160, 1,152), owned by level 3 (1,160 = 8 x 145, 1,152 = 128 x 9): raw 0, not 0xBEEF (23,739.5),
    ///         read through the window copy and through GetCellHeightSample(4, 4, 72, 64) = -700 (its own bounds
    ///         check, separate from the window's; FO76-BTD-ORIGIN review finding F2 of the second pass); land texture
    ///         lod 0 local (66, 64) = file (1,154, 1,152), level 1: 0, not 0x7FFF; color lod 2 local (17, 0) =
    ///         level-2 (289, 272), 289 &gt;= 288 and odd so level 2: 0, not 0x7FFF.
    ///     </para>
    ///     <para>
    ///         Sweep, lods 0..4 of height, land texture and color: every in-file position equals the layout rule, every
    ///         past-file position reads 0, and the past-file height positions owned by levels 1..3 (the test's own
    ///         ownership rule) number 3,024 / 3,024 / 720 / 144 / 0 (d6_edge_owners.txt), so the sweep visits every
    ///         sentinel.
    ///     </para>
    ///     <para>
    ///         API pins that a sentinel cannot falsify (level-0 or level-4 owned, never written, so a fresh tile holds 0
    ///         there anyway): lod 0 local (63, 63) raw 62,155 (the last in-file sample (1,151, 1,151)); (64, 0),
    ///         (0, 64), (64, 64), (127, 127) 0; lod 4 local 4..7 0; ground cover (64, 1) 0;
    ///         GetCellHeightSample(4, 4, 128, 0) at file 1,216 = -700.
    ///     </para>
    ///     Near misses: a reader without the zero fill (in the window copy or in GetCellHeightSample) reads 23,739.5
    ///     (0xBEEF) at (72, 64) and 0x7FFF at the
    ///     land-texture and color literals; the old origin 1,024 reads local (0, 0) as raw 55,297 = 26,948.5 instead of
    ///     H(1,088, 1,088) = 58,753.
    /// </summary>
    [Fact]
    public void EdgeCell_ZeroFillsPastTheFile()
    {
        using var btd = Open();
        var heights = new ushort[128 * 128];
        btd.GetCellHeightMap(heights, 4, 4);
        Assert.Equal(58_753, heights[0]); // 54 x 1,088 + 1
        Assert.Equal(0, heights[64 * 128 + 72]); // level 3, sentinel in the tile
        Assert.Equal(62_155, heights[63 * 128 + 63]); // 54 x 1,151 + 1
        Assert.Equal(0, heights[0 * 128 + 64]);
        Assert.Equal(0, heights[64 * 128 + 0]);
        Assert.Equal(0, heights[64 * 128 + 64]);
        Assert.Equal(0, heights[127 * 128 + 127]);

        var landTextures = new ushort[128 * 128];
        btd.GetCellLandTexture(landTextures, 4, 4);
        Assert.Equal(0, landTextures[64 * 128 + 66]); // level 1, sentinel in the tile

        var colors = new ushort[32 * 32];
        btd.GetCellTerrainColor(colors, 4, 4, 2);
        Assert.Equal(0x0231, colors[0]); // level-2 (272, 272): 17 | 17 << 5
        Assert.Equal(0, colors[17]); // level-2 (289, 272), level 2, sentinel in the tile
        Assert.Equal(0, colors[16]); // level-2 (288, 272), the base: never written

        var coarse = new ushort[8 * 8];
        btd.GetCellHeightMap(coarse, 4, 4, 4);
        Assert.Equal(58_753, coarse[0]);
        for (var k = 4; k < 8; k++)
        {
            Assert.Equal(0, coarse[k]); // file 1,088 + 16k >= 1,152
            Assert.Equal(0, coarse[k * 8]);
        }

        var groundCover = new byte[128 * 128];
        btd.GetCellGroundCover(groundCover, 4, 4);
        Assert.Equal(0, groundCover[1 * 128 + 64]);

        Assert.Equal(-700f, btd.GetCellHeightSample(4, 4, 128, 0));
        Assert.Equal(-700f, btd.GetCellHeightSample(4, 4, 72, 64)); // file (1,160, 1,152), level 3: not 23,739.5

        int[] sentinelOwned = [3_024, 3_024, 720, 144, 0];
        var origin = SyntheticOddFallout76Btd.Origin(4);
        var wrong = new List<string>();
        for (var lod = 0; lod <= 4; lod++)
        {
            var n = 128 >> lod;
            var h = new ushort[n * n];
            var t = new ushort[n * n];
            var c = new ushort[n * n];
            btd.GetCellHeightMap(h, 4, 4, lod);
            btd.GetCellLandTexture(t, 4, 4, lod);
            btd.GetCellTerrainColor(c, 4, 4, lod);
            var visited = 0;
            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < n; i++)
                {
                    var k = j * n + i;
                    var x = origin + (i << lod);
                    var y = origin + (j << lod);
                    int expectedHeight;
                    int expectedTexture;
                    if (SyntheticOddFallout76Btd.InFile(x, y))
                    {
                        expectedHeight = SyntheticOddFallout76Btd.RawHeight(x, y);
                        expectedTexture = SyntheticOddFallout76Btd.LandTextureWord(x, y);
                    }
                    else
                    {
                        expectedHeight = 0;
                        expectedTexture = 0;
                        var owner = SyntheticOddFallout76Btd.OwnerLevel(x, y);
                        if (owner is >= 1 and <= 3)
                        {
                            visited++;
                        }
                    }

                    // Color: level-2 position origin / 4 + (i << (lod - 2)), or i >> (2 - lod) below lod 2.
                    var x2 = (origin >> 2) + (lod >= 2 ? i << (lod - 2) : i >> (2 - lod));
                    var y2 = (origin >> 2) + (lod >= 2 ? j << (lod - 2) : j >> (2 - lod));
                    var expectedColor = x2 < SyntheticOddFallout76Btd.ColorResolution &&
                                        y2 < SyntheticOddFallout76Btd.ColorResolution
                        ? SyntheticOddFallout76Btd.Color(x2, y2)
                        : 0;

                    if (h[k] != expectedHeight)
                    {
                        wrong.Add($"height lod {lod} ({i},{j}): {h[k]} != {expectedHeight}");
                    }

                    if (t[k] != expectedTexture)
                    {
                        wrong.Add($"land texture lod {lod} ({i},{j}): {t[k]} != {expectedTexture}");
                    }

                    if (c[k] != expectedColor)
                    {
                        wrong.Add($"color lod {lod} ({i},{j}): {c[k]} != {expectedColor}");
                    }
                }
            }

            Assert.Equal(sentinelOwned[lod], visited);
        }

        Assert.Empty(wrong);
    }

    /// <summary>
    ///     Ground cover of the edge cell (4, 4): its SW quadrant entry (17, 17) is in the 18 x 18 map; SE (18, 17), NW
    ///     (17, 18) and NE (18, 18) lie past it and add no mask bits (BMT's choice until the game's ground-cover and t27
    ///     edge reads are made: FO76-BTD-ORIGIN read owed 1). The mask is SW's 0xC0 on every row (bytes 0 and 1 valid,
    ///     2..7 0xFF). Decoded bytes at file (1,088 + i, 1,088 + j): 17 is odd on both axes, so 0xC1 in file, masked
    ///     0xC0: local (0, 1), (1, 63), (0, 0) 0xC0; (64, 1) is file x 1,152, past the file: 0. Near miss: a past-map
    ///     quadrant read as 8 zero bytes sets all 8 mask bits from row 0's SE scan on, so (0, 1) and (1, 63) read 0xC1
    ///     (4,032 of 16,384 samples differ, d7_edge_literals.txt).
    /// </summary>
    [Fact]
    public void GroundCover_PastTheMapAddsNoMask()
    {
        using var btd = Open();
        var buf = new byte[128 * 128];
        btd.GetCellGroundCover(buf, 4, 4);
        Assert.Equal(0xC0, buf[1 * 128 + 0]);
        Assert.Equal(0xC0, buf[63 * 128 + 1]);
        Assert.Equal(0xC0, buf[0]);
        Assert.Equal(0x00, buf[1 * 128 + 64]);
    }

    /// <summary>
    ///     The near ground's shared east edge: BuildExactHeights(0, 0)[row 0, column 128] is cell (1, 0)'s sample 0 at
    ///     file (704, 576): raw 23 x 704 + 31 x 576 + 1 = 34,049 = 16,324.5. Near miss: the old origin of the next cell
    ///     (640, 512): raw 30,593 = 14,596.5.
    /// </summary>
    [Fact]
    public void SharedEdge_IsTheNextSample()
    {
        using var btd = Open();
        var exact = BtdTerrainInjector.BuildExactHeights(btd, 0, 0);
        Assert.Equal(16_324.5f, exact[0, 128]);
        Assert.Equal(14_852.5f, exact[0, 0]); // file (576, 576): raw 31,105
    }

    /// <summary>
    ///     The one input whose result changes on a D = 0 file: a cell's 129th sample, sampleX = 128 &gt;&gt; lod, which the
    ///     doc comment accepts and no src caller passes. On <see cref="SyntheticFallout76Btd" /> (16 x 16, CellMin -8,
    ///     res 2,048, D = 0) cell -1 is k = 7, the last cell of tile 0: at lod 1, GetCellHeightSample(-1, 0, 64, 0, 1)
    ///     is file (896 + 128, 1,024) = (1,024, 1,024) in tile (1, 1), the same sample as cell (0, 0)'s (0, 0): raw
    ///     (37 x 1,024 + 101 x 1,024) mod 65,536 = 10,240 (the bump is 0 there) = 4,420. Lod 1, because this fixture has
    ///     no level-0 blocks. Near miss: today's in-tile index ((y0 + 0) &lt;&lt; 10) + 896 + 128 = 1,024 runs into
    ///     the next row of the cell's own tile (0, 1): file (0, 1,025), owned by level 0, which a lod-1 load leaves
    ///     unwritten, so -700 (FO76-BTD-ORIGIN review finding F3 of the second pass).
    /// </summary>
    [Fact]
    public void HeightSample_129thSample_IsTheNextCellsFirst()
    {
        using var btd = new BtdFile(SyntheticFallout76Btd.Bytes);
        Assert.Equal(4_420f, btd.GetCellHeightSample(-1, 0, 64, 0, 1));
        Assert.Equal(4_420f, btd.GetCellHeightSample(0, 0, 0, 0, 1));
    }

    /// <summary>
    ///     The file's own per-cell (min, max) table (written from the game's window) holds every in-file sample of every
    ///     cell's 129 x 129 near-ground grid, and the min and max are attained. A position (i, j) of cell (cx, cy) is
    ///     file (576 + 128 cx + i, 576 + 128 cy + j); positions at file 1,152 or beyond are skipped (the table covers
    ///     in-file samples only, as on Appalachia's border cells). Pins: (0, 0) (14,852.5, 18,308.5) = H(576, 576),
    ///     H(704, 704); (4, 4) (28,676.5, 30,377.5) = H(1,088, 1,088), H(1,151, 1,151). Near misses (the field rises
    ///     with x and y): the old origin reads below the stored min in all 81 cells; a shift on x only or y only does
    ///     too.
    /// </summary>
    [Fact]
    public void StoredRange_HoldsEveryInFileSample()
    {
        using var btd = Open();
        Assert.Equal((14_852.5f, 18_308.5f), btd.GetCellHeightRange(0, 0));
        Assert.Equal((28_676.5f, 30_377.5f), btd.GetCellHeightRange(4, 4));

        var wrong = new List<string>();
        for (var cy = SyntheticOddFallout76Btd.CellMin; cy <= SyntheticOddFallout76Btd.CellMax; cy++)
        {
            for (var cx = SyntheticOddFallout76Btd.CellMin; cx <= SyntheticOddFallout76Btd.CellMax; cx++)
            {
                var (min, max) = btd.GetCellHeightRange(cx, cy);
                var exact = BtdTerrainInjector.BuildExactHeights(btd, cx, cy);
                var seenMin = float.MaxValue;
                var seenMax = float.MinValue;
                var outside = 0;
                for (var j = 0; j <= 128; j++)
                {
                    for (var i = 0; i <= 128; i++)
                    {
                        if (SyntheticOddFallout76Btd.Origin(cx) + i >= Res ||
                            SyntheticOddFallout76Btd.Origin(cy) + j >= Res)
                        {
                            continue;
                        }

                        var v = exact[j, i];
                        if (v < min || v > max)
                        {
                            outside++;
                        }

                        seenMin = Math.Min(seenMin, v);
                        seenMax = Math.Max(seenMax, v);
                    }
                }

                if (outside != 0 || seenMin != min || seenMax != max)
                {
                    wrong.Add($"cell ({cx},{cy}): {outside} outside ({min}, {max}); seen ({seenMin}, {seenMax})");
                }
            }
        }

        Assert.Empty(wrong);
    }

    /// <summary>
    ///     Cell (0, 0) land texture, decoded: [129] = local (1, 1) = file (577, 577), QX = QY = 9: 1 | 1 &lt;&lt; 3 | 1
    ///     &lt;&lt; 6 | 1 &lt;&lt; 9 = 0x0249 (stored 0x1248); [64 x 128 + 64] = file (640, 640), QX = QY = 10: 2 | 2
    ///     &lt;&lt; 3 | 1 &lt;&lt; 6 | 1 &lt;&lt; 9 = 0x0252. Near miss: the old origin (513, 513), QX = QY = 8: 0x0240.
    /// </summary>
    [Fact]
    public void LandTexture_AtTheGameOrigin()
    {
        using var btd = Open();
        var buf = new ushort[128 * 128];
        btd.GetCellLandTexture(buf, 0, 0);
        Assert.Equal(0x0249, buf[129]);
        Assert.Equal(0x0252, buf[64 * 128 + 64]);
    }

    /// <summary>
    ///     Cell (0, 0) ground cover: quadrant entries (9, 9) and (10, 9) give the mask 0xC0. [129] = file (577, 577),
    ///     577 &gt;&gt; 6 = 9 odd on both axes: 0xC1 &amp; 0xC0 = 0xC0; [192] = local (64, 1) = file (640, 577), x 10
    ///     even, y 9 odd: 0x41 &amp; 0xC0 = 0x40. Near miss: the old origin (513, 513) and (576, 513): 0x00 and 0x80.
    /// </summary>
    [Fact]
    public void GroundCover_AtTheGameOrigin()
    {
        using var btd = Open();
        var buf = new byte[128 * 128];
        btd.GetCellGroundCover(buf, 0, 0);
        Assert.Equal(0xC0, buf[129]);
        Assert.Equal(0x40, buf[192]);
    }

    /// <summary>
    ///     Cell (0, 0) color at lod 2: level-2 origin 576 / 4 = 144. [0] = (144, 144): 9 | 9 &lt;&lt; 5 = 0x0129; [16] =
    ///     (160, 144): 10 | 9 &lt;&lt; 5 = 0x012A. Near miss: the old level-2 origin 128: 8 | 8 &lt;&lt; 5 = 0x0108.
    /// </summary>
    [Fact]
    public void TerrainColor_AtTheGameOrigin()
    {
        using var btd = Open();
        var buf = new ushort[32 * 32];
        btd.GetCellTerrainColor(buf, 0, 0, 2);
        Assert.Equal(0x0129, buf[0]);
        Assert.Equal(0x012A, buf[16]);
    }

    /// <summary>
    ///     Cell (0, 0) takes quadrant entries (576 &gt;&gt; 6 + 0/1): SW (9, 9), SE (10, 9), NW (9, 10), NE (10, 10).
    ///     Each 16 bytes: the base 19 (0x13) at t, slot 0 = QX at t + 1, slot 1 = QY at t + 2, slots 2..4 and t + 6,
    ///     t + 7 0xFF, then ground cover slot 7 - i from map byte i: t + 14 = QY, t + 15 = QX, the rest 0xFF. Near
    ///     miss: a quadrant index without the half-cell term, 2 (c - CellMin), takes SW (8, 8).
    /// </summary>
    [Fact]
    public void TextureSet_TakesTheCellsQuadrants()
    {
        using var btd = Open();
        var buf = new byte[64];
        Array.Fill(buf, (byte)0xFF);
        btd.GetCellTextureSet(buf, 0, 0);
        var expected = Convert.FromHexString(
            "130909ffffffffffffffffffffff0909" + // SW (9, 9)
            "130a09ffffffffffffffffffffff090a" + // SE (10, 9)
            "13090affffffffffffffffffffff0a09" + // NW (9, 10)
            "130a0affffffffffffffffffffff0a0a"); // NE (10, 10)
        Assert.Equal(expected, buf);
    }

    /// <summary>
    ///     Cell (4, 4): SW (17, 17) is in the 18 x 18 map; SE (18, 17), NW (17, 18) and NE (18, 18) lie past it and have
    ///     no entry: all 16 bytes 0xFF, the base byte included (BMT's choice until the game's ground-cover and t27 edge
    ///     reads are made: FO76-BTD-ORIGIN read owed 1). The buffer is prefilled with 0x00, so the method must write
    ///     every byte itself. Near misses: the old origin takes SW (16, 16) and SE (17, 16), real entries; a past-map
    ///     entry read as 8 zero bytes gives ground-cover bytes 0x00 (slot index 0, a real form); a method that leaves
    ///     the base byte of a past-map quadrant untouched leaves 0x00 at bytes 16, 32 and 48.
    /// </summary>
    [Fact]
    public void TextureSet_PastTheMapIsEmpty()
    {
        using var btd = Open();
        var buf = new byte[64];
        btd.GetCellTextureSet(buf, 4, 4);
        var expected = Convert.FromHexString(
            "131111ffffffffffffffffffffff1111" + // SW (17, 17)
            "ffffffffffffffffffffffffffffffff" + // SE (18, 17): no entry
            "ffffffffffffffffffffffffffffffff" + // NW (17, 18): no entry
            "ffffffffffffffffffffffffffffffff"); // NE (18, 18): no entry
        Assert.Equal(expected, buf);
    }

    /// <summary>
    ///     A Fallout 76 header (non-zero cell bounds -4..4) with a resolution of 1,100 on x (1,100 &amp; 127 = 76) and
    ///     1,152 on y is refused: res/2 is then not a multiple of 64, so the cells cannot be placed exactly (BMT's
    ///     refusal, not a game rule). Laid out as TerrainLodSelectionTests.HeaderOnlyBtd. Near miss: a reader without
    ///     the check opens it.
    /// </summary>
    [Fact]
    public void Fallout76_RefusesAResolutionNotAMultipleOf128()
    {
        const int cells = 9 * 9;
        var bytes = new byte[44 + cells * 8 + cells * 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -700f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 1_100);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 1_152);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), -4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), -4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), 4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), 4);

        Assert.Throws<InvalidDataException>(() => new BtdFile(bytes));
    }

    /// <summary>
    ///     A NON-SQUARE Fallout 76 grid, header only (FO76-BTD-ORIGIN review finding F5; every other fixture and both
    ///     retail files are square): res 1,152 x 1,408, cells x -4..4 and y -5..5 (9 x 11), one land texture (FormID
    ///     at 0x2C), per-cell (min, max) at 0x30, an 18 x 22 land-texture map at 0x348 whose every byte is 1 (index
    ///     1 - 1 = 0), ground-cover count 0 at 0xFA8; 4,012 bytes, nothing past (notes/s5_review_literals.py).
    ///     <list type="bullet">
    ///         <item>
    ///             Origins: X(0) = 576, X(4) = 1,088, Y(0) = 704, Y(-5) = 64, Y(5) = 1,344. Near miss: a reader that
    ///             takes the X resolution for Y gives Y(0) = 576 and Y(5) = 1,216; the old rule gives Y(5) = 1,280.
    ///         </item>
    ///         <item>
    ///             GetCellHeightSample(4, 0, 64, 0) is file (1,152, 704): x is at the X limit 1,152, so it reads 0
    ///             (-700) without loading a tile. Near miss: a reader with the X and Y limits swapped (X limit 1,408)
    ///             loads a tile from this header-only file and throws.
    ///         </item>
    ///         <item>
    ///             Texture set of cell (0, 5): quadrant entries x 9, 10 and y 21, 22 (1,344 &gt;&gt; 6 = 21) of the 18 x
    ///             22 map: SW (9, 21) and SE (10, 21) are in it (bytes 0..5 0x00, 6..15 0xFF), NW (9, 22) and NE (10,
    ///             22) past it (all 0xFF). The buffer is prefilled with 0x00. Near misses: a quadrant y bounded by
    ///             2 NCellsX (18) puts all four past the map; the X resolution for Y (entries y 19, 20) puts all four in.
    ///         </item>
    ///     </list>
    /// </summary>
    [Fact]
    public void Fallout76_NonSquareGrid_PlacesEachAxisByItsOwnResolution()
    {
        const int cells = 9 * 11;
        var bytes = new byte[44 + 4 + cells * 8 + cells * 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -700f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 1_152);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 1_408);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), -4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), -5);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), 4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x2C), 0x000A_0001u);
        bytes.AsSpan(0x348, cells * 32).Fill(1);
        Assert.Equal(0xFA8 + 4, bytes.Length);

        using var btd = new BtdFile(bytes);
        Assert.Equal(9, btd.NCellsX);
        Assert.Equal(11, btd.NCellsY);
        Assert.Equal(1_408, btd.SampleResolutionY);
        Assert.Equal(576, btd.CellOriginSampleX(0));
        Assert.Equal(1_088, btd.CellOriginSampleX(4));
        Assert.Equal(704, btd.CellOriginSampleY(0));
        Assert.Equal(64, btd.CellOriginSampleY(-5));
        Assert.Equal(1_344, btd.CellOriginSampleY(5));

        Assert.Equal(-700f, btd.GetCellHeightSample(4, 0, 64, 0));

        var buf = new byte[64];
        btd.GetCellTextureSet(buf, 0, 5);
        var expected = Convert.FromHexString(
            "000000000000ffffffffffffffffffff" + // SW (9, 21)
            "000000000000ffffffffffffffffffff" + // SE (10, 21)
            "ffffffffffffffffffffffffffffffff" + // NW (9, 22): no entry
            "ffffffffffffffffffffffffffffffff"); // NE (10, 22): no entry
        Assert.Equal(expected, buf);
    }

    /// <summary>
    ///     Starfield keeps today's origin 128 (c - CellMin) (its game was not read; its files' tables fit this rule,
    ///     FO76-BTD-ORIGIN survey 5), on an odd grid like akilacity: a header-only Starfield file (four zero cell
    ///     bounds), res 1,152 x 1,152, land-texture count 0 at 0x28 (the constructor reads nothing past 0x2C for
    ///     Starfield).
    ///     CellMin = -(1,152 &gt;&gt; 8) = -4, 9 cells; cell 0 at (0 + 4) x 128 = 512, cell -4 at 0, cell 4 at 1,024.
    ///     Near miss: the Fallout 76 rule leaking into Starfield gives 576, 64, 1,088.
    /// </summary>
    [Fact]
    public void Starfield_KeepsTodaysOrigin()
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
        Assert.Equal(-4, btd.CellMinX);
        Assert.Equal(9, btd.NCellsX);
        Assert.Equal(512, btd.CellOriginSampleX(0));
        Assert.Equal(0, btd.CellOriginSampleY(-4));
        Assert.Equal(1_024, btd.CellOriginSampleX(4));
    }

    /// <summary>
    ///     A 44-byte Starfield header can admit a 2^31-sample axis with one cell on the other axis:
    ///     the grid contains 16,777,216 cells, below the constructor's grid-product limit. Starfield has no
    ///     vertex-color payload, so its first in-file cell must use the reader's white fallback. Computing
    ///     the quarter-resolution limit with an int addition overflows and incorrectly fills this cell with zero.
    ///     Both axis orders exercise the public decoder without allocating the declared terrain payload.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Starfield_ColorLimitDoesNotOverflowForAnAdmittedLargeAxis(bool largeXAxis)
    {
        var bytes = new byte[44];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), largeXAxis ? 0x8000_0000u : 128u);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), largeXAxis ? 128u : 0x8000_0000u);

        using var btd = new BtdFile(bytes);
        Assert.True(btd.IsStarfield);
        Assert.Equal(16_777_216L, (long)btd.NCellsX * btd.NCellsY);
        var colors = new ushort[32 * 32];

        btd.GetCellTerrainColor(colors, btd.CellMinX, btd.CellMinY, 2);

        Assert.All(colors, color => Assert.Equal(ushort.MaxValue, color));
    }

    private static BtdFile Open()
    {
        return new BtdFile(SyntheticOddFallout76Btd.Bytes);
    }
}
