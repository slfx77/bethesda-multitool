using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The one frame a Redguard map's map documents and scene documents share, so a focus moves between the 2D and 3D
///     views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The scene document is the Redguard scene reader's frame (<c>RedguardSceneUnits</c>): native units
///         (world units x 256), the engine's native frame (+X right, +Y down, +Z forward, which RG.EXE displays
///         right-handed, RG-C1) mapped by Q = diag(1, -1, -1), so document +X is native +x, +Y is up and +Z is native -z. A
///         world-unit position (x, y, z) (MPSO, MPSF, MPSL, MPMK, WDNM) is the document point (256 x, -256 y, -256 z); an
///         MPOB position, stored in native units, is drawn at 256 (pos &gt;&gt; 8) (RG.EXE 0x91F2E..0x91F5F), the document
///         point (256 (x &gt;&gt; 8), -256 (y &gt;&gt; 8), -256 (z &gt;&gt; 8)); an MPRP anchor is stored in native units
///         too (measured: all 29 retail anchors lie 256 times inside their maps' world-unit ranges).
///     </para>
///     <para>
///         <b>Map.</b> Map units are world units, and a map point (x, y) is the world position (x, 65,536 - y): map x is
///         world x and map y is the WLD's own row coordinate 65,536 - z, so a map point's cell is (x &gt;&gt; 8, y &gt;&gt; 8),
///         exactly the game's <c>cellX = x &gt;&gt; 8, cellZ = (65536 - z) &gt;&gt; 8</c>
///         (<see cref="RedguardWldFile.TryMapWorldToCell" />). In the document frame that is
///         <c>MapCoordinateSpace(map, null, Units, (0, 0, -16,777,216), (256, 0, 0), (0, 0, 256))</c>: the map point (x, y)
///         is the document point (256 x, 0, 256 y - 16,777,216), whose plane normal, cross(vertical, horizontal), is +Y.
///         The terrain's 256 x 256 cells cover the map rectangle (0, 0, 65,536, 65,536), cell (cx, cz) the square at
///         (256 cx, 256 cz), so the WLD's rows read top to bottom on the map exactly as they do in the layer images
///         (<c>RedguardWldRasterizer</c>) and in <c>classic map export</c>.
///     </para>
///     <para>
///         <b>Orientation.</b> Map +X is native +x and map up is native +z, the engine's forward axis: the view from above
///         that RG.EXE's right-handed display of its native frame gives (camera right +x, camera up +z when looking down
///         +Y), so the map is not mirrored. Which way is compass north is not established here (RG.EXE's compass was not
///         read; WORLD.INI's <c>world_compass</c> values are not interpreted).
///     </para>
///     <para>
///         <b>Grid.</b> The WLD cell grid (256 world units a cell, origin at map (0, 0)), numbered as the game numbers the
///         cells; a map without a terrain has none.
///     </para>
/// </remarks>
internal static class RedguardWorldFrame
{
    /// <summary>The map-unit identifier: Redguard's world unit (1/256 of a native mesh unit).</summary>
    public const string Units = "redguard.world-unit";

    /// <summary>Native (document) units per world unit (<see cref="RedguardRgmFile.UnitsPerWorldUnit" />).</summary>
    public const float NativeUnitsPerWorldUnit = RedguardRgmFile.UnitsPerWorldUnit;

    /// <summary>World units across a WLD, and the z the row coordinate counts down from.</summary>
    public const double Extent = RedguardWldFile.WorldExtent;

    /// <summary>World units per WLD cell edge.</summary>
    public const double CellSize = RedguardWldFile.WorldUnitsPerCell;

    /// <summary>The document Z of map y = 0: -65,536 x 256.</summary>
    public const float OriginZ = -16_777_216f;

    /// <summary>World up: document +Y.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The ground-plane direction toward the map's top: document -Z, native +z.</summary>
    public static Vector3 MapUp => -Vector3.UnitZ;

    /// <summary>The map rectangle a WLD's cells cover.</summary>
    public static MapRectangle TerrainBounds { get; } = new(0, 0, Extent, Extent);

    /// <summary>The coordinate space of every document of one map (see the type remarks).</summary>
    /// <param name="stem">The map's file stem.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string stem)
    {
        return new MapCoordinateSpace(RedguardWorldIds.Map(stem), null, Units, new Vector3(0, 0, OriginZ),
            new Vector3(NativeUnitsPerWorldUnit, 0, 0), new Vector3(0, 0, NativeUnitsPerWorldUnit));
    }

    /// <summary>The map point of a world position.</summary>
    /// <param name="x">The world x.</param>
    /// <param name="z">The world z.</param>
    /// <returns>The point (x, 65,536 - z).</returns>
    public static MapPoint FromWorld(double x, double z)
    {
        return new MapPoint(x, Extent - z);
    }

    /// <summary>The map point of a world-unit RGM position (MPSO, MPSF, MPSL, MPMK).</summary>
    /// <param name="position">The position in world units.</param>
    /// <returns>The point.</returns>
    public static MapPoint FromWorld(RedguardRgmVector position)
    {
        return FromWorld(position.X, position.Z);
    }

    /// <summary>The map point where RG.EXE draws an MPOB placement: its native position shifted right by 8.</summary>
    /// <param name="position">The MPOB position in native units.</param>
    /// <returns>The point (x &gt;&gt; 8, 65,536 - (z &gt;&gt; 8)).</returns>
    public static MapPoint FromObject(RedguardRgmVector position)
    {
        return FromWorld(position.X >> 8, position.Z >> 8);
    }

    /// <summary>The height (world units, positive up) where RG.EXE draws an MPOB placement.</summary>
    /// <param name="position">The MPOB position in native units.</param>
    /// <returns>-(y &gt;&gt; 8).</returns>
    public static double ObjectHeight(RedguardRgmVector position)
    {
        return -(position.Y >> 8);
    }

    /// <summary>The map point of a native-unit position that RG.EXE is not known to truncate (an MPRP anchor).</summary>
    /// <param name="position">The position in native units.</param>
    /// <returns>The point (x / 256, 65,536 - z / 256).</returns>
    public static MapPoint FromNative(RedguardRgmVector position)
    {
        return FromWorld(position.X / (double)NativeUnitsPerWorldUnit, position.Z / (double)NativeUnitsPerWorldUnit);
    }

    /// <summary>The document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in world units, positive up.</param>
    /// <returns>(256 x, 256 height, 256 y - 16,777,216).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return new Vector3((float)(point.X * NativeUnitsPerWorldUnit), (float)(height * NativeUnitsPerWorldUnit),
            (float)(point.Y * NativeUnitsPerWorldUnit + OriginZ));
    }

    /// <summary>The map point under a document position.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <returns>(x / 256, (z + 16,777,216) / 256).</returns>
    public static MapPoint FromDocument(double x, double z)
    {
        return new MapPoint(x / NativeUnitsPerWorldUnit, (z - OriginZ) / NativeUnitsPerWorldUnit);
    }

    /// <summary>The map rectangle of one WLD cell.</summary>
    /// <param name="cellX">The cell column (world x &gt;&gt; 8).</param>
    /// <param name="cellZ">The cell row ((65,536 - world z) &gt;&gt; 8).</param>
    /// <returns>The square (256 cellX, 256 cellZ, 256, 256).</returns>
    public static MapRectangle CellBounds(int cellX, int cellZ)
    {
        return new MapRectangle(CellSize * cellX, CellSize * cellZ, CellSize, CellSize);
    }

    /// <summary>The WLD cell grid: one cell per 256 world units, numbered as the game numbers them.</summary>
    /// <returns>The grid.</returns>
    public static MapGrid Grid()
    {
        return new MapGrid(new MapPoint(0, 0), CellSize, CellSize);
    }

    /// <summary>The WLD cell under a map point, or false off the 256 x 256 grid.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="cellX">The cell column on success.</param>
    /// <param name="cellZ">The cell row on success.</param>
    /// <returns>True when the point lies on the grid.</returns>
    public static bool TryGetCell(MapPoint point, out int cellX, out int cellZ)
    {
        cellX = -1;
        cellZ = -1;
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            return false;
        }

        var column = Math.Floor(point.X / CellSize);
        var row = Math.Floor(point.Y / CellSize);
        if (column < 0 || row < 0 || column >= RedguardWldFile.MapSize || row >= RedguardWldFile.MapSize)
        {
            return false;
        }

        cellX = (int)column;
        cellZ = (int)row;
        return true;
    }
}
