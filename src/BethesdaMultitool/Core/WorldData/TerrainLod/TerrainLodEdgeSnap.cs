using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     The seam rule between terrain LOD patches (FO76-TERRLOD T4, SA-3; BMT's own, watertight and static). Neighboring
///     patches differ in level by up to 4x (Measured, <c>balance.txt</c>), so every patch's boundary rows and columns
///     are snapped at build time to the straight line between their level-4 lattice points (every 512 units at a
///     4,096-unit cell). BTD levels are nested (level l is level 0 every 2^l samples, Read-3P) and every patch origin is
///     a cell corner, so the level-4 lattice points of a border are exact samples that every level holds at the same
///     world positions, and two patches of any levels meet on identical heights at every shared position. Past the BTD's
///     east and north edges this holds because <see cref="TerrainLodPatchBuilder" /> gives every level the same sample
///     there (the last level-4 lattice sample, cells x 128 - 16; review RULE-1 and T1 of the staged package), so the
///     lattice vertices on the edge line agree across levels; a per-level clamp would break it there.
///     <para>
///         Interior vertices keep their own level. The cost is that a patch border shows the level-4 profile (Measured,
///         96-cell sample: edge error mean 11.2, max 978 units, <c>levels.txt</c>), and where a coarser patch's edge
///         meets a finer patch's extra border vertices the junction can rasterize with occasional single-pixel sparkle
///         (T-junctions, revision 2a R2-N5).
///     </para>
/// </summary>
internal static class TerrainLodEdgeSnap
{
    /// <summary>The level whose lattice every patch border follows (the coarsest a BTD stores).</summary>
    public const int LatticeLevel = TerrainLodPatchKey.CoarsestBtdLevel;

    private const int GridSize = TerrainLodPatchKey.GridSize;

    private const int Last = GridSize - 1;

    /// <summary>
    ///     The level-4 lattice step along a border of a level-<paramref name="btdLevel" /> patch, in patch vertices:
    ///     1 &lt;&lt; (4 - level), so 8, 4, 2 and 1 for levels 1 to 4.
    /// </summary>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not a terrain LOD patch level.</exception>
    public static int LatticeStep(int btdLevel)
    {
        if (btdLevel < TerrainLodPatchKey.FinestBtdLevel || btdLevel > TerrainLodPatchKey.CoarsestBtdLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(btdLevel), btdLevel,
                string.Create(CultureInfo.InvariantCulture,
                    $"a terrain LOD patch reads BTD levels {TerrainLodPatchKey.FinestBtdLevel} to {TerrainLodPatchKey.CoarsestBtdLevel}"));
        }

        return 1 << (LatticeLevel - btdLevel);
    }

    /// <summary>
    ///     Snaps the four borders of one patch's heights in place: on row 0, row 128, column 0 and column 128, every vertex
    ///     whose index along that border is not a multiple of <see cref="LatticeStep" /> takes
    ///     <c>a + (b - a) x (m / s)</c> of the two lattice vertices around it (m its offset from the first, s the step).
    ///     Lattice vertices, the four corners among them, are never changed, so the in-place order does not matter. The
    ///     fraction m / s is a dyadic number held exactly in float32, so two patches of different levels compute every
    ///     shared border position from the same two heights with the same fraction and get the same bits. A no-op at
    ///     level 4.
    /// </summary>
    /// <param name="heights129">The patch heights, 129 x 129, row-major, row 0 south (index j x 129 + i).</param>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not a terrain LOD patch level.</exception>
    /// <exception cref="ArgumentException">The span does not hold 129 x 129 heights.</exception>
    public static void Snap(Span<float> heights129, int btdLevel)
    {
        var step = LatticeStep(btdLevel);
        if (heights129.Length != GridSize * GridSize)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"a terrain LOD patch holds {GridSize * GridSize} heights, not {heights129.Length}"),
                nameof(heights129));
        }

        if (step == 1)
        {
            return;
        }

        for (var k = 1; k < Last; k++)
        {
            var offset = k % step;
            if (offset == 0)
            {
                continue;
            }

            var first = k - offset;
            var second = first + step;
            var fraction = offset / (float)step;

            heights129[k] = Lerp(heights129[first], heights129[second], fraction);
            heights129[Last * GridSize + k] = Lerp(
                heights129[Last * GridSize + first], heights129[Last * GridSize + second], fraction);
            heights129[k * GridSize] = Lerp(heights129[first * GridSize], heights129[second * GridSize], fraction);
            heights129[k * GridSize + Last] = Lerp(
                heights129[first * GridSize + Last], heights129[second * GridSize + Last], fraction);
        }
    }

    /// <summary>The one interpolation both sides of a seam use: <c>a + (b - a) x t</c>.</summary>
    /// <param name="a">The height at the first lattice vertex.</param>
    /// <param name="b">The height at the second lattice vertex.</param>
    /// <param name="t">The fraction, 0 to 1.</param>
    /// <returns>The interpolated height.</returns>
    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }
}
