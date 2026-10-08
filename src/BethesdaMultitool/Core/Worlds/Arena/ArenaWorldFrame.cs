using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The one frame an Arena world document's map and scene share, so a focus moves between the 2D and 3D views
///     (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The scene document is the Arena scene readers' frame (<see cref="ArenaSceneUnits" />): native units,
///         128 per voxel, +X east, +Y up, +Z south. Voxel (c, r) spans X from 128 (W - 1 - c) to 128 (W - c) and Z from 128 r to
///         128 (r + 1). Read from the executable (<c>docs/formats/arena-orientation-20261007.md</c>): MIF column = x &gt;&gt; 7
///         runs EAST to WEST and row = z &gt;&gt; 7 runs NORTH to SOUTH, so column 0 is the east edge and row 0 the north edge.
///     </para>
///     <para>
///         <b>Map.</b> Map units are the same native units. Map +X is world +X (east, screen right) and map +Y is world +Z
///         (south, screen down: a map rectangle's Y is its top edge), with the origin at world (0, 0, 0):
///         <c>MapCoordinateSpace(documentId, null, Units, (0, 0, 0), (1, 0, 0), (0, 0, 1))</c>. A map point (x, y) is the
///         world point (x, 0, y), so voxel (c, r) covers the map rectangle
///         <c>(128 (W - 1 - c), 128 r, 128, 128)</c>: north up and east right, column 0 at the RIGHT edge and row 0 at the
///         top, as the game's automap draws it (0000:2F6D: screen x = 25 + 3 (A + 59 - column), screen y = 40 + 3 (row - B)).
///         The map plane's normal, cross(vertical, horizontal), is +Y, world up.
///     </para>
///     <para>
///         <b>Grid.</b> <see cref="MapGrid" /> numbers columns toward map +X and has no column inversion, so a grid cell's
///         column is <c>W - 1 - c</c>, the voxel's distance from the WEST edge, not the game's column; its rows are the game's.
///         <see cref="ToVoxel" /> and <see cref="ToGridCell" /> convert, and the grid carries no labels until Shared can
///         invert columns (<c>shared-contract-gaps.md</c>).
///     </para>
///     <para>
///         <b>Heading.</b> 512 steps per turn; 0 faces south, 0x80 west, 0x100 north and 0x180 east, increasing clockwise
///         seen from above (movement 0000:F8E1 adds (sin h, cos h) to the native (x, z), whose x runs west; the compass
///         0000:4D7C). In the document a heading faces (-sin h, 0, cos h).
///     </para>
/// </remarks>
internal static class ArenaWorldFrame
{
    /// <summary>The map-unit identifier: Arena's native positional unit, 128 per voxel.</summary>
    public const string Units = "arena.native-unit";

    /// <summary>Native units per voxel (<see cref="ArenaSceneUnits.NativeUnitsPerVoxel" />).</summary>
    public const float UnitsPerVoxel = ArenaSceneUnits.NativeUnitsPerVoxel;

    /// <summary>Heading steps per turn.</summary>
    public const int HeadingsPerTurn = 512;

    /// <summary>The heading that faces north (the compass reads N at 0x100).</summary>
    public const int NorthHeading = 0x100;

    /// <summary>World up: +Y.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The coordinate space of one document, shared by its map and its scene.</summary>
    /// <param name="documentId">The document identity, which is the world identity.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string documentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return new MapCoordinateSpace(documentId, null, Units, Vector3.Zero, Vector3.UnitX, Vector3.UnitZ);
    }

    /// <summary>The map rectangle of a whole level.</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The rectangle (0, 0, 128 W, 128 D).</returns>
    public static MapRectangle Bounds(int width, int depth)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depth);
        return new MapRectangle(0, 0, (double)UnitsPerVoxel * width, (double)UnitsPerVoxel * depth);
    }

    /// <summary>The map rectangle one voxel covers.</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="column">The voxel column (0 is the east edge).</param>
    /// <param name="row">The voxel row (0 is the north edge).</param>
    /// <returns>The rectangle (128 (W - 1 - c), 128 r, 128, 128).</returns>
    public static MapRectangle VoxelBounds(int width, int column, int row)
    {
        return new MapRectangle((double)UnitsPerVoxel * (width - 1 - column), (double)UnitsPerVoxel * row,
            UnitsPerVoxel, UnitsPerVoxel);
    }

    /// <summary>The map point at a voxel's center (<see cref="ArenaSceneUnits.VoxelCenter" />).</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>The point (128 (W - c - 1/2), 128 (r + 1/2)).</returns>
    public static MapPoint VoxelCenter(int width, int column, int row)
    {
        var center = ArenaSceneUnits.VoxelCenter(width, column, row);
        return new MapPoint(center.X, center.Z);
    }

    /// <summary>The map point of a native A.EXE position (<see cref="ArenaSceneUnits.FromNative" />).</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="x">The native x (west).</param>
    /// <param name="z">The native z (south).</param>
    /// <returns>The point (128 W - x, z).</returns>
    public static MapPoint FromNative(int width, int x, int z)
    {
        var point = ArenaSceneUnits.FromNative(width, x, 0, z);
        return new MapPoint(point.X, point.Z);
    }

    /// <summary>The voxel grid: one cell per voxel, rows as the game numbers them, no labels (see the type remarks).</summary>
    /// <returns>The grid.</returns>
    public static MapGrid Grid()
    {
        return new MapGrid(new MapPoint(0, 0), UnitsPerVoxel, UnitsPerVoxel, invertRows: false,
            labelMinimumScale: double.PositiveInfinity);
    }

    /// <summary>The game's voxel of a grid cell: column W - 1 - cell column, row cell row.</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="cell">A cell of <see cref="Grid" />.</param>
    /// <returns>The voxel column and row.</returns>
    public static (int Column, int Row) ToVoxel(int width, MapGridCell cell)
    {
        return (width - 1 - cell.Column, cell.Row);
    }

    /// <summary>The grid cell of a voxel (the inverse of <see cref="ToVoxel" />).</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>The cell.</returns>
    public static MapGridCell ToGridCell(int width, int column, int row)
    {
        return new MapGridCell(width - 1 - column, row);
    }

    /// <summary>The voxel under a document (or map) position, or false outside the level.</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <param name="x">The document X (map X).</param>
    /// <param name="z">The document Z (map Y).</param>
    /// <param name="column">The voxel column on success.</param>
    /// <param name="row">The voxel row on success.</param>
    /// <returns>True when the position lies on the level.</returns>
    public static bool TryGetVoxel(int width, int depth, double x, double z, out int column, out int row)
    {
        column = -1;
        row = -1;
        if (!double.IsFinite(x) || !double.IsFinite(z))
        {
            return false;
        }

        var gridColumn = Math.Floor(x / UnitsPerVoxel);
        var gridRow = Math.Floor(z / UnitsPerVoxel);
        if (gridColumn < 0 || gridRow < 0 || gridColumn >= width || gridRow >= depth)
        {
            return false;
        }

        column = width - 1 - (int)gridColumn;
        row = (int)gridRow;
        return true;
    }

    /// <summary>The document direction a heading faces: (-sin h, 0, cos h) with h = 2 pi heading / 512.</summary>
    /// <param name="heading">The heading; only its low nine bits count, as in the game.</param>
    /// <returns>The unit forward direction.</returns>
    public static Vector3 HeadingForward(int heading)
    {
        var angle = 2 * Math.PI * (heading & (HeadingsPerTurn - 1)) / HeadingsPerTurn;
        return new Vector3((float)-Math.Sin(angle), 0f, (float)Math.Cos(angle));
    }
}
