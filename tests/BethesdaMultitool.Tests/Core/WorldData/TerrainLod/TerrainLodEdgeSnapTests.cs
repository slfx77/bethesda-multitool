using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The patch seam rule (FO76-TERRLOD T4, 4.8, SA-3): every patch border follows the straight line between its level-4
///     lattice points, so patches of different levels meet without a crack. The direct tests snap a hand-made curved
///     grid, f(i, j) = i² + 3 j², whose borders are not straight anywhere; the patch tests use
///     <see cref="SyntheticFallout76Btd" />, whose bump is centered on the border y 512 shared by P2 = (2, -8, -8), P3 =
///     (3, -8, -4) and P4 = (4, -8, -4) (heights -700 + raw / 2, exact).
/// </summary>
public sealed class TerrainLodEdgeSnapTests
{
    private const int N = 129;

    /// <summary>
    ///     At level l the lattice step is 1 &lt;&lt; (4 - l) vertices: 8, 4, 2 at levels 1, 2, 3. Every non-lattice border
    ///     vertex becomes a + (b - a) x m / s of the lattice vertices around it, on all four borders; lattice vertices and
    ///     the interior keep f. Hand values: level 2, row 0, i 1: 0 + 16 x 1/4 = 4 (f = 1); level 3, row 0, i 1:
    ///     0 + 4 x 1/2 = 2; level 1, row 0, i 3: 0 + 64 x 3/8 = 24 (f = 9); level 2, column 0, j 1: 0 + 48 x 1/4 = 12
    ///     (f = 3); level 2, row 128, i 5: f(4, 128) + (f(8, 128) - f(4, 128)) / 4 = 49,168 + 12 = 49,180 (f = 49,177);
    ///     level 2, column 128, j 2: 16,384 + 48 / 2 = 16,408 (f = 16,396). Near misses: the step 1 &lt;&lt; l (2 at
    ///     level 1 and 8 at level 3 instead of 8 and 2; at level 2 both are 4, so the level-1 and level-3 rows catch it), a
    ///     snap of row 0 only, or a snapped interior.
    /// </summary>
    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 4)]
    [InlineData(3, 2)]
    public void Snap_PutsEveryBorderVertexOnTheLevel4Line(int level, int step)
    {
        Assert.Equal(step, TerrainLodEdgeSnap.LatticeStep(level));
        var heights = Curved();
        TerrainLodEdgeSnap.Snap(heights, level);

        for (var k = 0; k < N; k++)
        {
            var first = k - k % step;
            var second = Math.Min(first + step, N - 1);
            var t = (k % step) / (float)step;
            Assert.Equal(Expected(F(first, 0), F(second, 0), t), heights[k]);
            Assert.Equal(Expected(F(first, 128), F(second, 128), t), heights[128 * N + k]);
            Assert.Equal(Expected(F(0, first), F(0, second), t), heights[k * N]);
            Assert.Equal(Expected(F(128, first), F(128, second), t), heights[k * N + 128]);
        }

        for (var j = 1; j < N - 1; j++)
        {
            for (var i = 1; i < N - 1; i++)
            {
                Assert.Equal(F(i, j), heights[j * N + i]);
            }
        }

        switch (level)
        {
            case 1:
                Assert.Equal(24f, heights[3]);
                break;
            case 2:
                Assert.Equal(4f, heights[1]);
                Assert.Equal(12f, heights[1 * N]);
                Assert.Equal(49_180f, heights[128 * N + 5]);
                Assert.Equal(16_408f, heights[2 * N + 128]);
                break;
            default:
                Assert.Equal(2f, heights[1]);
                break;
        }
    }

    /// <summary>At level 4 every border vertex is a lattice vertex: nothing changes.</summary>
    [Fact]
    public void Snap_LeavesLevel4Untouched()
    {
        var heights = Curved();
        TerrainLodEdgeSnap.Snap(heights, 4);
        Assert.Equal(Curved(), heights);
        Assert.Equal(1, TerrainLodEdgeSnap.LatticeStep(4));
    }

    /// <summary>Levels 0 and 5 and a span that is not 129 x 129 are refused.</summary>
    [Fact]
    public void Snap_RefusesLevelsAndSizesOutsideAPatch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodEdgeSnap.Snap(Curved(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodEdgeSnap.Snap(Curved(), 5));
        Assert.Throws<ArgumentException>(() => TerrainLodEdgeSnap.Snap(new float[N * (N - 1)], 2));
    }

    /// <summary>
    ///     Built patches meet: P2's north row (x 0 to 512 every 4) against P3's south row (every 8) and P4's (every 16).
    ///     Where both have a vertex the heights are bit-identical (same lattice heights, same dyadic fraction); between
    ///     the coarser patch's vertices the finer vertex lies on the coarser edge. Hand values at x 132 (P2 vertex 33): the
    ///     level-4 line from (128, 512) raw 60,198 (height 29,399) to (144, 512) raw 60,790 (29,695) gives 29,399 +
    ///     296 / 4 = 29,473. Near miss (the control): unsnapped, P2's own sample there (raw 60,533: bump r² 16, 3,937;
    ///     height 29,566.5) stands 31 units above P3's unsnapped edge, the midpoint of (128, 512) and (136, 512) (raw
    ///     60,744, 29,672): 29,535.5. P2's interior keeps its own samples.
    /// </summary>
    [Fact]
    public void SnappedBordersOfDifferentLevelsMeet()
    {
        var p2 = TerrainLodPatchBuilderTests.BuildPatch(2, -8, -8);
        var p3 = TerrainLodPatchBuilderTests.BuildPatch(3, -8, -4);
        var p4 = TerrainLodPatchBuilderTests.BuildPatch(4, -8, -4);

        AssertMeets(p2, p3, 2);
        AssertMeets(p2, p4, 4);

        Assert.Equal(29_473f, p2.Vertices[128 * N + 33].Height);
        Assert.Equal(29_399f, p3.Vertices[16].Height);
        Assert.Equal(29_547f, p3.Vertices[17].Height); // 29,399 + 296 / 2

        // Control: without the snap the same border has a 31-unit crack over the bump.
        var ownSample = SyntheticFallout76Btd.Height(p2.RawHeights[128 * N + 33]);
        var coarseEdge = (SyntheticFallout76Btd.Height(p3.RawHeights[16]) +
                          SyntheticFallout76Btd.Height(p3.RawHeights[17])) / 2f;
        Assert.Equal(29_566.5f, ownSample);
        Assert.Equal(29_535.5f, coarseEdge);
        Assert.Equal(31f, ownSample - coarseEdge);

        for (var j = 1; j < N - 1; j++)
        {
            for (var i = 1; i < N - 1; i++)
            {
                Assert.Equal(SyntheticFallout76Btd.Height(p2.RawHeights[j * N + i]), p2.Vertices[j * N + i].Height);
            }
        }
    }

    /// <summary>
    ///     Borders that reach the BTD's east or north edge (sample 2,048 of the synthetic file) meet too (review RULE-1
    ///     and T1 of the staged package). Every level reads the same sample there, the last level-4 lattice sample 2,032.
    ///     <list type="bullet">
    ///         <item>
    ///             East edge: PE2 = (2, 4, -8) (x 1,536 to 2,048 every 4, y 0 to 512) row 128 against PE3 = (3, 0, -4)
    ///             (x 1,024 to 2,048 every 8, y 512 up) row 0, from PE3 vertex 64 on. The shared vertex at x 2,048 (PE2
    ///             vertex 128, PE3 vertex 128, the NE corner of in-BTD cell (7, -5)) reads (2,032, 512): 75,184 + 51,712 =
    ///             126,896 - 65,536 = 61,360, height 29,980. The per-level clamp read (2,044, 512) raw 61,804 (30,202)
    ///             against (2,040, 512) raw 61,656 (30,128): 74 units apart.
    ///         </item>
    ///         <item>
    ///             North edge: PN2 = (2, -8, 4) (x 0 to 512, y 1,536 to 2,048 every 4) column 128 against PN3 = (3, -4, 0)
    ///             (x 512 up, y 1,024 to 2,048 every 8) column 0, from PN3 vertex 64 on. The shared vertex at y 2,048 (the
    ///             NE corner of in-BTD cell (-5, 7)) reads (512, 2,032): 18,944 + 205,232 = 224,176 - 196,608 = 27,568,
    ///             height 13,084. The per-level clamp read (512, 2,044) raw 28,780 (13,690) against (512, 2,040) raw
    ///             28,376 (13,488): 202 units apart.
    ///         </item>
    ///     </list>
    ///     Near miss: the per-level clamp to 2,048 - 2^l fails the exact equality at the edge vertex and the lines of the
    ///     last 16 samples. The bump is far from both borders (heights -700 + raw / 2, exact).
    /// </summary>
    [Fact]
    public void SnappedBordersMeetAtTheBtdsEastAndNorthEdges()
    {
        var eastFine = TerrainLodPatchBuilderTests.BuildPatch(2, 4, -8);
        var eastCoarse = TerrainLodPatchBuilderTests.BuildPatch(3, 0, -4);
        AssertLineMeets(Row(eastFine, 128, 0), Row(eastCoarse, 0, 64), 2);
        Assert.Equal(29_980f, eastFine.Vertices[128 * N + 128].Height);
        Assert.Equal(29_980f, eastCoarse.Vertices[128].Height);

        var northFine = TerrainLodPatchBuilderTests.BuildPatch(2, -8, 4);
        var northCoarse = TerrainLodPatchBuilderTests.BuildPatch(3, -4, 0);
        AssertLineMeets(Column(northFine, 128, 0), Column(northCoarse, 0, 64), 2);
        Assert.Equal(13_084f, northFine.Vertices[128 * N + 128].Height);
        Assert.Equal(13_084f, northCoarse.Vertices[128 * N].Height);
    }

    /// <summary>
    ///     The finer patch's north row against the coarser patch's south row, <paramref name="ratio" /> finer vertices to
    ///     one coarser step: exact equality at shared positions, the coarser edge's linear value (to 1/1,000 of a unit)
    ///     between them.
    /// </summary>
    private static void AssertMeets(TerrainLodPatch finer, TerrainLodPatch coarser, int ratio)
    {
        AssertLineMeets(Row(finer, 128, 0), Row(coarser, 0, 0), ratio);
    }

    /// <summary>
    ///     A finer border line of 129 heights against the coarser line over the same stretch, <paramref name="ratio" />
    ///     finer vertices to one coarser step: exact equality at shared positions, the coarser edge's linear value (to
    ///     1/1,000 of a unit) between them.
    /// </summary>
    private static void AssertLineMeets(float[] fine, float[] coarse, int ratio)
    {
        for (var i = 0; i < fine.Length; i++)
        {
            var offset = i % ratio;
            var a = coarse[i / ratio];
            if (offset == 0)
            {
                Assert.True(a == fine[i], $"shared vertex {i}: finer {fine[i]} against coarser {a}");
                continue;
            }

            var b = coarse[i / ratio + 1];
            var onEdge = a + (b - a) * offset / ratio;
            Assert.True(MathF.Abs(onEdge - fine[i]) < 1e-3f,
                $"finer vertex {i}: {fine[i]} against the coarser edge {onEdge}");
        }
    }

    /// <summary>Heights of row <paramref name="j" /> from vertex <paramref name="from" /> to 128.</summary>
    private static float[] Row(TerrainLodPatch patch, int j, int from)
    {
        var line = new float[N - from];
        for (var i = from; i < N; i++)
        {
            line[i - from] = patch.Vertices[j * N + i].Height;
        }

        return line;
    }

    /// <summary>Heights of column <paramref name="i" /> from vertex <paramref name="from" /> to 128.</summary>
    private static float[] Column(TerrainLodPatch patch, int i, int from)
    {
        var line = new float[N - from];
        for (var j = from; j < N; j++)
        {
            line[j - from] = patch.Vertices[j * N + i].Height;
        }

        return line;
    }

    private static float F(int i, int j)
    {
        return i * i + 3 * j * j;
    }

    private static float Expected(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    private static float[] Curved()
    {
        var heights = new float[N * N];
        for (var j = 0; j < N; j++)
        {
            for (var i = 0; i < N; i++)
            {
                heights[j * N + i] = F(i, j);
            }
        }

        return heights;
    }
}
