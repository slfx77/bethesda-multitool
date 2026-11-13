using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     The cells a terrain file covers, inclusive on both ends: the cells the header names (Read-3P, <c>BtdFile</c>: the
///     SW and NE corner cells of the header; Appalachia.btd -100 to 100 on both axes, Measured). Under the game's origin
///     (cell c at file sample res/2 + 128c) Appalachia's file holds the east half of cell -101 and the west half of cell
///     100 at its edges. Terrain LOD exists wherever the BTD does (T1: no
///     "present" set), and nothing outside it is drawn (T6).
/// </summary>
/// <param name="CellMinX">The south-west corner cell X.</param>
/// <param name="CellMinY">The south-west corner cell Y.</param>
/// <param name="CellMaxX">The north-east corner cell X (inclusive).</param>
/// <param name="CellMaxY">The north-east corner cell Y (inclusive).</param>
internal readonly record struct TerrainLodExtent(int CellMinX, int CellMinY, int CellMaxX, int CellMaxY)
{
    /// <summary>The extent a terrain file's header states.</summary>
    /// <param name="btd">An open terrain file.</param>
    /// <returns>(CellMinX, CellMinY, CellMaxX, CellMaxY) of the file.</returns>
    public static TerrainLodExtent FromBtd(BtdFile btd)
    {
        ArgumentNullException.ThrowIfNull(btd);
        return new TerrainLodExtent(btd.CellMinX, btd.CellMinY, btd.CellMaxX, btd.CellMaxY);
    }

    /// <summary>True when the cell lies inside the extent (inclusive bounds).</summary>
    /// <param name="x">The cell X.</param>
    /// <param name="y">The cell Y.</param>
    /// <returns>True for a cell the file holds.</returns>
    public bool Contains(int x, int y)
    {
        return x >= CellMinX && x <= CellMaxX && y >= CellMinY && y <= CellMaxY;
    }

    /// <summary>
    ///     True when the node's square (cells X to X + L - 1 by Y to Y + L - 1) shares at least one cell with the extent:
    ///     T1's last clause, a node is selected only when its square meets the BTD.
    /// </summary>
    /// <param name="node">A quadtree node.</param>
    /// <returns>True when the node holds an in-file cell.</returns>
    public bool Intersects(ObjectLodBlockKey node)
    {
        return node.Level > 0 && node.X <= CellMaxX && (long)node.X + node.Level - 1 >= CellMinX &&
               node.Y <= CellMaxY && (long)node.Y + node.Level - 1 >= CellMinY;
    }
}
