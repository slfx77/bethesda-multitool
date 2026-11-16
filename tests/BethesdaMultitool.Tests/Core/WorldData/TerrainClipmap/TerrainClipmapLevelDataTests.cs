using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     <see cref="TerrainClipmapLevelData" /> and <see cref="TerrainClipmapBandData" /> (design r2 3.1; round one's
///     9.2: patch bounds, the normal of a slope of 1 in x at level 2). On <see cref="SyntheticOddFallout76Btd" /> (res
///     1,152; raw height 23 x + 31 y + 1 at file sample (x, y), 0 past the file; minH -700 and maxH 32,067.5, so a raw
///     unit is exactly 0.5 world units). Every expected value is the fixture's function or a hand walk written beside
///     it; the reader is called only as an independent second route. Each test names the wrong implementation it
///     catches.
/// </summary>
public class TerrainClipmapLevelDataTests
{
    private const float MinHeight = SyntheticOddFallout76Btd.MinHeight;
    private const float MaxHeight = SyntheticOddFallout76Btd.MaxHeight;

    /// <summary>
    ///     A band of 64 x 32 texels from texel (48, 32) holds exactly what the reader returns for that rectangle (a
    ///     second, independent read), and its element 0 is the fixture at file sample (48 &lt;&lt; L, 32 &lt;&lt; L):
    ///     23 x 48 x 2^L + 31 x 32 x 2^L + 1 = 2,097 / 4,193 / 8,385 / 16,769 at L = 0..3. No block fails; the band
    ///     touches 4 x 2 whole tiles. Near misses: the read's one-texel margin left in (element 0 the texel (47, 31):
    ///     2,043 at L = 0); the words copied from the heights; the rows copied with the margin's stride.
    /// </summary>
    [Theory]
    [InlineData(0, 2_097)]
    [InlineData(1, 4_193)]
    [InlineData(2, 8_385)]
    [InlineData(3, 16_769)]
    public void ReadBand_HoldsTheReadersTexelsWithoutTheMargin(int level, int firstRaw)
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        Level(level).ReadBand(btd, 48, 32, 64, 32, band);

        var heights = new ushort[64 * 32];
        var words = new ushort[64 * 32];
        btd.ReadLevelWindow(level, 48, 32, 64, 32, heights, words);
        Assert.Equal(heights, band.Heights.AsSpan(0, band.TexelCount).ToArray());
        Assert.Equal(words, band.LandTextureWords.AsSpan(0, band.TexelCount).ToArray());
        Assert.Equal(firstRaw, band.Heights[0]);
        Assert.Equal(SyntheticOddFallout76Btd.RawHeight((48 + 63) << level, (32 + 31) << level),
            band.Heights[band.TexelCount - 1]);
        Assert.Equal(0, band.Read.FailedBlockCount);
        Assert.Equal((level, 48, 32, 64, 32), (band.Level, band.TexelX0, band.TexelY0, band.Width, band.Height));
        Assert.Equal(8, band.TileCount);
    }

    /// <summary>
    ///     Round one's 9.2 vector: a plane of slope 1 along x at level 2 has the normal (-0.7071, 0), stored as SNORM8
    ///     (-90, 0) (round(-0.70711 x 127) = round(-89.80)). The heights rise 256 raw (128 units) a texel; a level-2
    ///     texel is 128 units. Near misses: level 0's spacing of 32 units (slope 4: -0.9701, stored -123); no
    ///     normalization (-1: -127); the gradient's sign kept (+90).
    /// </summary>
    [Fact]
    public void Normals_OfASlopeOfOneAlongXAtLevel2_AreMinus0_7071()
    {
        const int side = 16;
        var margin = new ushort[(side + 2) * (side + 2)];
        for (var j = 0; j < side + 2; j++)
        {
            for (var i = 0; i < side + 2; i++)
            {
                margin[(j * (side + 2)) + i] = (ushort)(1_000 + (256 * i));
            }
        }

        var normals = new byte[side * side * 2];
        TerrainClipmapLevelData.ComputeNormals(margin, side, side, 2, MinHeight, MaxHeight, normals);
        for (var k = 0; k < side * side; k++)
        {
            Assert.Equal(-90, (sbyte)normals[2 * k]);
            Assert.Equal(0, (sbyte)normals[(2 * k) + 1]);
        }
    }

    /// <summary>
    ///     The fixture's surface rises 23 raw a sample along x and 31 along y: dz/dx = 23 x 0.5 / 32 = 0.359375 and
    ///     dz/dy = 0.484375 at every level (a level-L texel is 2^L samples and 32 x 2^L units). The normal (-0.359375,
    ///     -0.484375, 1) / 1.167805 = (-0.30774, -0.41477) is stored (-39, -53) at every texel of the band. Near
    ///     misses: rows taken north to south (y +53); level 0's spacing at every level (level 1: x -0.4587, stored
    ///     -58).
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Normals_OnTheFixture_AreItsSlopesAtEveryLevel(int level)
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        Level(level).ReadBand(btd, 48, 32, 64, 32, band);
        for (var k = 0; k < band.TexelCount; k++)
        {
            Assert.Equal(-39, (sbyte)band.Normals[2 * k]);
            Assert.Equal(-53, (sbyte)band.Normals[(2 * k) + 1]);
        }
    }

    /// <summary>
    ///     The band's margin comes from the file, so the last in-file texel x = 1,151 (element 15 of the band from
    ///     texel 1,136) sees the zero height past the file: at y = 100, dz/dx = (0 - raw(1,150, 100)) x 0.5 / 64 =
    ///     -29,551 / 128 = -230.87, the normal (0.99999, -0.0021), stored (127, 0); its west neighbor x = 1,150 keeps
    ///     the slope's (-39, -53). Near miss: the band's own edge treated as the surface's edge (a one-sided
    ///     difference: (-39, -53) at x = 1,151).
    /// </summary>
    [Fact]
    public void Normals_AtTheFileEdge_SeeTheZeroPastTheFile()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        Level(0).ReadBand(btd, 1_136, 96, 16, 16, band);
        var edge = ((100 - 96) * 16) + 15;
        Assert.Equal(127, (sbyte)band.Normals[2 * edge]);
        Assert.Equal(0, (sbyte)band.Normals[(2 * edge) + 1]);
        Assert.Equal(-39, (sbyte)band.Normals[2 * (edge - 1)]);
        Assert.Equal(-53, (sbyte)band.Normals[(2 * (edge - 1)) + 1]);
    }

    /// <summary>
    ///     A band's tile parts are its own 16 x 16 texels. Band (0, 0) 48 x 32 at level 0 (phase 0), tile (1, 0) (x
    ///     16..31, y 0..15, all 256 texels): all 369 (raw(16, 0)) to 1,179 (raw(31, 15) = 713 + 465 + 1); west column
    ///     369 to 834 (raw(16, 15)); south row 369 to 714 (raw(31, 0)); corner 369. Near misses: a tile of 17 texels
    ///     (max raw(32, 16) = 1,233); the west column taken from the east side (max 1,179).
    /// </summary>
    [Fact]
    public void ReadBand_TilePartsAreTheBandsOwnTiles()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        Level(0).ReadBand(btd, 0, 0, 48, 32, band);
        Assert.Equal(3, band.TileColumns);
        Assert.Equal(2, band.TileRows);
        var part = band.Tiles[1];
        Assert.Equal((1, 0, 256), (part.TileX, part.TileY, part.TexelCount));
        Assert.True(part.HasWest && part.HasSouth && part.HasCorner);
        Assert.Equal(new TerrainClipmapHeightBounds(369, 1_179), part.Bounds.All);
        Assert.Equal(new TerrainClipmapHeightBounds(369, 834), part.Bounds.West);
        Assert.Equal(new TerrainClipmapHeightBounds(369, 714), part.Bounds.South);
        Assert.Equal(369, part.Bounds.Corner);
    }

    /// <summary>
    ///     A patch's bounds are its 17 x 17 vertex texels: its tile, the east tile's west column, the north tile's
    ///     south row and the north-east tile's corner. With band (0, 0) 48 x 32 applied (tiles x 0..2, y 0..1): patch
    ///     (0, 0) is 1 to 865 (raw(16, 16) = 368 + 496 + 1); patch (16, 0) 369 to 1,233 (raw(32, 16)); patch (16, 16)
    ///     needs tile (1, 2), never applied: unknown (0 to 65,535). Near misses: the tile alone (patch (0, 0) max 811 =
    ///     raw(15, 15)); a missing neighbor read as nothing (patch (16, 16) bounded by its own tile).
    /// </summary>
    [Fact]
    public void PatchBounds_TakeTheSeventeenthColumnAndRowFromTheNeighbors()
    {
        var data = Applied(0, 0, 48, 32);
        Assert.Equal(new TerrainClipmapHeightBounds(1, 865), data.PatchBounds(0, 0, 0, 0));
        Assert.Equal(new TerrainClipmapHeightBounds(369, 1_233), data.PatchBounds(16, 0, 0, 0));
        Assert.Equal(TerrainClipmapHeightBounds.Unknown, data.PatchBounds(16, 16, 0, 0));
        Assert.True(data.IsTileKnown(47, 31));
        Assert.False(data.IsTileKnown(0, 32));
    }

    /// <summary>
    ///     The last patch of a window has no 17th column of its own level: with the window [-1,008, 16) on x, patch
    ///     (0, 0) is its last column, so its bounds are its tile and the north tile's south row only: 1 to 842
    ///     (raw(15, 16) = 345 + 496 + 1). Near miss: the window end ignored (tile 1, which holds texel 16's data here:
    ///     865).
    /// </summary>
    [Fact]
    public void PatchBounds_StopAtTheWindowsEnd()
    {
        var data = Applied(0, 0, 48, 32);
        Assert.Equal(new TerrainClipmapHeightBounds(1, 842), data.PatchBounds(0, 0, -1_008, 0));
    }

    /// <summary>
    ///     Tiles follow the level's patch grid, not multiples of 16: with the grid at phase (4, 12) (Appalachia's
    ///     level 4 at cell (0, 0) starts at texels 308 and 316, design 5.5; here on level 0 of the fixture, the
    ///     arithmetic being the level's own), band (4, 12) 48 x 32 is 3 x 2 whole tiles, and patch (4, 12) is 465
    ///     (raw(4, 12) = 92 + 372 + 1) to 1,329 (raw(20, 28) = 460 + 868 + 1). Near miss: tiles at multiples of 16
    ///     (the patch's texels split over four tiles, none of them whole: unknown).
    /// </summary>
    [Fact]
    public void PatchBounds_FollowTheLevelsPatchGrid()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        var data = new TerrainClipmapLevelData(0, 1_024, 308, 316);
        Assert.Equal((4, 12), (data.PhaseX, data.PhaseY));
        Assert.Equal(0, data.TileOf(4, TerrainClipmapAxis.X));
        Assert.Equal(-1, data.TileOf(3, TerrainClipmapAxis.X));
        data.ReadBand(btd, 4, 12, 48, 32, band);
        Assert.Equal((3, 2), (band.TileColumns, band.TileRows));
        data.Apply(band);
        Assert.Equal(new TerrainClipmapHeightBounds(465, 1_329), data.PatchBounds(4, 12, 4, 12));
        Assert.Throws<ArgumentException>(() => data.PatchBounds(0, 0, 4, 12));
    }

    /// <summary>
    ///     The strip planner cuts a rectangle at the texture's wrap (off the patch grid at levels 3 and 4) and its row
    ///     bands at the ring's size (28 rows at 1,024 texels), so a tile can arrive in parts. On the phase (4, 12)
    ///     grid: band (4, 12) 12 x 16 holds 192 texels of tile (0, 0) with its west column (tile not known yet); band
    ///     (16, 12) 36 x 16 adds its other 64 (no west column) and tiles 1 and 2; band (4, 28) 48 x 7 and band (4, 35)
    ///     48 x 9 fill tile row 1 in two parts. Patch (4, 12) is then 465 to 1,329, as from one band. Near misses: a
    ///     tile known after its first part; the second part restarting the slot of its own tile (unknown after
    ///     both).
    /// </summary>
    [Fact]
    public void Apply_MergesTheCutPartsOfATile()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        var data = new TerrainClipmapLevelData(0, 1_024, 4, 12);
        data.ReadBand(btd, 4, 12, 12, 16, band);
        Assert.Equal((0, 0, 192, true), (band.Tiles[0].TileX, band.Tiles[0].TileY, band.Tiles[0].TexelCount,
            band.Tiles[0].HasWest));
        data.Apply(band);
        Assert.False(data.IsTileKnown(4, 12));

        data.ReadBand(btd, 16, 12, 36, 16, band);
        Assert.Equal((0, 64, false), (band.Tiles[0].TileX, band.Tiles[0].TexelCount, band.Tiles[0].HasWest));
        data.Apply(band);
        Assert.True(data.IsTileKnown(4, 12));
        Assert.True(data.IsTileKnown(51, 27));

        data.ReadBand(btd, 4, 28, 48, 7, band);
        data.Apply(band);
        Assert.Equal(TerrainClipmapHeightBounds.Unknown, data.PatchBounds(4, 12, 4, 12));
        data.ReadBand(btd, 4, 35, 48, 9, band);
        data.Apply(band);
        Assert.Equal(new TerrainClipmapHeightBounds(465, 1_329), data.PatchBounds(4, 12, 4, 12));
    }

    /// <summary>
    ///     Forgetting the tiles makes every patch unknown again (a world load or a rebuild). Near miss: a clear that
    ///     keeps the old bounds.
    /// </summary>
    [Fact]
    public void Clear_ForgetsEveryTile()
    {
        var data = Applied(0, 0, 48, 32);
        data.Clear();
        Assert.Equal(TerrainClipmapHeightBounds.Unknown, data.PatchBounds(0, 0, 0, 0));
        Assert.False(data.IsTileKnown(0, 0));
    }

    /// <summary>
    ///     A band of another level, or one that crosses the window's wrap (texels 1,008..1,039 of a 1,024 window: slots
    ///     1,008..1,023 then 0..15), is refused. Near miss: the band written across the wrap without a split.
    /// </summary>
    [Fact]
    public void Apply_RefusesAnotherLevelAndABandAcrossTheWrap()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        Level(1).ReadBand(btd, 0, 0, 16, 16, band);
        var level0 = Level(0);
        Assert.Throws<ArgumentException>(() => level0.Apply(band));

        level0.ReadBand(btd, 1_008, 0, 32, 16, band);
        Assert.Throws<ArgumentException>(() => level0.Apply(band));
    }

    /// <summary>
    ///     A band side is 1 to 16,384 texels, and a level's window takes only its widths (level 0 a power of two from
    ///     1,024 to 16,384; levels 1 to 4 1,024). Near misses: a band of 0 rows accepted; a level-1 window of 2,048
    ///     accepted.
    /// </summary>
    [Fact]
    public void Arguments_OutsideTheRulesAreRefused()
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        var data = Level(0);
        Assert.Throws<ArgumentOutOfRangeException>(() => data.ReadBand(btd, 0, 0, 0, 16, band));
        Assert.Throws<ArgumentOutOfRangeException>(() => data.ReadBand(btd, 0, 0, 16, 0, band));
        Assert.Throws<ArgumentOutOfRangeException>(() => data.ReadBand(btd, 0, 0, 16_385, 1, band));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapLevelData(5, 1_024, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapLevelData(1, 2_048, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapLevelData(0, 3_072, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapLevelData(0, 512, 0, 0));
        Assert.Equal(128, new TerrainClipmapLevelData(0, 2_048, 0, 0).TilesPerSide);
        Assert.Throws<ArgumentException>(() => data.PatchBounds(8, 0, 0, 0));
        Assert.Throws<ArgumentException>(() => data.PatchBounds(1_024, 0, 0, 0));
    }

    /// <summary>
    ///     A raw height in world units by the reader's float32 rule: raw 2,097 is -700 + 1,048.5 = 348.5, the reader's
    ///     own <c>SampleToHeight</c> too. Near miss: the range divided by 65,536 (348.48).
    /// </summary>
    [Fact]
    public void ToHeight_IsTheReadersRule()
    {
        using var btd = Open();
        Assert.Equal(348.5f, TerrainClipmapLevelData.ToHeight(MinHeight, MaxHeight, 2_097));
        Assert.Equal(btd.SampleToHeight(2_097), TerrainClipmapLevelData.ToHeight(MinHeight, MaxHeight, 2_097));
    }

    /// <summary>
    ///     Two thin bands of one level that share a block row inflate each block once, through the level's own cache
    ///     (fix pass BEH-1 part a): bands (200, 200) and (200, 208), 400 x 8, read with their margin windows (199, 199)
    ///     and (199, 207), 402 x 10, which touch the same 10 blocks (level 0 x 199..600: blocks 1 to 4 of block row 1;
    ///     level 1 x 100..300: 0 to 2; level 2 50..150: 0 and 1; level 3 25..75: 0). The first band inflates 10, the
    ///     second none (10 from the cache); the second band holds the texels a read without the cache gives. A band
    ///     read from another file empties the cache first (10 more inflations). Near misses: no reuse (20); a cache
    ///     kept across files (no inflation for the second file).
    /// </summary>
    [Fact]
    public void ReadBand_TwoBandsSharingABlockRow_InflateEachBlockOnce()
    {
        using var btd = Open();
        var data = Level(0);
        var band = new TerrainClipmapBandData();

        data.ReadBand(btd, 200, 200, 400, 8, band);
        Assert.Equal(10, band.Read.BlocksRead);
        Assert.Equal((10L, 0L), (data.BlockCache.Inflations, data.BlockCache.Hits));
        data.ReadBand(btd, 200, 208, 400, 8, band);
        Assert.Equal(10, band.Read.BlocksRead);
        Assert.Equal((10L, 10L), (data.BlockCache.Inflations, data.BlockCache.Hits));

        var heights = new ushort[400 * 8];
        var words = new ushort[400 * 8];
        btd.ReadLevelWindow(0, 200, 208, 400, 8, heights, words);
        Assert.Equal(heights, band.Heights.AsSpan(0, band.TexelCount).ToArray());
        Assert.Equal(words, band.LandTextureWords.AsSpan(0, band.TexelCount).ToArray());

        using var other = Open();
        data.ReadBand(other, 200, 208, 400, 8, band);
        Assert.Equal(20L, data.BlockCache.Inflations);
    }

    /// <summary>
    ///     The cache's bound is the blocks one band row of the level's window (with the one-texel margin) can touch:
    ///     (S + B - 2) / B + 1 per block level, S the row's samples and B a block's (128 x 2^l). Level 0 of 16,384
    ///     texels: S = 16,386, 130 + 66 + 34 + 18 = 248 blocks (12,189,696 bytes); the game's width 10 + 6 + 4 + 3 = 23
    ///     at level 0, then 20, 16 and 10, and 0 at level 4 (no stored block). Near miss: an unbounded cache, or one
    ///     sized by the window's texels alone (128 + 64 + 32 + 16 = 240, short of a row read off the block grid).
    /// </summary>
    [Fact]
    public void BlockCache_IsBoundedToOneBandRowOfTheWindow()
    {
        Assert.Equal(248, TerrainClipmapLevelData.BlockCacheCapacity(0, 16_384));
        Assert.Equal(248, new TerrainClipmapLevelData(0, 16_384, 0, 0).BlockCache.Capacity);
        Assert.Equal(12_189_696L, 248L * BtdBlockCache.BlockBytes);
        Assert.Equal(23, TerrainClipmapLevelData.BlockCacheCapacity(0, 1_024));
        Assert.Equal(20, TerrainClipmapLevelData.BlockCacheCapacity(1, 1_024));
        Assert.Equal(16, TerrainClipmapLevelData.BlockCacheCapacity(2, 1_024));
        Assert.Equal(10, TerrainClipmapLevelData.BlockCacheCapacity(3, 1_024));
        Assert.Equal(0, TerrainClipmapLevelData.BlockCacheCapacity(4, 1_024));
    }

    private static BtdFile Open()
    {
        return new BtdFile(SyntheticOddFallout76Btd.Bytes);
    }

    /// <summary>A level of the game's width whose patch grid has phase 0 (the fixture's texel 0).</summary>
    private static TerrainClipmapLevelData Level(int level)
    {
        return new TerrainClipmapLevelData(level, 1_024, 0, 0);
    }

    private static TerrainClipmapLevelData Applied(int texelX0, int texelY0, int width, int height)
    {
        using var btd = Open();
        var band = new TerrainClipmapBandData();
        var data = Level(0);
        data.ReadBand(btd, texelX0, texelY0, width, height, band);
        data.Apply(band);
        return data;
    }
}
