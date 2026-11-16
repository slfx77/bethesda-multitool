using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     Fallout 76's five terrain grids on the installed <c>Data\Terrain\Appalachia.btd</c> and the <c>.lod</c> of
///     <c>SeventySix - Meshes.ba2</c> (FO76-CLIPMAP-DRAW design r2 9.1, and 9.2 for K2's level bands and texture sets;
///     Bucket B). Every literal names its source: the
///     design's 5.5 tables and 5.8 table (round one's <c>d1_clipmap_vectors.txt</c>, the round-two survey's
///     <c>s2_edge_numbers.txt</c> and <c>e2_circle_and_ends.txt</c>), round one's survey <c>s1_clipmap_numbers.txt</c>
///     (section C, the full refills), the FO76-CLIPMAP verifier's <c>v_bytes.txt</c> (the named samples) and the
///     FO76-EDGE-READS verifier's <c>v8_btd.txt</c> (the header). The data folder is FALLOUT76_DATA_DIR, else the
///     Steam install; a missing file skips.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class TerrainClipmapRetailTests
{
    private const string World = "Appalachia";

    private const int Resolution = 25_728;

    // Design r2 5.5, camera at the center of cell (0, 0): centers, sample rect starts and texel origins, levels 0 to 4.
    private static readonly int[] CellZeroCentersX = [4, 8, 0, -16, 16];

    private static readonly int[] CellZeroCentersY = [4, 0, 8, -8, 24];

    private static readonly int[] CellZeroSampleStartX = [12416, 11968, 10816, 8512, 4928];

    private static readonly int[] CellZeroSampleStartY = [12416, 11840, 10944, 8640, 5056];

    private static readonly int[] CellZeroTexelX = [12416, 5984, 2704, 1064, 308];

    private static readonly int[] CellZeroTexelY = [12416, 5920, 2736, 1080, 316];

    // Design r2 5.5's drawn edges at cell (0, 0) (level 4: s2 line 6, "+x 260,096 -x 256,000 +y 264,192 -y 251,904").
    private static readonly double[] CellZeroPlusX = [16384, 34816, 63488, 120832, 260096];

    private static readonly double[] CellZeroMinusX = [16384, 30720, 67584, 141312, 256000];

    private static readonly double[] CellZeroPlusY = [16384, 30720, 67584, 124928, 264192];

    private static readonly double[] CellZeroMinusY = [16384, 34816, 63488, 137216, 251904];

    // Design r2 5.5, camera at the center of cell (-30, 20).
    private static readonly int[] WestCentersX = [-236, -232, -224, -208, -240];

    private static readonly int[] WestCentersY = [164, 160, 168, 184, 280];

    private static readonly int[] WestSampleStartX = [8576, 8128, 7232, 5440, 832];

    private static readonly int[] WestSampleStartY = [14976, 14400, 13504, 11712, 9152];

    private static readonly int[] WestTexelX = [8576, 4064, 1808, 680, 52];

    private static readonly int[] WestTexelY = [14976, 7200, 3376, 1464, 572];

    // Design r2 5.5's drawn edges at cell (-30, 20) (level 4: s2 line 15, "+x 251,904 -x 264,192 +y 313,344 -y
    // 202,752").
    private static readonly double[] WestPlusX = [16384, 34816, 71680, 145408, 251904];

    private static readonly double[] WestMinusX = [16384, 30720, 59392, 116736, 264192];

    private static readonly double[] WestPlusY = [16384, 30720, 67584, 141312, 313344];

    private static readonly double[] WestMinusY = [16384, 34816, 63488, 120832, 202752];

    // s1_clipmap_numbers.txt section C, "blocks" per level ("L0 ... blocks 166", "L1 ... blocks 115", "L2 ... blocks
    // 212", "L3 ... blocks 162", "L4 ... blocks 0"; (95,95) 149 / 85 / 104 / 72 / 0; (100,100) 49 / 38 / 68 / 50 / 0).
    private static readonly int[] FullFillCentral = [166, 115, 212, 162, 0];

    private static readonly int[] FullFillNearEdge = [149, 85, 104, 72, 0];

    private static readonly int[] FullFillAtEdge = [49, 38, 68, 50, 0];

    // The height and land-texture rows of s1_clipmap_numbers.txt section C at (0, 0) and (-30, 20): 4 + 9 + 25 + 64,
    // 9 + 25 + 81, 25 + 81, 81, none (the reader's BlocksRead counts these only: staging log, slice S1).
    private static readonly int[] HeightBlocksPerLevel = [102, 115, 106, 81, 0];

    // Design r2 5.8's table (EDGE, emulated; s2 equal): wholly past the file, levels 0 to 4.
    private static readonly int[] WhollyPastNearEdge = [0, 1396, 2148, 2010, 2203];

    private static readonly int[] WhollyPastAtEdge = [3072, 2308, 2304, 2414, 2063];

    // Design r2 5.8's reaches past the file, in cells: east and north at (95, 95) and (100, 100).
    private static readonly double[] EastNearEdge = [-1.0, 2.5, 11.5, 25.5, 59.5];

    private static readonly double[] NorthNearEdge = [-1.0, 3.5, 12.5, 26.5, 60.5];

    private static readonly double[] EastAtEdge = [4.0, 8.5, 15.5, 33.5, 59.5];

    private static readonly double[] NorthAtEdge = [4.0, 7.5, 16.5, 34.5, 60.5];

    /// <summary>
    ///     The archive's <c>.lod</c> is (-190, -221, 512, 4, 32) and lives in <c>SeventySix - Meshes.ba2</c>; the
    ///     header holds res 25,728 on both axes, minH -700 and maxH 38,209.996 (EDGE <c>v8_btd.txt</c>; float32
    ///     38,209.99609375). Near misses: another archive's grid; the fifth field read as the fourth (4).
    /// </summary>
    [Fact]
    public void LodAndHeader_AreAppalachias()
    {
        var data = DataFolder();
        var archives = BsaDiscovery.DiscoverInDirectory(data).MeshesBsaPaths;
        using var index = ObjectLodArchiveIndex.Open(archives, World, out var absence,
            TestContext.Current.CancellationToken);
        Assert.True(index is not null, absence);
        Assert.Equal(new ObjectLodSettings(-190, -221, 512, 4, 32), index.Settings);
        Assert.Equal("SeventySix - Meshes.ba2", Path.GetFileName(index.SettingsArchivePath), ignoreCase: true);

        using var btd = new BtdFile(BtdPath(data));
        Assert.False(btd.IsStarfield);
        Assert.Equal(Resolution, btd.SampleResolutionX);
        Assert.Equal(Resolution, btd.SampleResolutionY);
        Assert.Equal(-700f, btd.MinHeight);
        Assert.Equal(38_209.99609375f, btd.MaxHeight);
    }

    /// <summary>
    ///     Both 5.5 tables from the real file's grid and resolution: centers, sample rect starts, texel origins and
    ///     drawn edges on four sides (level 4 without its column and row 63), and 16,257 patches. Near misses: the
    ///     floor snap (level 1 center (-8, 0) at (0, 0)); the old cell origin (level 0's texel 12,352); level 4's
    ///     column 63 drawn (+x 268,288; 16,384 patches).
    /// </summary>
    [Fact]
    public void Grids_MatchTheDesignTablesOnTheRealFile()
    {
        var layout = RealLayout(out _);
        AssertTable(TerrainClipmapFrame.AtCellCenter(layout, 0, 0), CellZeroCentersX, CellZeroCentersY,
            CellZeroSampleStartX, CellZeroSampleStartY, CellZeroTexelX, CellZeroTexelY, CellZeroPlusX, CellZeroMinusX,
            CellZeroPlusY, CellZeroMinusY);
        AssertTable(TerrainClipmapFrame.AtCellCenter(layout, -30, 20), WestCentersX, WestCentersY, WestSampleStartX,
            WestSampleStartY, WestTexelX, WestTexelY, WestPlusX, WestMinusX, WestPlusY, WestMinusY);
    }

    /// <summary>
    ///     The verifier's named samples (FO76-CLIPMAP <c>v_bytes.txt</c>, VERDICT row 5) read through
    ///     <see cref="BtdFile.ReadLevelWindow" /> over each grid's whole window at the camera's cell: cell (0, 0)
    ///     file (12,865, 12,865) raw 34,278 (19,651.82, level-0 block (100, 100) slot 6,273), (12,872, 12,872) in
    ///     grid 3 raw 34,499 (19,783.04), (12,864, 12,864) the base 34,257; cell (-30, 20) (9,025, 15,425) raw 18,321
    ///     (10,177.70), (9,032, 15,432) in grid 3 raw 18,502 (10,285.16), (9,024, 15,424) the base 18,308. No block
    ///     fails; the height blocks read are 102 / 115 / 106 / 81 / 0 = 404 at both cameras, the height and land
    ///     texture rows of s1_clipmap_numbers.txt section C (4 + 9 + 25 + 64; 9 + 25 + 81; 25 + 81; 81), which is 655
    ///     less the 64 ground-cover and 187 color blocks the reader does not read. Near misses: the old cell origin
    ///     (other samples); a block read as raw deflate; level 3's block taken for grid 0's sample.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 12_865, 12_865, 34_278, 12_872, 12_872, 34_499, 12_864, 12_864, 34_257)]
    [InlineData(-30, 20, 9_025, 15_425, 18_321, 9_032, 15_432, 18_502, 9_024, 15_424, 18_308)]
    public void ReadLevelWindow_GivesTheVerifiersNamedHeights(int cellX, int cellY, int level0X, int level0Y,
        int level0Raw, int level3X, int level3Y, int level3Raw, int baseX, int baseY, int baseRaw)
    {
        var layout = RealLayout(out var path);
        var frame = TerrainClipmapFrame.AtCellCenter(layout, cellX, cellY);
        using var btd = new BtdFile(path);
        var heights = new ushort[TerrainClipmapLayout.WindowTexels * TerrainClipmapLayout.WindowTexels];
        var blocks = new int[TerrainClipmapLayout.LevelCount];
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            var read = ReadWindow(btd, frame, level, heights);
            Assert.Equal(0, read.FailedBlockCount);
            Assert.Null(read.FirstFailureMessage);
            blocks[level] = read.BlocksRead;
            if (level == 0)
            {
                Assert.Equal(level0Raw, Sample(frame, heights, 0, level0X, level0Y));
                Assert.Equal(baseRaw, Sample(frame, heights, 0, baseX, baseY));
            }
            else if (level == 3)
            {
                Assert.Equal(level3Raw, Sample(frame, heights, 3, level3X, level3Y));
            }
        }

        Assert.Equal(HeightBlocksPerLevel, blocks);
        Assert.Equal(404, blocks.Sum());
        var named = cellX == 0 ? (19_651.82, 19_783.04) : (10_177.70, 10_285.16);
        Assert.InRange(Height(btd, level0Raw), named.Item1 - 0.01, named.Item1 + 0.01);
        Assert.InRange(Height(btd, level3Raw), named.Item2 - 0.01, named.Item2 + 0.01);
    }

    /// <summary>
    ///     The command's own reader (<c>world lod --terrain</c>, <see cref="WorldLodCommand.TerrainGrids" />) on the
    ///     real file: the blocks a full fill reads per grid and in all (s1_clipmap_numbers.txt section C: 655 at
    ///     (0, 0) and (-30, 20), 410 at (95, 95), 205 at (100, 100)), no failed block, 16,257 patches, and at the edge
    ///     the 5.8 table's wholly-past counts and east and north reaches. Near misses: the height blocks alone (404 at
    ///     (0, 0)); level 4's window instead of its drawn rectangle (east 61.5 at level 4); the file taken as cells
    ///     -100 to 100 (reaches half a cell off).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 655)]
    [InlineData(-30, 20, 655)]
    [InlineData(95, 95, 410)]
    [InlineData(100, 100, 205)]
    public void CommandGrids_ReadTheSurveyedFullFill(int cellX, int cellY, int fullFill)
    {
        var data = DataFolder();
        var grids = WorldLodCommand.TerrainGrids.Read(BtdPath(data), new ObjectLodSettings(-190, -221, 512, 4, 32),
            cellX, cellY, TestContext.Current.CancellationToken);
        Assert.Equal(fullFill, grids.FullFillBlocks);
        Assert.Equal(0, grids.FailedBlocks);
        Assert.Equal(16_257, grids.Frame.TotalPatchesDrawn());
        var perLevel = grids.Levels.Select(grid => grid.Fill.Total).ToArray();
        var reads = grids.Levels.Select(grid => grid.Read.BlocksRead).ToArray();
        Assert.Equal(grids.Levels.Select(grid => grid.Fill.HeightBlocks).ToArray(), reads);
        var whollyPast = grids.Levels.Select(grid => grid.Census.WhollyPast).ToArray();
        var east = grids.Levels.Select(grid => grids.Frame.ReachPastFileCells(grid.Level).PlusX).ToArray();
        var north = grids.Levels.Select(grid => grids.Frame.ReachPastFileCells(grid.Level).PlusY).ToArray();
        if (cellX == 95)
        {
            Assert.Equal(FullFillNearEdge, perLevel);
            Assert.Equal(WhollyPastNearEdge, whollyPast);
            Assert.Equal(EastNearEdge, east);
            Assert.Equal(NorthNearEdge, north);
        }
        else if (cellX == 100)
        {
            Assert.Equal(FullFillAtEdge, perLevel);
            Assert.Equal(WhollyPastAtEdge, whollyPast);
            Assert.Equal(EastAtEdge, east);
            Assert.Equal(NorthAtEdge, north);
        }
        else
        {
            Assert.Equal(FullFillCentral, perLevel);
        }
    }

    /// <summary>
    ///     K2 (design r2 9.2, Bucket B): the textures' first strip for a camera at the center of cell (0, 0), the first
    ///     16 rows of each grid's window (the band the level's fill starts with), read as the renderer reads it
    ///     (<see cref="TerrainClipmapLevelData.ReadBand" />) holds exactly the heights and stored land-texture words
    ///     <see cref="BtdFile.ReadLevelWindow" /> returns for that rectangle, with no failed block; and the normal of
    ///     the strip's middle texel (512, 8) is the one this test computes from the reader's own 3 x 3 texels around it
    ///     (central differences, minH + raw (maxH - minH) / 65,535, a texel 32 x 2^L units, SNORM8 half away from
    ///     zero). Near misses: the margin left in the band (a shift by one texel); the normal from level 0's spacing at
    ///     every level.
    /// </summary>
    [Fact]
    public void LevelBands_FirstStripAtCellZeroEqualsTheReader()
    {
        var layout = RealLayout(out var path);
        var frame = TerrainClipmapFrame.AtCellCenter(layout, 0, 0);
        using var btd = new BtdFile(path);
        var band = new TerrainClipmapBandData();
        var heights = new ushort[TerrainClipmapLayout.WindowTexels * 16];
        var words = new ushort[TerrainClipmapLayout.WindowTexels * 16];
        var around = new ushort[9];
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            var x0 = frame.TexelOrigin(level, TerrainClipmapAxis.X);
            var y0 = frame.TexelOrigin(level, TerrainClipmapAxis.Y);
            Assert.Equal(CellZeroTexelX[level], x0);
            new TerrainClipmapLevelData(level, TerrainClipmapLayout.WindowTexels, x0, y0)
                .ReadBand(btd, x0, y0, TerrainClipmapLayout.WindowTexels, 16, band);
            Assert.Equal(0, band.Read.FailedBlockCount);
            var read = btd.ReadLevelWindow(level, x0, y0, TerrainClipmapLayout.WindowTexels, 16, heights, words);
            Assert.Equal(0, read.FailedBlockCount);
            Assert.Equal(heights, band.Heights.AsSpan(0, band.TexelCount).ToArray());
            Assert.Equal(words, band.LandTextureWords.AsSpan(0, band.TexelCount).ToArray());

            btd.ReadLevelWindow(level, x0 + 511, y0 + 7, 3, 3, around, null);
            var unitsPerRaw = ((double)btd.MaxHeight - btd.MinHeight) / 65_535.0;
            var twoSpacings = 2.0 * (32 << level);
            var dzdx = (around[5] - around[3]) * unitsPerRaw / twoSpacings;
            var dzdy = (around[7] - around[1]) * unitsPerRaw / twoSpacings;
            var length = Math.Sqrt((dzdx * dzdx) + (dzdy * dzdy) + 1.0);
            var k = ((8 * TerrainClipmapLayout.WindowTexels) + 512) * 2;
            Assert.Equal(Snorm(-dzdx / length), (sbyte)band.Normals[k]);
            Assert.Equal(Snorm(-dzdy / length), (sbyte)band.Normals[k + 1]);
        }
    }

    /// <summary>
    ///     K2 (design r2 9.2, Bucket B): the texture-set table holds the file's 43 land textures (first FormID 0x11987,
    ///     last 0x11983: pins.txt's header) and the default slot after
    ///     them; the map is 402 x 402 quadrants (2 x 201 cells); world 0 is quadrant 201; the table fits a texture 8
    ///     wide (at most 16,384 sets, D3D12's largest side). Recounted from the file, never pinned in place: every
    ///     quadrant of the map holds the entries this test converts from <see cref="BtdFile.GetCellTextureSet" /> of
    ///     the cell that covers it (cells -101 to 100: quadrant 0 is cell -101's east half), with its own rule (0xFF or
    ///     a FormID of 0 is no texture; a base with none is the default slot 43). Near misses: the map built from cells
    ///     -100 to 100 only (quadrant 0 without a set); the old cell origin (world 0 in quadrant 200).
    /// </summary>
    [Fact]
    public void TextureSets_HoldTheFilesLandTexturesAndEveryQuadrantsEntry()
    {
        var path = BtdPath(DataFolder());
        using var btd = new BtdFile(path);
        var sets = TerrainClipmapTextureSets.Build(btd);
        Assert.Equal(43, sets.LandTextureFormIds.Count);
        Assert.Equal(0x11987u, sets.LandTextureFormIds[0]);
        Assert.Equal(0x11983u, sets.LandTextureFormIds[42]);
        Assert.Equal(43, sets.DefaultTextureSlot);
        Assert.Equal(402, sets.QuadrantsX);
        Assert.Equal(402, sets.QuadrantsY);
        Assert.InRange(sets.SetCount, 1, 16_384);
        Assert.Equal(201, TerrainClipmapTextureSets.QuadrantOfWorld(0, btd.SampleResolutionX));

        var cellSet = new byte[64];
        var expected = new int[TerrainClipmapTextureSets.EntriesPerSet];
        var checkedQuadrants = 0;
        for (var cellY = -101; cellY <= 100; cellY++)
        {
            for (var cellX = -101; cellX <= 100; cellX++)
            {
                Array.Fill(cellSet, (byte)0xFF);
                btd.GetCellTextureSet(cellSet, cellX, cellY);
                for (var quadrant = 0; quadrant < 4; quadrant++)
                {
                    var qx = 201 + (2 * cellX) + (quadrant & 1);
                    var qy = 201 + (2 * cellY) + (quadrant >> 1);
                    if (qx is < 0 or >= 402 || qy is < 0 or >= 402)
                    {
                        continue;
                    }

                    for (var entry = 0; entry < expected.Length; entry++)
                    {
                        var index = cellSet[(quadrant * 16) + entry];
                        var hasTexture = entry <= 5 && index != 0xFF && btd.GetLandTexture(index) != 0;
                        if (hasTexture)
                        {
                            expected[entry] = index;
                        }
                        else if (entry == 0)
                        {
                            expected[entry] = 43;
                        }
                        else
                        {
                            expected[entry] = TerrainClipmapTextureSets.NoTexture;
                        }
                    }

                    var set = sets.SetAt(qx, qy);
                    Assert.NotEqual(TerrainClipmapTextureSets.NoSet, set);
                    Assert.Equal(expected, sets.Set(set).ToArray());
                    checkedQuadrants++;
                }
            }
        }

        Assert.Equal(402 * 402, checkedQuadrants);
    }

    /// <summary>
    ///     K2 (design r2 9.2, Bucket B): with the camera at the center of cell (100, 100), level 0's window starts at
    ///     texel 25,216 on both axes and its center is file sample 25,728 = res (K1's frame: 804 x 16 + 12,864), so its
    ///     east and north halves lie past the file and read 0 (the game zero-fills a request there, EDGE row 3). The
    ///     window's first strip: 512 in-file texels a row, some of them nonzero (the control), and 512 zeros a row,
    ///     words too; the strip from row 528 (file row 25,744): every height, word and normal 0. Near misses: a strip
    ///     past the file refused or left unread (the design's R2 rule: zero-filled); the reader's sentinel or the last
    ///     in-file sample repeated past the edge.
    /// </summary>
    [Fact]
    public void LevelBands_PastTheFileAtCell100_ReadZero()
    {
        var layout = RealLayout(out var path);
        var frame = TerrainClipmapFrame.AtCellCenter(layout, 100, 100);
        var x0 = frame.TexelOrigin(0, TerrainClipmapAxis.X);
        var y0 = frame.TexelOrigin(0, TerrainClipmapAxis.Y);
        Assert.Equal(25_216, x0);
        Assert.Equal(25_216, y0);
        using var btd = new BtdFile(path);
        var band = new TerrainClipmapBandData();
        var level0 = new TerrainClipmapLevelData(0, TerrainClipmapLayout.WindowTexels, x0, y0);
        level0.ReadBand(btd, x0, y0, TerrainClipmapLayout.WindowTexels, 16, band);
        Assert.Equal(0, band.Read.FailedBlockCount);
        var nonzeroInside = 0;
        for (var j = 0; j < 16; j++)
        {
            for (var i = 0; i < TerrainClipmapLayout.WindowTexels; i++)
            {
                var element = (j * TerrainClipmapLayout.WindowTexels) + i;
                if (x0 + i >= Resolution)
                {
                    Assert.Equal(0, band.Heights[element]);
                    Assert.Equal(0, band.LandTextureWords[element]);
                }
                else if (band.Heights[element] != 0)
                {
                    nonzeroInside++;
                }
            }
        }

        Assert.True(nonzeroInside > 0, "the in-file half of the strip reads only zeros");

        level0.ReadBand(btd, x0, y0 + 528, TerrainClipmapLayout.WindowTexels, 16, band);
        Assert.All(band.Heights.AsSpan(0, band.TexelCount).ToArray(), raw => Assert.Equal(0, raw));
        Assert.All(band.LandTextureWords.AsSpan(0, band.TexelCount).ToArray(), word => Assert.Equal(0, word));
        Assert.All(band.Normals.AsSpan(0, band.TexelCount * 2).ToArray(), value => Assert.Equal(0, value));
    }

    /// <summary>The test's own SNORM8 rule: round(v x 127) half away from zero, clamped to -127..127.</summary>
    private static sbyte Snorm(double value)
    {
        return (sbyte)Math.Clamp(Math.Round(value * 127.0, MidpointRounding.AwayFromZero), -127.0, 127.0);
    }

    private static void AssertTable(TerrainClipmapFrame frame, int[] centersX, int[] centersY, int[] sampleStartX,
        int[] sampleStartY, int[] texelX, int[] texelY, double[] plusX, double[] minusX, double[] plusY,
        double[] minusY)
    {
        var x = TerrainClipmapAxis.X;
        var y = TerrainClipmapAxis.Y;
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            Assert.Equal(centersX[level], frame.Center(level, x));
            Assert.Equal(centersY[level], frame.Center(level, y));
            Assert.Equal(sampleStartX[level], frame.WindowSamples(level, x).Start);
            Assert.Equal(sampleStartY[level], frame.WindowSamples(level, y).Start);
            Assert.Equal(sampleStartX[level] + (1024 << level) - 1, frame.WindowSamples(level, x).Last);
            Assert.Equal(texelX[level], frame.TexelOrigin(level, x));
            Assert.Equal(texelY[level], frame.TexelOrigin(level, y));
            var edges = frame.DrawnEdgesFromCamera(level);
            Assert.Equal(plusX[level], edges.PlusX);
            Assert.Equal(minusX[level], edges.MinusX);
            Assert.Equal(plusY[level], edges.PlusY);
            Assert.Equal(minusY[level], edges.MinusY);
        }

        Assert.Equal(16_257, frame.TotalPatchesDrawn());
    }

    private static BtdWindowReadResult ReadWindow(BtdFile btd, TerrainClipmapFrame frame, int level, ushort[] heights)
    {
        var texels = frame.WindowTexels(level);
        return btd.ReadLevelWindow(level, frame.TexelOrigin(level, TerrainClipmapAxis.X),
            frame.TexelOrigin(level, TerrainClipmapAxis.Y), texels, texels, heights, null);
    }

    /// <summary>The raw height a window holds at absolute file sample (x, y), a texel of the level.</summary>
    private static int Sample(TerrainClipmapFrame frame, ushort[] heights, int level, int x, int y)
    {
        Assert.Equal(0, x & ((1 << level) - 1));
        Assert.Equal(0, y & ((1 << level) - 1));
        var i = (x >> level) - frame.TexelOrigin(level, TerrainClipmapAxis.X);
        var j = (y >> level) - frame.TexelOrigin(level, TerrainClipmapAxis.Y);
        Assert.InRange(i, 0, frame.WindowTexels(level) - 1);
        Assert.InRange(j, 0, frame.WindowTexels(level) - 1);
        return heights[(j * frame.WindowTexels(level)) + i];
    }

    /// <summary>The file's linear height rule: minH + raw (maxH - minH) / 65,535 (v_bytes.txt's conversion).</summary>
    private static double Height(BtdFile btd, int raw)
    {
        return btd.MinHeight + (raw * ((double)btd.MaxHeight - btd.MinHeight) / 65_535.0);
    }

    private static TerrainClipmapLayout RealLayout(out string path)
    {
        path = BtdPath(DataFolder());
        using var btd = new BtdFile(path);
        return new TerrainClipmapLayout(new ObjectLodSettings(-190, -221, 512, 4, 32), btd.SampleResolutionX,
            btd.SampleResolutionY);
    }

    private static string DataFolder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                   RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(data is not null && Directory.Exists(data),
            RealAssetPaths.SkipMessage("Fallout 76 Data folder"));
        return data;
    }

    private static string BtdPath(string data)
    {
        var path = BtdTerrainInjector.LooseBtdPath(data, World);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(@"Fallout 76 Data\Terrain\Appalachia.btd"));
        return path;
    }
}
