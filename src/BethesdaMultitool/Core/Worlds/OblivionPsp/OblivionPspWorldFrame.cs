using System.Numerics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The one frame an Oblivion PSP zone's map document and scene document share, so a focus moves between the 2D and 3D
///     views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The zone WORLD's own coordinates AS STORED: right-handed, +Y up, no mirror and no axis swap, front
///         faces counter-clockwise seen from the front, texture v = 0 the raster's top row. Measured with legible text, not
///         assumed: the shop-sign panels of <c>Anticlere_1</c> read correctly from their open side under a right-handed view
///         (investigator 10 of 10, verifier 30 of 30 decided faces in 2007-1-31, the same in 2007-1-11 and 6 of 6 in
///         2007-4-27) and mirrored under a left-handed one, and the open side is the <c>(b - a) x (c - a)</c> side on every
///         decided panel (the census reports' section 6 and 5). The zone's <c>CZone</c> and <c>CZoneCollision</c> entities
///         carry the identity matrix on 281 of 281 zones, so world coordinates are zone coordinates, and an entity's
///         <c>RwMatrix</c> position is a point of this frame.
///     </para>
///     <para>
///         <b>Map.</b> A map point (x, y) is the document point (x, 0, y): <c>MapCoordinateSpace(zone, null, Units,
///         (0, 0, 0), (1, 0, 0), (0, 0, 1))</c>, whose plane normal, cross(vertical, horizontal), is +Y, world up. So map +X
///         is document +X (screen right) and map +Y is document +Z (screen down): the view from above of the right-handed
///         scene, unmirrored. ⚠ Compass north is NOT established: nothing in the data names a direction, so "+Z down" is a
///         stated presentation choice (the investigator's renders use it too).
///     </para>
///     <para>
///         <b>Units.</b> One unit is taken as one meter (<see cref="DocumentUnits" />, Assumed): humanoid models stand 1.80 to
///         2.29 tall along +Y and the door model is 3.00 high (census section 5.3); nothing in the executable has been traced
///         for it.
///     </para>
/// </remarks>
internal static class OblivionPspWorldFrame
{
    /// <summary>The map-unit identifier: the RenderWare world unit, taken as a meter.</summary>
    public const string Units = "oblivion-psp.world-unit";

    /// <summary>The evidence the document units carry.</summary>
    public const string UnitEvidence =
        "RenderWare world units, one meter each (Assumed): humanoid models stand 1.80 to 2.29 tall and the door model " +
        "is 3.00 high (TestOutput/oblivion-psp-world-census-20261013 section 5.3); not traced in the executable";

    /// <summary>The evidence the document basis carries.</summary>
    public const string BasisEvidence =
        "+Y up and right-handed as stored, measured: shop-sign text panels read correctly from their open side only " +
        "under a right-handed view (census and verifier section 5); forward +Z is RenderWare's 'at' row, Assumed";

    /// <summary>The smallest map rectangle side, so a flat or empty world still has a frame.</summary>
    public const double MinimumSide = 1;

    /// <summary>World up: document +Y.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The ground-plane direction toward the map's top: document -Z.</summary>
    public static Vector3 MapUp => -Vector3.UnitZ;

    /// <summary>The document units: one meter per unit, Assumed.</summary>
    public static SceneUnits DocumentUnits { get; } = new(1, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>The document basis: up +Y, forward +Z, right-handed, as stored.</summary>
    public static SceneSourceBasis DocumentBasis { get; } = new(Vector3.UnitY, Vector3.UnitZ,
        SceneHandedness.RightHanded, normalizedByReader: false, SceneValueProvenance.Assumed, BasisEvidence);

    /// <summary>The coordinate space of a zone's documents (see the type remarks).</summary>
    /// <param name="zoneId">The zone's identity (<see cref="OblivionPspWorldIds.Zone" />).</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        return new MapCoordinateSpace(zoneId, null, Units, Vector3.Zero, Vector3.UnitX, Vector3.UnitZ);
    }

    /// <summary>The map point of a document point: (x, z).</summary>
    /// <param name="point">The document point.</param>
    /// <returns>The map point.</returns>
    public static MapPoint ToMap(Vector3 point)
    {
        return new MapPoint(point.X, point.Z);
    }

    /// <summary>
    ///     The map rectangle of a world's bounds seen from above: (inf.X, inf.Z) to (sup.X, sup.Z), each side at least
    ///     <see cref="MinimumSide" /> and centered on the bounds when widened.
    /// </summary>
    /// <param name="inf">The lower corner.</param>
    /// <param name="sup">The upper corner.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle Footprint(Vector3 inf, Vector3 sup)
    {
        var (left, width) = Side(inf.X, sup.X);
        var (top, height) = Side(inf.Z, sup.Z);
        return new MapRectangle(left, top, width, height);
    }

    /// <summary>The ground-plane direction a matrix's at row faces, or the map's top when it lies along up.</summary>
    /// <param name="at">The at row.</param>
    /// <returns>A unit direction in the ground plane.</returns>
    public static Vector3 Facing(Vector3 at)
    {
        var flat = new Vector3(at.X, 0, at.Z);
        var length = flat.Length();
        return length > 1e-4f && float.IsFinite(length) ? flat / length : MapUp;
    }

    private static (double Start, double Length) Side(float low, float high)
    {
        if (!float.IsFinite(low) || !float.IsFinite(high) || high < low)
        {
            return (-MinimumSide / 2, MinimumSide);
        }

        var length = (double)high - low;
        return length >= MinimumSide ? (low, length) : ((low + (double)high - MinimumSide) / 2, MinimumSide);
    }
}
