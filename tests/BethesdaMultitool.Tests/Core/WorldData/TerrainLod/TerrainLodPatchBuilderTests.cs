using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The terrain LOD patch builder (FO76-TERRLOD 4.6, T4, SA-3, SA-5) on <see cref="SyntheticFallout76Btd" />: 16 x 16
///     cells (-8, -8) to (7, 7), raw h(x, y) = (37 x + 101 y + B) mod 65,536 with a paraboloid bump B (4,000 high, radius
///     32 samples) centered on sample (136, 512), heights -700 + raw / 2 exactly, 18 land textures. Every expected value
///     is worked out by hand in the comments (a sample x, y is counted from the BTD's SW corner, 128 a cell).
///     <para>
///         The patches used: P2 = (2, -8, -8) (cells -8 to -5 both axes, samples 0 to 512 every 4), P3 = (3, -8, -4)
///         (cells x -8 to -1, y -4 to 3: x 0 to 1,024 and y 512 to 1,536 every 8), P4 = (4, -8, -4) (x 0 to 2,048 and y
///         512 to 2,560 every 16, clamped to 2,032), PA = (2, 4, -8) (the alpha region), P17 = (2, 0, 0) (the seventeen
///         region). P2's north border (y 512) is P3's and P4's south border, through the bump's center.
///     </para>
/// </summary>
public sealed class TerrainLodPatchBuilderTests
{
    private const float CellSize = 4096f;

    private const int N = TerrainLodPatchKey.GridSize;

    /// <summary>Builds one patch of the synthetic file at a 4,096-unit cell.</summary>
    internal static TerrainLodPatch BuildPatch(int level, int swCellX, int swCellY)
    {
        using var btd = new BtdFile(SyntheticFallout76Btd.Bytes);
        return TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(level, swCellX, swCellY), CellSize,
            CancellationToken.None);
    }

    /// <summary>
    ///     The fixture reads back through <c>BtdFile</c> as written: the header, the nested heights at levels 1, 3 and 4,
    ///     the alpha words, the texture sets, and the bump without a wrap. Near miss: any layout slip in the writer (a
    ///     block's odd-column half and full-row half swapped, a table out of order, the alpha groups not reversed) moves
    ///     a value here before it can reach a builder test.
    /// </summary>
    [Fact]
    public void Fixture_ReadsBackThroughBtdFile()
    {
        using var btd = new BtdFile(SyntheticFallout76Btd.Bytes);
        Assert.False(btd.IsStarfield);
        Assert.Equal((-8, -8, 7, 7), (btd.CellMinX, btd.CellMinY, btd.CellMaxX, btd.CellMaxY));
        Assert.Equal(18, btd.LandTextureCount);
        Assert.Equal(0x000A_0001u, btd.GetLandTexture(0));
        Assert.Equal(0x000A_0111u, btd.GetLandTexture(17));
        Assert.Equal(0u, btd.GetLandTexture(18));
        Assert.Equal(-700f, btd.MinHeight);
        Assert.Equal(32_067.5f, btd.MaxHeight);
        Assert.Equal(29_399f, btd.SampleToHeight(60_198)); // -700 + 60,198 / 2, exact

        // Level 1 of cell (-7, -4) (samples x 128 to 254, y 512 to 638, every 2: the bump's cell), level 3 of cell
        // (5, 6) (tile (1, 1)) and level 4 of cell (7, 7) (the header map only).
        AssertCellHeights(btd, -7, -4, 1);
        AssertCellHeights(btd, 5, 6, 3);
        AssertCellHeights(btd, 7, 7, 4);
        Assert.Equal(60_744, SyntheticFallout76Btd.RawHeight(136, 512)); // 5,032 + 51,712 + 4,000

        // Alphas of cell (4, -8) at level 2 decode to slot k = k + 1 (west half) or k + 2 (east half).
        var alphas = new ushort[32 * 32];
        btd.GetCellLandTexture(alphas, 4, -8, 2);
        Assert.Equal(1 | (2 << 3) | (3 << 6) | (4 << 9) | (5 << 12), alphas[0]); // sample x 1,536: (1,536 >> 6) & 1 = 0
        Assert.Equal(2 | (3 << 3) | (4 << 6) | (5 << 9) | (6 << 12), alphas[16]); // x 1,600: (1,600 >> 6) & 1 = 1

        var set = new byte[64];
        Array.Fill(set, (byte)0xFF);
        btd.GetCellTextureSet(set, 4, -8);
        Assert.Equal(new byte[] { 2, 3, 0xFF, 4, 0xFF, 0xFF }, set[..6]); // SW: base 2, slot 0 = 3, slot 2 = 4
        btd.GetCellTextureSet(set, 1, 2);
        Assert.Equal(9, set[3 << 4]); // NE of (1, 2): ordinal (2 x 4 + 1) x 4 + 3 = 39, 39 mod 16 = 7, texture 9
        btd.GetCellTextureSet(set, -8, -7);
        Assert.Equal(0, set[0]);
        btd.GetCellTextureSet(set, -8, -6);
        Assert.Equal(1, set[0]);

        // No wrap inside the bump's disk: the largest 37 x + 101 y + B there is 61,484 (at (141, 525)).
        var largest = 0;
        for (var y = 512 - 32; y <= 512 + 32; y++)
        {
            for (var x = 136 - 32; x <= 136 + 32; x++)
            {
                if ((x - 136) * (x - 136) + (y - 512) * (y - 512) < 1_024)
                {
                    largest = Math.Max(largest, 37 * x + 101 * y + SyntheticFallout76Btd.Bump(x, y));
                }
            }
        }

        Assert.Equal(61_484, largest);
    }

    /// <summary>
    ///     A patch holds h at every lattice vertex, raw: vertex (i, j) of a level-l patch is sample
    ///     (x0 + i 2^l, y0 + j 2^l), 0 before the BTD and 2,048 - 16 = 2,032 (the last level-4 lattice sample, the same at
    ///     every level, review RULE-1) at or past its east and north edge 2,048. P3's column 128 and row 128 are the next
    ///     cells' sample 0 (x 1,024 and y 1,536); P4 runs past the north and east edges (rows 96 to 128 and column 128
    ///     take 2,032); (1, -9, 6) starts one cell west of the BTD (columns 0 to 64 take x 0) and ends at its north edge
    ///     (row 127 is the real sample y 2,046, row 128 takes 2,032). Near misses: the cell's own last sample for the
    ///     129th row or column, a clamp to 2,047 (a level-0 index, off every coarser lattice), the per-level clamp to
    ///     2,048 - 2^l (row 128 of (1, -9, 6) at y 2,046), or a missing clamp (an index outside the cell grid).
    /// </summary>
    [Theory]
    [InlineData(3, -8, -4)]
    [InlineData(4, -8, -4)]
    [InlineData(1, -9, 6)]
    public void Build_HoldsTheRawLatticeIncludingTheNextCellsFirstSample(int level, int swCellX, int swCellY)
    {
        var patch = BuildPatch(level, swCellX, swCellY);
        var expected = new ushort[N * N];
        for (var j = 0; j < N; j++)
        {
            var y = Coordinate((swCellY - SyntheticFallout76Btd.CellMinY) * 128 + (j << level));
            for (var i = 0; i < N; i++)
            {
                var x = Coordinate((swCellX - SyntheticFallout76Btd.CellMinX) * 128 + (i << level));
                expected[j * N + i] = SyntheticFallout76Btd.RawHeight(x, y);
            }
        }

        Assert.Equal(expected, patch.RawHeights);

        // Interior heights are the samples themselves (-700 + raw / 2, exact); only the borders are snapped.
        for (var j = 1; j < N - 1; j++)
        {
            for (var i = 1; i < N - 1; i++)
            {
                Assert.Equal(SyntheticFallout76Btd.Height(patch.RawHeights[j * N + i]), patch.Vertices[j * N + i].Height);
            }
        }
    }

    /// <summary>
    ///     The hand-worked values behind the theory above.
    ///     <list type="bullet">
    ///         <item>
    ///             P3 (i 128, j 0) = sample (1,024, 512): 37,888 + 51,712 = 89,600, mod 65,536 = 24,064; the cell's own
    ///             last sample (1,016, 512) would give 89,304 - 65,536 = 23,768. (i 0, j 128) = (0, 1,536): 155,136 -
    ///             131,072 = 24,064; its own last row (0, 1,528) 154,328 - 131,072 = 23,256.
    ///         </item>
    ///         <item>
    ///             P4 (128, 128) clamps to (2,032, 2,032): 138 x 2,032 = 280,416 - 262,144 = 18,272; a clamp to 2,047
    ///             gives 282,486 - 262,144 = 20,342. Row 96 (y 2,048) repeats row 95 (y 2,032).
    ///         </item>
    ///         <item>
    ///             (1, -9, 6): row 0 is y 1,792 (101 x 1,792 = 180,992 - 131,072 = 49,920); columns 0 to 64 are x 0
    ///             (49,920), column 65 is x 2 (49,994); (64, 127) is the real sample (0, 2,046): 206,646 - 196,608 =
    ///             10,038; (64, 128) takes (0, 2,032): 205,232 - 196,608 = 8,624 (review RULE-1; the per-level clamp to
    ///             2,046 gave 10,038 there too).
    ///         </item>
    ///     </list>
    /// </summary>
    [Fact]
    public void Build_TakesTheLastRowAndColumnFromTheNextCell()
    {
        var p3 = BuildPatch(3, -8, -4);
        Assert.Equal(24_064, p3.RawHeights[128]);
        Assert.NotEqual(23_768, p3.RawHeights[128]);
        Assert.Equal(24_064, p3.RawHeights[128 * N]);
        Assert.NotEqual(23_256, p3.RawHeights[128 * N]);

        var p4 = BuildPatch(4, -8, -4);
        Assert.Equal(18_272, p4.RawHeights[128 * N + 128]);
        Assert.NotEqual(20_342, p4.RawHeights[128 * N + 128]);
        Assert.Equal(p4.RawHeights.AsSpan(95 * N, N).ToArray(), p4.RawHeights.AsSpan(96 * N, N).ToArray());

        var west = BuildPatch(1, -9, 6);
        Assert.Equal(49_920, west.RawHeights[0]);
        Assert.Equal(49_920, west.RawHeights[64]);
        Assert.Equal(49_994, west.RawHeights[65]);
        Assert.Equal(10_038, west.RawHeights[127 * N + 64]);
        Assert.Equal(8_624, west.RawHeights[128 * N + 64]);
    }

    /// <summary>
    ///     Orientation of the weights (revision 2, M5, on Core types only): in P2 the cells of rows -6 and -5 and the next
    ///     row -4 carry texture 1 (vertex rows j 64 to 128), rows -8 and -7 texture 0 (j 0 to 63), every vertex at weight 1.
    ///     The projected table's row 0 is NORTH, so texture 1 sits at table rows 0 to 64 and texture 0 at rows 65 to 128:
    ///     vertex (i, j) at table index (128 - j) x 129 + i. Texture 1 is the heavier (65 x 129 = 8,385 against
    ///     64 x 129 = 8,256), so it takes slot 0. Near miss: writing <c>At(i, j)</c> puts texture 1 in rows 64 to 128.
    /// </summary>
    [Fact]
    public void Build_WritesNorthTexturesToTheTableRowsThatHoldTheNorthVertices()
    {
        var patch = BuildPatch(2, -8, -8);
        var set = Assert.IsType<CellTerrainTextureSet>(patch.TextureSet);
        Assert.Equal(2, set.ActiveSlotCount);
        Assert.Equal(SyntheticFallout76Btd.LandTextureFormId(1), set.SlotFormIds[0]);
        Assert.Equal(SyntheticFallout76Btd.LandTextureFormId(0), set.SlotFormIds[1]);
        Assert.Equal(2, patch.NamedTextureCount);
        Assert.Equal(1, patch.BlendQuadCount);

        for (var j = 0; j < N; j++)
        {
            var north = j >= 64 ? 1f : 0f;
            for (var i = 0; i < N; i++)
            {
                var row = N - 1 - j;
                Assert.Equal(north, WeightOf(set, row * N + i, SyntheticFallout76Btd.LandTextureFormId(1)));
                Assert.Equal(1f - north, WeightOf(set, row * N + i, SyntheticFallout76Btd.LandTextureFormId(0)));
            }
        }
    }

    /// <summary>
    ///     The near terrain's blend model (2.3, <c>CellLayerWeightTable.BuildInto</c>): in PA every quadrant has base 2,
    ///     slot 0 = texture 3, slot 2 = texture 4, and the alpha word decodes to slot k = k + 1 in a cell's west half, k + 2
    ///     in its east half.
    ///     <list type="bullet">
    ///         <item>Vertex (0, 0), sample (1,536, 0), SW quadrant: texture 3 at 1/7, texture 4 at 3/7, base 2 at 1 - 4/7.</item>
    ///         <item>Vertex (15, 0), sample (1,596, 0), still SW: the same.</item>
    ///         <item>Vertex (16, 0), sample (1,600, 0), SE quadrant: 2/7, 4/7, base at 1 - 6/7.</item>
    ///         <item>Vertex (5, 128), sample y 512 (cell row -4, outside the region): texture 1 alone at 1.</item>
    ///     </list>
    ///     The patch names 4 textures (2, 3, 4 and the next row's 1). Near misses: the slots read in stored order (slot 0
    ///     would take 5/7 or 6/7), no base residual (base 0), the quadrant from the vertex index instead of the sample
    ///     (vertex 16 is the cell's sample 64), weights in eighths, or the raw 3-bit value.
    /// </summary>
    [Fact]
    public void Build_BlendsTheQuadrantLayersAsTheNearTerrainDoes()
    {
        var patch = BuildPatch(2, 4, -8);
        var set = Assert.IsType<CellTerrainTextureSet>(patch.TextureSet);
        Assert.Equal(4, set.ActiveSlotCount);
        Assert.Equal(4, patch.NamedTextureCount);
        var t1 = SyntheticFallout76Btd.LandTextureFormId(1);
        var t2 = SyntheticFallout76Btd.LandTextureFormId(2);
        var t3 = SyntheticFallout76Btd.LandTextureFormId(3);
        var t4 = SyntheticFallout76Btd.LandTextureFormId(4);

        foreach (var i in new[] { 0, 15 })
        {
            var west = 128 * N + i; // vertex (i, 0): table row 128
            Assert.Equal(1f / 7f, WeightOf(set, west, t3), 6);
            Assert.Equal(3f / 7f, WeightOf(set, west, t4), 6);
            Assert.Equal(3f / 7f, WeightOf(set, west, t2), 6);
            Assert.Equal(0f, WeightOf(set, west, t1));
        }

        var east = 128 * N + 16;
        Assert.Equal(2f / 7f, WeightOf(set, east, t3), 6);
        Assert.Equal(4f / 7f, WeightOf(set, east, t4), 6);
        Assert.Equal(1f / 7f, WeightOf(set, east, t2), 6);

        var nextRow = 0 * N + 5; // vertex (5, 128): table row 0
        Assert.Equal(1f, WeightOf(set, nextRow, t1));
        Assert.Equal(0f, WeightOf(set, nextRow, t2));
    }

    /// <summary>
    ///     The top-16 rule (2.3, revision 2a R2-S3): P17's 64 quadrants name textures 2 to 17, four quadrants each,
    ///     16 x 16 = 256 vertices a quadrant, 1,024 a texture at weight 1; its column 128 and row 128 lie in cells x 4 and
    ///     y 4, texture 1, 129 + 128 = 257 vertices. 17 named, the 17th lighter than the 16th by 767. The projection keeps
    ///     textures 2 to 17, and vertex (128, 0) (table row 128, column 128), whose only texture was dropped, has every
    ///     weight 0; vertex (0, 0) is texture 2 alone at 1. Near miss: keeping the first 16 met in vertex order (row 0
    ///     meets 2, 3, 6, 7, 10, 11, 14, 15, then texture 1 at column 128, ninth) or the lightest.
    /// </summary>
    [Fact]
    public void Build_KeepsTheSixteenHeaviestOfSeventeenTextures()
    {
        var patch = BuildPatch(2, 0, 0);
        Assert.Equal(17, patch.NamedTextureCount);
        var set = Assert.IsType<CellTerrainTextureSet>(patch.TextureSet);
        Assert.Equal(16, set.ActiveSlotCount);
        Assert.Equal(4, patch.BlendQuadCount);

        var expected = Enumerable.Range(2, 16).Select(SyntheticFallout76Btd.LandTextureFormId).Order().ToArray();
        Assert.Equal(expected, set.SlotFormIds.Order().ToArray());
        Assert.DoesNotContain(SyntheticFallout76Btd.LandTextureFormId(1), set.SlotFormIds);

        var dropped = 128 * N + 128;
        for (var k = 0; k < CellTerrainTextureSet.SlotVectors; k++)
        {
            Assert.Equal(Vector4.Zero, set.VertexWeights[dropped * CellTerrainTextureSet.SlotVectors + k]);
        }

        Assert.Equal(1f, WeightOf(set, 128 * N + 0, SyntheticFallout76Btd.LandTextureFormId(2)));
    }

    /// <summary>
    ///     Border normals (revision 2, S4): P2 (level 2) and P3 (level 3) share P2's north row and P3's south row (y 512,
    ///     x 0 to 512), P2 and P4 (level 4) likewise. At every shared vertex both patches store the same packed normal,
    ///     bits and all. The level-4 lattice point (128, 512) (P3 vertex 16, P2 vertex 32) is worked out by hand: its
    ///     neighbors 16 samples away are (112, 512) raw 57,606 (bump r² 576: 1,750), (144, 512) 60,790, (128, 496) 57,582
    ///     and (128, 528) 60,814 (r² 320: 2,750 each), so dz/dx = (29,695 - 28,103) / 1,024 = 1.5546875 and dz/dy =
    ///     (29,707 - 28,091) / 1,024 = 1.578125. Near miss (the control at the end): <c>TerrainMeshBuilder.ComputeNormal</c>
    ///     on each patch's own grid uses a one-sided difference across the border, and over the curved bump the two sides
    ///     disagree at x 136 (P2 vertex 34, P3 vertex 17) by about 17 degrees (dz/dy 108.5 / 128 = 0.848 north of the
    ///     border against 404 / 256 = 1.578 south of it); on revision 2's plane they would have agreed (R2-S3).
    /// </summary>
    [Fact]
    public void Build_GivesBitIdenticalNormalsOnSharedBordersOfDifferentLevels()
    {
        var p2 = BuildPatch(2, -8, -8);
        var p3 = BuildPatch(3, -8, -4);
        var p4 = BuildPatch(4, -8, -4);

        for (var i = 0; i < N; i += 2)
        {
            var fine = p2.Vertices[128 * N + i];
            var coarse = p3.Vertices[i / 2];
            Assert.Equal((fine.NormalOctX, fine.NormalOctY), (coarse.NormalOctX, coarse.NormalOctY));
        }

        for (var i = 0; i < N; i += 4)
        {
            var fine = p2.Vertices[128 * N + i];
            var coarsest = p4.Vertices[i / 4];
            Assert.Equal((fine.NormalOctX, fine.NormalOctY), (coarsest.NormalOctX, coarsest.NormalOctY));
        }

        var lattice = Vector3.Normalize(new Vector3(-1.5546875f, -1.578125f, 1f));
        Assert.True(TerrainNormalPacking.AngleDegrees(lattice, p3.Vertices[16].Normal) < 0.01,
            $"lattice normal {p3.Vertices[16].Normal} against {lattice}");

        // Control: the one-sided border normals the builder replaces differ across this border.
        var oneSidedNorth = TerrainMeshBuilder.ComputeNormal(HeightGrid(p2), 34, 128, 128f, N);
        var oneSidedSouth = TerrainMeshBuilder.ComputeNormal(HeightGrid(p3), 17, 0, 256f, N);
        var disagreement = TerrainNormalPacking.AngleDegrees(oneSidedNorth, oneSidedSouth);
        Assert.True(disagreement > 10.0, $"one-sided normals differ by only {disagreement} degrees");
        Assert.Equal((p2.Vertices[128 * N + 34].NormalOctX, p2.Vertices[128 * N + 34].NormalOctY),
            (p3.Vertices[17].NormalOctX, p3.Vertices[17].NormalOctY));
    }

    /// <summary>
    ///     The patch's grid, color, culling bounds and sizes. P3: origin (-8 x 4,096, -4 x 4,096) = (-32,768, -16,384),
    ///     spacing 4,096 / 16 = 256; texture 1 alone (one slot, one quad), so GPU bytes 16,641 x (12 + 8) = 332,820 and
    ///     CPU bytes 16,641 x 12 + 16,641 x 2 + 66,564 x 16 + 16 x 4 = 1,298,062; the minimum of the bounds is the fold
    ///     floor -700 - 2,048 = -2,748 (below every vertex, all at least -700). Near miss: bounds not widened (the
    ///     vertices' own minimum, above -700).
    /// </summary>
    [Fact]
    public void Build_CarriesTheGridAndWidensTheBoundsToTheFoldFloor()
    {
        var patch = BuildPatch(3, -8, -4);
        Assert.Equal(new TerrainCellGrid(-32_768f, -16_384f, 256f, 129), patch.Grid);
        Assert.Equal(new TerrainLodPatchKey(3, -8, -4), patch.Key);
        Assert.All(patch.Vertices, v => Assert.Equal(TerrainMeshBuilder.UntintedWithoutVclr, v.Color));

        var maxHeight = patch.Vertices.Max(v => v.Height);
        Assert.Equal(new TerrainCellHeightBounds(-2_748f, maxHeight), patch.HeightBounds);
        Assert.True(patch.Vertices.Min(v => v.Height) >= -700f);

        Assert.Equal(1, patch.BlendQuadCount);
        Assert.Equal(332_820L, patch.GpuBytes);
        Assert.Equal(1_298_062L, patch.CpuBytes);
    }

    /// <summary>Levels outside 1 to 4, a bad cell size and a cancelled token are refused.</summary>
    [Fact]
    public void Build_RefusesBadInput()
    {
        using var btd = new BtdFile(SyntheticFallout76Btd.Bytes);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(0, 0, 0), CellSize, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(5, 0, 0), CellSize, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(2, 0, 0), 0f, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(2, 0, 0), float.NaN, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() =>
            TerrainLodPatchBuilder.Build(null!, new TerrainLodPatchKey(2, 0, 0), CellSize, CancellationToken.None));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            TerrainLodPatchBuilder.Build(btd, new TerrainLodPatchKey(2, 0, 0), CellSize, cancelled.Token));
    }

    /// <summary>
    ///     The sample a vertex reads along one axis of the synthetic file, worked from the rule, not the builder: 0 before
    ///     the BTD, 2,032 (2,048 - 16) at or past its far edge 2,048, the coordinate itself otherwise.
    /// </summary>
    private static int Coordinate(int sample)
    {
        return sample >= SyntheticFallout76Btd.SamplesPerSide
            ? SyntheticFallout76Btd.SamplesPerSide - 16
            : Math.Max(sample, 0);
    }

    /// <summary>The snapped heights of a patch as the <c>[j, i]</c> grid <c>TerrainMeshBuilder.ComputeNormal</c> reads.</summary>
    internal static float[,] HeightGrid(TerrainLodPatch patch)
    {
        var grid = new float[N, N];
        for (var j = 0; j < N; j++)
        {
            for (var i = 0; i < N; i++)
            {
                grid[j, i] = patch.Vertices[j * N + i].Height;
            }
        }

        return grid;
    }

    /// <summary>The projected weight of <paramref name="formId" /> at table vertex <paramref name="tableIndex" />.</summary>
    private static float WeightOf(CellTerrainTextureSet set, int tableIndex, uint formId)
    {
        var slot = Array.IndexOf(set.SlotFormIds, formId, 0, set.ActiveSlotCount);
        if (slot < 0)
        {
            return 0f;
        }

        var group = set.VertexWeights[tableIndex * CellTerrainTextureSet.SlotVectors + slot / 4];
        return (slot % 4) switch
        {
            0 => group.X,
            1 => group.Y,
            2 => group.Z,
            _ => group.W
        };
    }

    private static void AssertCellHeights(BtdFile btd, int cellX, int cellY, int level)
    {
        var n = 128 >> level;
        var samples = new ushort[n * n];
        btd.GetCellHeightMap(samples, cellX, cellY, level);
        var x0 = (cellX - SyntheticFallout76Btd.CellMinX) * 128;
        var y0 = (cellY - SyntheticFallout76Btd.CellMinY) * 128;
        for (var yc = 0; yc < n; yc++)
        {
            for (var xc = 0; xc < n; xc++)
            {
                Assert.Equal(SyntheticFallout76Btd.RawHeight(x0 + (xc << level), y0 + (yc << level)), samples[yc * n + xc]);
            }
        }
    }
}
