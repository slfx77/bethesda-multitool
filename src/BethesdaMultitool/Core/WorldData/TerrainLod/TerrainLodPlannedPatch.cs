namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     One patch the ring plan draws (FO76-TERRLOD T3: it holds a ring cell or touches the cut), with its in-BTD cells in
///     the cell-major order of <see cref="TerrainLodIndexBuffers" /> (cell rows south first, each west to east). Cells
///     outside the BTD are not listed and are never drawn (T6). Built by <see cref="TerrainLodRingPlan.Build" />.
/// </summary>
internal sealed class TerrainLodPlannedPatch
{
    /// <summary>Creates a planned patch.</summary>
    /// <param name="key">The patch.</param>
    /// <param name="inBtdCells">Its in-BTD cells, cell-major (rows south first, west to east).</param>
    /// <param name="ringCellCount">Its in-BTD cells without a full-resolution cell (T3 ring cells).</param>
    /// <param name="coveredCellCount">Its in-BTD cells with one (admitted and given a full-resolution cell).</param>
    /// <param name="touchesCut">True when one of its covered cells is edge-adjacent to a ring cell.</param>
    public TerrainLodPlannedPatch(TerrainLodPatchKey key, IReadOnlyList<(int X, int Y)> inBtdCells, int ringCellCount,
        int coveredCellCount, bool touchesCut)
    {
        ArgumentNullException.ThrowIfNull(inBtdCells);
        Key = key;
        InBtdCells = inBtdCells;
        RingCellCount = ringCellCount;
        CoveredCellCount = coveredCellCount;
        TouchesCut = touchesCut;
    }

    /// <summary>The patch.</summary>
    public TerrainLodPatchKey Key { get; }

    /// <summary>The patch's in-BTD cells in cell-major order (rows south first, west to east).</summary>
    public IReadOnlyList<(int X, int Y)> InBtdCells { get; }

    /// <summary>The patch's ring cells: in the BTD, without a full-resolution cell this frame (T3).</summary>
    public int RingCellCount { get; }

    /// <summary>
    ///     The patch's covered cells: in the BTD, admitted, with a full-resolution cell. These are the cells the CLI
    ///     reports as folded (it takes every covered cell as resident); the renderer folds only the resident ones.
    /// </summary>
    public int CoveredCellCount { get; }

    /// <summary>True when a covered cell of the patch is edge-adjacent to a ring cell (T3: the patch carries the cut).</summary>
    public bool TouchesCut { get; }

    /// <summary>
    ///     The triangles the patch draws: every in-BTD cell, folded or not (T6), at (128 &gt;&gt; level)² quads a cell and
    ///     two triangles a quad.
    /// </summary>
    public long TriangleCount
    {
        get
        {
            long quadsPerSide = (TerrainLodPatchKey.GridSize - 1) >> Key.BtdLevel;
            return InBtdCells.Count * quadsPerSide * quadsPerSide * 2;
        }
    }
}
