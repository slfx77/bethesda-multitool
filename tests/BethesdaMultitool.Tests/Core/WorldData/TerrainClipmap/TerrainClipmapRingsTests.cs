using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The rings of the five grids (design r2 5.3, 5.4 and 5.6): the patches each level draws in the no-camera state
///     (the level-4 clamp and the ring holes) and which vertices take the next drawn level's heights. Synthetic values
///     only: Appalachia's .lod and resolution as the design states them
///     (<see cref="TerrainClipmapLayoutTests.Appalachia" />), no file. Literals: the EDGE verifier's
///     <c>v4_emulate.txt</c> (patch counts, holes as 0-based columns, the 1-D case's origins), round one's
///     <c>d1_clipmap_vectors.txt</c> (holes, texel origins), the round-two <c>e3_aspect_and_w0.txt</c> (counts at a
///     level-0 width of 2,048) and the vectors of design 5.4, with the hand arithmetic in each test's comment. Patch
///     indices are signed, -32 to 31 (0-based column = index + 32); a level-L patch (px, py) covers texels u = 16 (px +
///     32) .. + 16 counted from the level's texel origin (design 5.1).
/// </summary>
public sealed class TerrainClipmapRingsTests
{
    private const TerrainClipmapAxis X = TerrainClipmapAxis.X;

    private const TerrainClipmapAxis Y = TerrainClipmapAxis.Y;

    // v4_emulate.txt lines 2 to 6 (and 13 to 17, 24 to 28, 35 to 39): "drawn=4096", "drawn=3072" (levels 1 to 3),
    // "rows 0..62 drawn=2945 ... col_max=62"; line 1 "total patches 16257".
    private static readonly int[] GamePatchesPerLevel = [4096, 3072, 3072, 3072, 2945];

    // e3_aspect_and_w0.txt line 5: "W0 2048 no polygon {0: 16384, 2: 3072, 3: 3072, 4: 2945} total 25473" (level 1
    // not drawn: 0).
    private static readonly int[] PatchesAtWidth2048 = [16384, 0, 3072, 3072, 2945];

    // The holes at the center of cell (0, 0), inclusive signed indices, levels 1 to 4: d1 lines 17 to 20 ("L1 skips
    // patches x [-18, 13] y [-14, 17]", "L2 ... x [-14, 17] y [-18, 13]", "L3 ... x [-14, 17] y [-14, 17]", "L4 ... x
    // [-18, 13] y [-18, 13]"); v4_emulate.txt lines 3 to 6 give the same as 0-based columns ("hole=(14, 45, 18, 49)",
    // "(18, 49, 14, 45)", "(18, 49, 18, 49)", "(14, 45, 14, 45)"), each 32 + the signed index.
    private static readonly int[] HoleFirstX = [-18, -14, -14, -18];

    private static readonly int[] HoleLastX = [13, 17, 17, 13];

    private static readonly int[] HoleFirstY = [-14, -18, -14, -18];

    private static readonly int[] HoleLastY = [17, 13, 17, 13];

    /// <summary>
    ///     Each level's enumeration counts 4,096 / 3,072 / 3,072 / 3,072 / 2,945, total 16,257, at the five cameras of
    ///     v4_emulate.txt and s2 (cells (0, 0), (-30, 20), (95, 95), (100, 100), (-100, -100)), and agrees with the
    ///     frame's census. Level 4 lists no patch in column or row index 31 (the clamp); level 1 lists all 64 patches
    ///     of its column 31 (the hole never reaches it, design 5.3). Near misses: level 4's column and row 63 drawn
    ///     (3,072, total 16,384); the hole not subtracted (4,096 a level); the clamp applied to every level (level 1
    ///     3,072 - 64 - 63 = 2,945).
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-30, 20)]
    [InlineData(95, 95)]
    [InlineData(100, 100)]
    [InlineData(-100, -100)]
    public void DrawnPatches_CountTheGamesRings(int cellX, int cellY)
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), cellX, cellY);
        var counts = Enumerable.Range(0, 5).Select(level => TerrainClipmapRings.CountDrawn(frame, level)).ToArray();
        var level4 = TerrainClipmapRings.DrawnPatches(frame, 4);
        var level1 = TerrainClipmapRings.DrawnPatches(frame, 1);

        Assert.Equal(GamePatchesPerLevel, counts);
        Assert.Equal(16257, counts.Sum());
        Assert.Equal(frame.TotalPatchesDrawn(), counts.Sum());
        for (var level = 0; level < 5; level++)
        {
            Assert.Equal(frame.Census(level).Drawn, counts[level]);
        }

        Assert.DoesNotContain(level4, patch => patch.PatchX == 31 || patch.PatchY == 31);
        Assert.Equal(64, level1.Count(patch => patch.PatchX == 31));
        Assert.All(level4, patch => Assert.Equal(4, patch.Level));
    }

    /// <summary>
    ///     The enumeration runs in the game's loop order (EDGE row 5: rows south to north, columns west to east): the
    ///     first level-0 patch is (-32, -32), the second (-31, -32), the 65th (-32, -31), the last (31, 31). Near miss:
    ///     columns outer (the second patch would be (-32, -31)).
    /// </summary>
    [Fact]
    public void DrawnPatches_RunSouthToNorthThenWestToEast()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var level0 = TerrainClipmapRings.DrawnPatches(frame, 0);

        Assert.Equal(new TerrainClipmapPatch(0, -32, -32), level0[0]);
        Assert.Equal(new TerrainClipmapPatch(0, -31, -32), level0[1]);
        Assert.Equal(new TerrainClipmapPatch(0, -32, -31), level0[64]);
        Assert.Equal(4096, level0.Count);
        Assert.Equal(new TerrainClipmapPatch(0, 31, 31), level0[level0.Count - 1]);
    }

    /// <summary>
    ///     The patches a level leaves out are exactly its ring hole (design 5.5, d1 lines 17 to 20) and, at level 4,
    ///     the clamp: of the 64 x 64 positions, the missing ones less column and row 31 at level 4 are 1,024, from the
    ///     hole's first to last index on each axis. Near misses: a hole one patch wider or narrower (1,089 or 961), a
    ///     hole cut around the level's own center ([-16, 15] on both axes).
    /// </summary>
    [Fact]
    public void DrawnPatches_SkipExactlyTheHole()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        for (var level = 1; level < 5; level++)
        {
            var drawn = TerrainClipmapRings.DrawnPatches(frame, level).Select(p => (p.PatchX, p.PatchY)).ToHashSet();
            var missing = new List<(int X, int Y)>();
            for (var py = -32; py < 32; py++)
            {
                for (var px = -32; px < 32; px++)
                {
                    var clamped = level == 4 && (px == 31 || py == 31);
                    if (!clamped && !drawn.Contains((px, py)))
                    {
                        missing.Add((px, py));
                    }
                }
            }

            Assert.Equal(1024, missing.Count);
            Assert.Equal(HoleFirstX[level - 1], missing.Min(p => p.X));
            Assert.Equal(HoleLastX[level - 1], missing.Max(p => p.X));
            Assert.Equal(HoleFirstY[level - 1], missing.Min(p => p.Y));
            Assert.Equal(HoleLastY[level - 1], missing.Max(p => p.Y));
        }
    }

    /// <summary>
    ///     Design 5.4's vectors at the center of cell (0, 0), level 1 (texel origin (5,984, 5,920), d1 line 5; window
    ///     1,024 texels): patch (31, 0) covers u [1,008, 1,024], v [512, 528]; every one of its 64 boundary vertices
    ///     takes level 2, none of its 225 interior vertices does. Near miss: the whole patch taken (interior too), or
    ///     the patch-31 rule on its east edge only.
    /// </summary>
    [Fact]
    public void Level1Patch31_EveryBoundaryVertexTakesLevel2()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var boundary = BoundaryTexels(frame, 1, 31, 0);
        var interior = InteriorTexels(frame, 1, 31, 0);

        Assert.Equal(5984, frame.TexelOrigin(1, X));
        Assert.Equal(5920, frame.TexelOrigin(1, Y));
        Assert.Equal(64, boundary.Count);
        Assert.Equal(225, interior.Count);
        Assert.All(boundary, t => Assert.True(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.All(interior, t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.Equal(2, TerrainClipmapRings.NextDrawnLevel(frame, 1));
    }

    /// <summary>
    ///     Level 1 patch (30, 0): its east edge (u = 1,008, patch 31's west edge) takes level 2 (Ours, design 5.4 rule
    ///     a), its west edge (u = 992) does not, its corners included. Near miss: the outer boundary only (rule b
    ///     alone leaves u = 1,008 at level 1).
    /// </summary>
    [Fact]
    public void Level1Patch30_EastEdgeOnly()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);

        Assert.All(EdgeTexels(frame, 1, 30, 0, Side.East),
            t => Assert.True(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.All(EdgeTexels(frame, 1, 30, 0, Side.West),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
    }

    /// <summary>
    ///     Level 1 patch (-32, 0): its west edge (u = 0, the outer boundary) takes level 2, its east edge (u = 16) does
    ///     not; patch (0, -32): its south edge (v = 0) takes level 2, its north edge (v = 16) does not. Near misses:
    ///     the symmetric per-patch rule (patch -32 taking level 2 on every edge, as patch 31 does); the game's +x /
    ///     +y-only rule (u = 0 left at level 1).
    /// </summary>
    [Fact]
    public void Level1WestAndSouthPatches_OuterEdgeOnly()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);

        Assert.All(EdgeTexels(frame, 1, -32, 0, Side.West),
            t => Assert.True(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.All(EdgeTexels(frame, 1, -32, 0, Side.East),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.All(EdgeTexels(frame, 1, 0, -32, Side.South),
            t => Assert.True(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
        Assert.All(EdgeTexels(frame, 1, 0, -32, Side.North),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
    }

    /// <summary>
    ///     Level 1 patch (0, 0) lies inside the hole x [-18, 13], y [-14, 17] (design 5.5) and is never enumerated;
    ///     patch (-19, 0) is drawn, and its east edge (u = 16 x 14 = 224) faces the hole, whose first column -18 is not
    ///     drawn: no vertex there takes level 2. Near miss: the inner boundary treated as an outer one.
    /// </summary>
    [Fact]
    public void Level1InnerBoundary_KeepsItsOwnLevel()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var drawn = TerrainClipmapRings.DrawnPatches(frame, 1);

        Assert.DoesNotContain(new TerrainClipmapPatch(1, 0, 0), drawn);
        Assert.DoesNotContain(new TerrainClipmapPatch(1, -18, 0), drawn);
        Assert.Contains(new TerrainClipmapPatch(1, -19, 0), drawn);
        Assert.All(EdgeTexels(frame, 1, -19, 0, Side.East),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, t.X, t.Y)));
    }

    /// <summary>
    ///     Level 4 takes no other level: the west edge of patch (-32, 0) and every boundary vertex of patch (30, 0)
    ///     stay at level 4, and no level follows it. Index 31 is never enumerated there (the first test). Near miss:
    ///     round one's rule (b) at level 4 (the west edge would take a level that does not exist).
    /// </summary>
    [Fact]
    public void Level4_TakesNoOtherLevel()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);

        Assert.All(EdgeTexels(frame, 4, -32, 0, Side.West),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(4, frame, t.X, t.Y)));
        Assert.All(BoundaryTexels(frame, 4, 30, 0),
            t => Assert.False(TerrainClipmapRings.TakesCoarserLevel(4, frame, t.X, t.Y)));
        Assert.Null(TerrainClipmapRings.NextDrawnLevel(frame, 4));
    }

    /// <summary>
    ///     The 1-D case of design 5.4 (EDGE row 9; v4_emulate.txt lines 2 and 3: "L0 ... x0,y0=(-448,-448)", "L1 ...
    ///     x0,y0=(-896,-1024) hole=(14, 45, ...)"): level 1's column 13 (index -19) ends at -896 + 14 x 32 = -448,
    ///     level 0's west edge, so level 0's west boundary meets level 1's hole edge; every level-0 vertex on it, at an
    ///     odd texel (v = 1) and an even one (v = 2), takes level 1. The value it then samples (the mean of the two
    ///     level-1 neighbors at an odd texel) is K2's sampler, not K1's. Near miss: level 0's west edge left at level 0
    ///     (the +x / +y-only rule).
    /// </summary>
    [Fact]
    public void OneDimensionalCase_Level0WestEdgeMeetsLevel1Hole()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var half = frame.Layout.HalfResolution(X);
        var originX = frame.TexelOrigin(0, X);
        var originY = frame.TexelOrigin(0, Y);

        Assert.Equal(-448, frame.WindowSamples(0, X).Start - half);
        Assert.Equal(-896, frame.WindowSamples(1, X).Start - half);
        Assert.Equal(-18.0, frame.Hole(1)!.Value.StartX);
        Assert.Equal(-448, frame.PatchSamples(1, X, -19).End - half);
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, originX, originY + 1));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, originX, originY + 2));
        Assert.False(TerrainClipmapRings.TakesCoarserLevel(0, frame, originX + 1, originY + 1));
        Assert.Equal(1, TerrainClipmapRings.NextDrawnLevel(frame, 0));
    }

    /// <summary>
    ///     A level-0 width of 2,048 (design 5.6, Ours): the counts of e3_aspect_and_w0.txt line 5 (16,384 / level 1 not
    ///     drawn / 3,072 / 3,072 / 2,945, total 25,473). Near miss: level 1 kept (3,072 more).
    /// </summary>
    [Fact]
    public void Level0Width2048_CountsTheWiderRings()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 2048);
        var counts = Enumerable.Range(0, 5).Select(level => TerrainClipmapRings.CountDrawn(frame, level)).ToArray();

        Assert.Equal(PatchesAtWidth2048, counts);
        Assert.Equal(25473, counts.Sum());
        Assert.Empty(TerrainClipmapRings.DrawnPatches(frame, 1));
    }

    /// <summary>
    ///     A level 0 of 2,048 texels (design 5.4 and 5.6, Ours) takes the next DRAWN level, 2, on its whole outer
    ///     boundary: west (u = 0), south (v = 0), east (u = 2,048) and north (v = 2,048), and on its own last column's
    ///     west edge (u = 2,032, rule a on patch 63). By hand: texel origin 16 x 4 + 12,864 - 1,024 = 11,904 on both
    ///     axes (world (11,904 - 12,864) x 32 = -30,720, d2 line 15). Not taken: u = 1,024 (the game's window side, an
    ///     interior line here) and u = 1,536 (the east edge of signed index 31, column 95). Near misses: the game's +x
    ///     / +y-only rule on a widened level 0 (west and south left at level 0); the outer boundary at the game's 1,024
    ///     texels; patch 31 taken literally.
    /// </summary>
    [Fact]
    public void Level0Width2048_WholeOuterBoundaryTakesLevel2()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 2048);
        var x0 = frame.TexelOrigin(0, X);
        var y0 = frame.TexelOrigin(0, Y);

        Assert.Equal(11904, x0);
        Assert.Equal(11904, y0);
        Assert.Equal(2, TerrainClipmapRings.NextDrawnLevel(frame, 0));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0, y0 + 1001));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 1001, y0));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 2048, y0 + 1001));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 1001, y0 + 2048));
        Assert.True(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 2032, y0 + 1001));
        Assert.False(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 1024, y0 + 1001));
        Assert.False(TerrainClipmapRings.TakesCoarserLevel(0, frame, x0 + 1536, y0 + 1001));
    }

    /// <summary>
    ///     The levels that follow each level: 1, 2, 3, 4 and none at the game's width; level 0 is followed by 4 at a
    ///     width of 8,192 (d2 line 5: kept [0, 4]); a level not drawn has none.
    /// </summary>
    [Fact]
    public void NextDrawnLevel_FollowsTheKeptLevels()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var game = TerrainClipmapFrame.AtCellCenter(layout, 0, 0);
        var wide = TerrainClipmapFrame.AtCellCenter(layout, 0, 0, 8192);

        Assert.Equal(1, TerrainClipmapRings.NextDrawnLevel(game, 0));
        Assert.Equal(3, TerrainClipmapRings.NextDrawnLevel(game, 2));
        Assert.Equal(4, TerrainClipmapRings.NextDrawnLevel(game, 3));
        Assert.Equal(4, TerrainClipmapRings.NextDrawnLevel(wide, 0));
        Assert.Null(TerrainClipmapRings.NextDrawnLevel(wide, 2));
    }

    /// <summary>
    ///     A vertex outside the level's window is no vertex of it (false); a level not drawn, a level outside 0 to 4
    ///     and a null frame are refused (near miss: a level-1 rule applied on a frame that does not draw level 1).
    /// </summary>
    [Fact]
    public void Arguments_OutsideTheWindowOrRefused()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var frame = TerrainClipmapFrame.AtCellCenter(layout, 0, 0);
        var wide = TerrainClipmapFrame.AtCellCenter(layout, 0, 0, 2048);
        var x0 = frame.TexelOrigin(1, X);
        var y0 = frame.TexelOrigin(1, Y);

        Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, x0 - 1, y0 + 8));
        Assert.False(TerrainClipmapRings.TakesCoarserLevel(1, frame, x0 + 8, y0 + 1025));
        Assert.Throws<ArgumentException>(() => TerrainClipmapRings.TakesCoarserLevel(1, wide, x0, y0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapRings.TakesCoarserLevel(5, frame, x0, y0));
        Assert.Throws<ArgumentNullException>(() => TerrainClipmapRings.TakesCoarserLevel(1, null!, x0, y0));
        Assert.Throws<ArgumentNullException>(() => TerrainClipmapRings.DrawnPatches(null!, 0));
    }

    /// <summary>The 17 absolute texels of one side of a patch.</summary>
    private static List<(int X, int Y)> EdgeTexels(TerrainClipmapFrame frame, int level, int patchX, int patchY,
        Side side)
    {
        var u0 = frame.TexelOrigin(level, X) + (16 * (patchX + 32));
        var v0 = frame.TexelOrigin(level, Y) + (16 * (patchY + 32));
        var texels = new List<(int X, int Y)>(17);
        for (var i = 0; i <= 16; i++)
        {
            texels.Add(side switch
            {
                Side.West => (u0, v0 + i),
                Side.East => (u0 + 16, v0 + i),
                Side.South => (u0 + i, v0),
                _ => (u0 + i, v0 + 16)
            });
        }

        return texels;
    }

    /// <summary>The 64 boundary texels of a patch (four sides of 17, corners once).</summary>
    private static List<(int X, int Y)> BoundaryTexels(TerrainClipmapFrame frame, int level, int patchX, int patchY)
    {
        return EdgeTexels(frame, level, patchX, patchY, Side.West)
            .Concat(EdgeTexels(frame, level, patchX, patchY, Side.East))
            .Concat(EdgeTexels(frame, level, patchX, patchY, Side.South))
            .Concat(EdgeTexels(frame, level, patchX, patchY, Side.North))
            .Distinct()
            .ToList();
    }

    /// <summary>The 15 x 15 interior texels of a patch.</summary>
    private static List<(int X, int Y)> InteriorTexels(TerrainClipmapFrame frame, int level, int patchX, int patchY)
    {
        var u0 = frame.TexelOrigin(level, X) + (16 * (patchX + 32));
        var v0 = frame.TexelOrigin(level, Y) + (16 * (patchY + 32));
        var texels = new List<(int X, int Y)>(225);
        for (var j = 1; j < 16; j++)
        {
            for (var i = 1; i < 16; i++)
            {
                texels.Add((u0 + i, v0 + j));
            }
        }

        return texels;
    }

    private enum Side
    {
        West,
        East,
        South,
        North
    }
}
