using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The frame a Daggerfall exterior's map document and scene document share (one per location), so a focus moves between
///     its 2D and 3D views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Engine.</b> FALL.EXE's native frame (+X east, +Y down, +Z north, block units; RE-30 and its verifier: +Z north
///         and +X east, up and right on the game's own map images) with the location's origin (X, Z) (the record header's
///         int32s at +7 and +15) subtracted: a block at grid (column, row) covers x in [4,096 column, 4,096 (column + 1)] and
///         z in [4,096 row, 4,096 (row + 1)], row 0 the southern edge (<see cref="DaggerfallExteriorLayout" />).
///     </para>
///     <para>
///         <b>Scene.</b> The RMB scene reader's location frame (<see cref="DaggerfallRmbSceneUnits" />, the frame its
///         <c>ReadLocation</c> composes in): native units (256 a block unit) under Q = diag(1, -1, -1), the engine point
///         (x, y, z) at document 256 (x, -y, 4,096 - z), so +X east, +Y up and -Z north. A block read alone lies at grid
///         (0, 0); the block at (column, row) is that document translated by
///         <see cref="DaggerfallRmbSceneUnits.BlockOffset" /> = 256 (4,096 column, 0, -4,096 row) (<see cref="BlockTransform" />),
///         exactly the reader's own composition.
///     </para>
///     <para>
///         <b>Map.</b> Block units (<see cref="DaggerfallWorldFrame.BlockUnits" />): map (x, y) = (x, 4,096 - z) of the
///         engine point, so <c>MapCoordinateSpace(exterior, null, BlockUnits, (0, 0, 0), (256, 0, 0), (0, 0, 256))</c> maps
///         map (x, y) to document (256 x, 0, 256 y), the scene's ground-plane point, and the plane normal
///         cross(vertical, horizontal) is +Y, world up. Map +X is east and map up (-Y) is north, as on the game's own maps;
///         FALL.EXE displays its native frame right-handed (RE-26), so this top view is not mirrored. Block (column, row)
///         is the map square (4,096 column, -4,096 row, 4,096, 4,096); the grid's cells carry the game's own (column, row)
///         (<see cref="Grid" />, origin (0, 4,096), rows inverted so row 0 sits at the bottom). The composed automap, 64
///         block units a pixel, covers (0, 4,096 - 4,096 h, 4,096 w, 4,096 h) with image row 0 at the north edge
///         (<see cref="AutomapBounds" />).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorFrame
{
    /// <summary>The side of an RMB block in block units.</summary>
    public const int BlockSide = DaggerfallExteriorLayout.BlockSide;

    /// <summary>Automap pixels on a block side.</summary>
    public const int AutomapSize = DaggerfallRmbBlock.AutoMapSize;

    /// <summary>Block units an automap pixel covers.</summary>
    public const int UnitsPerAutomapPixel = BlockSide / AutomapSize;

    /// <summary>Document (native) units per block unit.</summary>
    public const float NativeUnitsPerBlockUnit = DaggerfallSceneUnits.NativeUnitsPerBlockUnit;

    /// <summary>The coordinate space an exterior's map and scene share.</summary>
    /// <param name="documentId">The exterior document's identity.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string documentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return new MapCoordinateSpace(documentId, null, DaggerfallWorldFrame.BlockUnits, Vector3.Zero,
            new Vector3(NativeUnitsPerBlockUnit, 0, 0), new Vector3(0, 0, NativeUnitsPerBlockUnit));
    }

    /// <summary>The map point of an engine position relative to the location's origin.</summary>
    /// <param name="x">The engine X minus the location's X, in block units (east).</param>
    /// <param name="z">The engine Z minus the location's Z, in block units (north).</param>
    /// <returns>(x, 4,096 - z).</returns>
    public static MapPoint Point(double x, double z)
    {
        return new MapPoint(x, BlockSide - z);
    }

    /// <summary>
    ///     The map point of a sub-block's slot in the block at a grid cell: FALL.EXE places it at
    ///     (X0 + slot.x, Z0 - slot.z) with (X0, Z0) = (4,096 column, 4,096 (row + 1)) past the origin (sub_1E854).
    /// </summary>
    /// <param name="column">The block's grid column.</param>
    /// <param name="row">The block's grid row.</param>
    /// <param name="slotX">The sub-block's stored x.</param>
    /// <param name="slotZ">The sub-block's stored z.</param>
    /// <returns>(4,096 column + slot.x, slot.z - 4,096 row).</returns>
    public static MapPoint SubBlockPoint(int column, int row, int slotX, int slotZ)
    {
        return Point((double)BlockSide * column + slotX, (double)BlockSide * (row + 1) - slotZ);
    }

    /// <summary>The engine position (absolute, the location's origin added) of a map point.</summary>
    /// <param name="layout">The location's layout.</param>
    /// <param name="point">The map point.</param>
    /// <returns>(X + x, Z + 4,096 - y).</returns>
    public static (double X, double Z) EnginePosition(DaggerfallExteriorLayout layout, MapPoint point)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return (layout.OriginX + point.X, layout.OriginZ + BlockSide - point.Y);
    }

    /// <summary>The map square of the block at a grid cell.</summary>
    /// <param name="column">The grid column.</param>
    /// <param name="row">The grid row (0 the south).</param>
    /// <returns>(4,096 column, -4,096 row, 4,096, 4,096).</returns>
    public static MapRectangle BlockBounds(int column, int row)
    {
        return new MapRectangle((double)BlockSide * column, -(double)BlockSide * row, BlockSide, BlockSide);
    }

    /// <summary>The map rectangle of a whole grid, which the composed automap also covers.</summary>
    /// <param name="width">The grid width in blocks (at least 1).</param>
    /// <param name="height">The grid height in blocks (at least 1).</param>
    /// <returns>(0, 4,096 - 4,096 height, 4,096 width, 4,096 height).</returns>
    public static MapRectangle AutomapBounds(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new MapRectangle(0, BlockSide - (double)BlockSide * height, (double)BlockSide * width,
            (double)BlockSide * height);
    }

    /// <summary>The block grid, numbered with the game's own (column, row), row 0 at the bottom (south).</summary>
    /// <returns>The grid (origin (0, 4,096), 4,096-unit cells, rows inverted).</returns>
    public static MapGrid Grid()
    {
        return new MapGrid(new MapPoint(0, BlockSide), BlockSide, BlockSide, invertRows: true);
    }

    /// <summary>The scene transform of the block document placed at a grid cell (<see cref="DaggerfallRmbSceneUnits.BlockOffset" />).</summary>
    /// <param name="column">The grid column.</param>
    /// <param name="row">The grid row.</param>
    /// <returns>The translation 256 (4,096 column, 0, -4,096 row).</returns>
    public static Matrix4x4 BlockTransform(int column, int row)
    {
        return DaggerfallRmbSceneUnits.BlockOffset(column, row);
    }

    /// <summary>The document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in block units, positive up.</param>
    /// <returns>(256 x, 256 height, 256 y).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return DaggerfallWorldFrame.ToDocument(point, height);
    }
}
