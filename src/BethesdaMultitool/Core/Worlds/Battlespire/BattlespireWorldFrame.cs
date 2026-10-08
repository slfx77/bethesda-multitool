using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The one frame a Battlespire level's map document and scene document share, so a focus moves between the 2D and 3D
///     views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The scene document is the Battlespire scene reader's frame (<see cref="Bs6SceneUnits" />, RE-27):
///         native mesh units (a BS6 world unit is 256 of them), the engine's native frame (+X right, +Y down, +Z forward, which
///         GAME.EXE displays right-handed) mapped by the XnGine half turn Q = diag(1, -1, -1), so document +X is native +x, +Y
///         is up and +Z is native -z. A POSI (x, y, z), stored in world units with the second component vertical and Y down,
///         is the document point (256 x, -256 y, -256 z): the translation of the reader's placement and flat transforms.
///     </para>
///     <para>
///         <b>Map.</b> Map units are BS6 world units, and a map point (x, y) is the world position (x, -z): map x is world x
///         and map y is minus world z. In the document frame that is
///         <c>MapCoordinateSpace(level, null, Units, (0, 0, 0), (256, 0, 0), (0, 0, 256))</c>: the map point (x, y) is the
///         document point (256 x, 0, 256 y), whose plane normal, cross(vertical, horizontal), is +Y. A position's height is
///         minus its POSI y.
///     </para>
///     <para>
///         <b>Orientation.</b> Map +X is native +x and map up (map -Y) is native +z, the engine's forward axis at zero
///         camera angles: the view from above that GAME.EXE's right-handed display of its native frame gives (looking down
///         native +y, the screen's right is +x and its up is +z; right x up = native -y, toward the viewer), so the map is
///         not mirrored (RE-27, <c>docs/formats/xngine-display-chirality-20261006.md</c>). Which way is compass north is not
///         established: nothing read so far ties a Battlespire direction to a compass.
///     </para>
///     <para>
///         <b>Grid.</b> Battlespire stores no map grid. The map carries a reference grid of
///         <see cref="GridCellSize" /> world units from map (0, 0), a presentation choice for reading distances and
///         positions; its cells name no game structure. (Each level's two SNAP records, whose POSI words are 16, 32, 64
///         or 128 on the 48 retail levels and look like an editor's snap spacing, are not decoded.)
///     </para>
/// </remarks>
internal static class BattlespireWorldFrame
{
    /// <summary>The map-unit identifier: Battlespire's BS6 world unit (256 native mesh units).</summary>
    public const string Units = "battlespire.world-unit";

    /// <summary>Native (document) units per world unit (<see cref="Bs6SceneUnits.NativeUnitsPerWorldUnit" />).</summary>
    public const float NativeUnitsPerWorldUnit = Bs6SceneUnits.NativeUnitsPerWorldUnit;

    /// <summary>The reference grid's cell edge in world units (a presentation choice, see the type remarks).</summary>
    public const double GridCellSize = 1024;

    /// <summary>The scale (DIPs per world unit) above which the reference grid is labeled: cells at least 51 DIPs wide.</summary>
    public const double GridLabelMinimumScale = 0.05;

    /// <summary>World up: document +Y.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The ground-plane direction toward the map's right: document +X, native +x.</summary>
    public static Vector3 MapRight => Vector3.UnitX;

    /// <summary>The ground-plane direction toward the map's top: document -Z, native +z (the engine's forward).</summary>
    public static Vector3 MapUp => -Vector3.UnitZ;

    /// <summary>The coordinate space of a level's map and scene documents (see the type remarks).</summary>
    /// <param name="documentId">The level's document identity (<see cref="BattlespireWorldIds.Level" />).</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string documentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return new MapCoordinateSpace(documentId, null, Units, Vector3.Zero,
            new Vector3(NativeUnitsPerWorldUnit, 0, 0), new Vector3(0, 0, NativeUnitsPerWorldUnit));
    }

    /// <summary>The map point of a POSI.</summary>
    /// <param name="position">The POSI in world units (Y down).</param>
    /// <returns>The point (x, -z).</returns>
    public static MapPoint FromPosition(Bs6Vector position)
    {
        return new MapPoint(position.X, Negate(position.Z));
    }

    /// <summary>The height of a POSI in world units, positive up.</summary>
    /// <param name="position">The POSI in world units (Y down).</param>
    /// <returns>-y.</returns>
    public static double Height(Bs6Vector position)
    {
        return Negate(position.Y);
    }

    /// <summary>The document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in world units, positive up.</param>
    /// <returns>(256 x, 256 height, 256 y).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return new Vector3((float)(point.X * NativeUnitsPerWorldUnit), (float)(height * NativeUnitsPerWorldUnit),
            (float)(point.Y * NativeUnitsPerWorldUnit));
    }

    /// <summary>The document point of a POSI: the translation the scene reader gives it.</summary>
    /// <param name="position">The POSI in world units (Y down).</param>
    /// <returns>(256 x, -256 y, -256 z).</returns>
    public static Vector3 ToDocument(Bs6Vector position)
    {
        return ToDocument(FromPosition(position), Height(position));
    }

    /// <summary>The map point under a document position.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <returns>(x / 256, z / 256).</returns>
    public static MapPoint FromDocument(double x, double z)
    {
        return new MapPoint(x / NativeUnitsPerWorldUnit, z / NativeUnitsPerWorldUnit);
    }

    /// <summary>The reference grid (see the type remarks).</summary>
    /// <returns>The grid.</returns>
    public static MapGrid Grid()
    {
        return new MapGrid(new MapPoint(0, 0), GridCellSize, GridCellSize, labelMinimumScale: GridLabelMinimumScale);
    }

    /// <summary>Minus a stored integer, without a negative zero (which would print as "-0").</summary>
    private static double Negate(int value)
    {
        return 0d - value;
    }
}
