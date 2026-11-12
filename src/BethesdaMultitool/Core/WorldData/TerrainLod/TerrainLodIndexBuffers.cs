using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     The index buffers of a terrain LOD patch (FO76-TERRLOD 4.9): 128 x 128 quads over the 129 x 129 vertex grid of
///     <see cref="TerrainLodPatchKey" />, ordered CELL-MAJOR: cell row by cell row (south first), cell by cell (west to
///     east), then the quads of the cell row by row (south first), each west to east. A level-l patch has 1 &lt;&lt; l
///     cells a side and 128 &gt;&gt; l quads a cell side, so every cell is one contiguous range
///     (<see cref="CellRange" />), and cells consecutive in that order (within a row, or from the end of one row to the
///     start of the next) are one contiguous range: what lets <see cref="TerrainLodRingPlan.BuildRuns" /> merge them into
///     one draw (revision 2, S1).
///     <para>
///         Two buffers a level share that order. South-east to north-west (the default): each quad holds the triangles
///         <c>TerrainMeshBuilder.FillIndices</c> emits for <c>TerrainTriangleTopology.FixedSouthEastNorthWest</c>, BMT's
///         Fallout 76 topology (v00 v10 v01, v01 v10 v11; the game's own is unread, <c>TerrainSurfaceTopology.ForGame</c>).
///         South-west to north-east (revision 2a, R2-M1): the triangles of the same method's other branch (v00 v10 v11,
///         v00 v11 v01), used only for the two fold-rectangle corner cells (T5); BMT's own drawing choice for the fold,
///         not a claim about the game.
///     </para>
/// </summary>
internal static class TerrainLodIndexBuffers
{
    /// <summary>Quads along a patch side (the grid's 129 vertices less one).</summary>
    public const int QuadsPerPatchSide = TerrainLodPatchKey.GridSize - 1;

    /// <summary>Indices in one buffer: 128 x 128 quads, two triangles a quad (98,304).</summary>
    public const int IndexCount = QuadsPerPatchSide * QuadsPerPatchSide * 6;

    /// <summary>The quads along one cell side at a BTD level: 128 &gt;&gt; level (64, 32, 16, 8 for levels 1 to 4).</summary>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <returns>The quads a cell side.</returns>
    public static int QuadsPerCellSide(int btdLevel)
    {
        ThrowIfNotPatchLevel(btdLevel);
        return QuadsPerPatchSide >> btdLevel;
    }

    /// <summary>The indices of one cell at a BTD level: 6 x (128 &gt;&gt; level)² (24,576, 6,144, 1,536, 384).</summary>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <returns>The indices a cell.</returns>
    public static int IndicesPerCell(int btdLevel)
    {
        var quads = QuadsPerCellSide(btdLevel);
        return quads * quads * 6;
    }

    /// <summary>
    ///     Builds one cell-major index buffer for a patch of BTD level <paramref name="btdLevel" />.
    /// </summary>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <param name="southwestNortheast">
    ///     False: every quad split south-east to north-west (v00 v10 v01, v01 v10 v11). True: every quad split south-west to
    ///     north-east (v00 v10 v11, v00 v11 v01), for the fold rectangle's SW and NE corner cells only (T5, R2-M1).
    /// </param>
    /// <returns><see cref="IndexCount" /> indices into the patch's row-major 129 x 129 vertices.</returns>
    public static ushort[] BuildCellMajor(int btdLevel, bool southwestNortheast)
    {
        var quadsPerCell = QuadsPerCellSide(btdLevel);
        var cells = 1 << btdLevel;
        const int n = TerrainLodPatchKey.GridSize;
        var indices = new ushort[IndexCount];
        var k = 0;
        for (var cellRow = 0; cellRow < cells; cellRow++)
        {
            for (var cellColumn = 0; cellColumn < cells; cellColumn++)
            {
                var jStart = cellRow * quadsPerCell;
                var iStart = cellColumn * quadsPerCell;
                for (var j = jStart; j < jStart + quadsPerCell; j++)
                {
                    for (var i = iStart; i < iStart + quadsPerCell; i++)
                    {
                        var v00 = (ushort)(j * n + i);
                        var v10 = (ushort)(j * n + i + 1);
                        var v01 = (ushort)((j + 1) * n + i);
                        var v11 = (ushort)((j + 1) * n + i + 1);
                        if (southwestNortheast)
                        {
                            indices[k++] = v00;
                            indices[k++] = v10;
                            indices[k++] = v11;
                            indices[k++] = v00;
                            indices[k++] = v11;
                            indices[k++] = v01;
                        }
                        else
                        {
                            indices[k++] = v00;
                            indices[k++] = v10;
                            indices[k++] = v01;
                            indices[k++] = v01;
                            indices[k++] = v10;
                            indices[k++] = v11;
                        }
                    }
                }
            }
        }

        return indices;
    }

    /// <summary>
    ///     The index range of one cell of a patch, the same in both buffers of a level.
    /// </summary>
    /// <param name="btdLevel">The patch's BTD level, 1 to 4.</param>
    /// <param name="cellX">The cell's column inside the patch, 0 (west) to (1 &lt;&lt; level) - 1.</param>
    /// <param name="cellY">The cell's row inside the patch, 0 (south) to (1 &lt;&lt; level) - 1.</param>
    /// <returns>The first index and the index count of the cell.</returns>
    public static (int Start, int Count) CellRange(int btdLevel, int cellX, int cellY)
    {
        var perCell = IndicesPerCell(btdLevel);
        var cells = 1 << btdLevel;
        if ((uint)cellX >= (uint)cells || (uint)cellY >= (uint)cells)
        {
            throw new ArgumentOutOfRangeException(cellX < 0 || cellX >= cells ? nameof(cellX) : nameof(cellY),
                string.Create(CultureInfo.InvariantCulture,
                    $"cell ({cellX}, {cellY}) is outside a level {btdLevel} patch of {cells} x {cells} cells"));
        }

        return ((cellY * cells + cellX) * perCell, perCell);
    }

    private static void ThrowIfNotPatchLevel(int btdLevel)
    {
        if (btdLevel < TerrainLodPatchKey.FinestBtdLevel || btdLevel > TerrainLodPatchKey.CoarsestBtdLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(btdLevel), btdLevel,
                string.Create(CultureInfo.InvariantCulture,
                    $"a terrain LOD patch reads BTD levels {TerrainLodPatchKey.FinestBtdLevel} to {TerrainLodPatchKey.CoarsestBtdLevel}"));
        }
    }
}
