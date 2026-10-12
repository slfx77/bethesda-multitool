using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Units, basis and node transforms of the BoS level scene (BoS level plan, slice S4, "Basis" and "World document").
/// </summary>
/// <remarks>
///     <para>
///         Units: the BoS world unit, whose metric scale is not established (spec 16 [U]): factor 1 with provenance Unknown,
///         as the plan rules ("units Unknown unless the owner rules an Assumed scale"), so the writers report the
///         coordinate units as unknown. Element bounds, placements, ground heights and cell sizes share that unit; element
///         vertices are stored in quarter units (spec 5.1).
///     </para>
///     <para>
///         Basis: +Z up [C ground query 0x001A92A8, the fall height, rotations about z only] (spec 16), handedness Unknown
///         until V-HAND, so the writers rotate +Z onto their up axis without reflecting and report the orientation as
///         unknown. The forward direction is not established either; +Y is declared only because Shared's basis needs an up
///         and forward pair, and no writer reads the forward of a +Z-up basis whose handedness is unknown. Hence the basis
///         provenance is Assumed.
///     </para>
///     <para>
///         Element transform (spec 5.1 to 5.3, [C 0x001AD800 with 0x00147418]): a stored local vertex v and the element
///         position p, both integers in quarter units, land at R (v + p) / 4 with R the element's rotation in the XY plane
///         and z never rotated. The scene writes the mesh vertex m = v / 4 (exact in float32: |v| is below 2^15) and the node
///         transform [R | R p / 4], so the node maps m to R m + R p / 4 = R (v + p) / 4. As a System.Numerics row-vector
///         matrix that is R transposed in the upper 2 x 2, 1 on the z diagonal and the translation row
///         (R p / 4, pz / 4). R is applied as stored (<see cref="BosElementRotation" />): the mirroring codes 1, 2, 4 and 7
///         keep their determinant -1 and BAR's element 22 its non-unit stored cosine and sine (length 1.08).
///     </para>
/// </remarks>
internal static class BosLevelSceneUnits
{
    /// <summary>World units per stored quarter unit.</summary>
    public const float QuarterUnit = 0.25f;

    /// <summary>The evidence of the unit row.</summary>
    public const string UnitEvidence =
        "the BoS world unit (element bounds, placements, ground heights, cell sizes; element vertices are quarter units " +
        "divided by 4, spec 5.1); its metric scale is not established (spec 16 [U]): factor 1 is an arithmetic fallback";

    /// <summary>The evidence of the basis row.</summary>
    public const string BasisEvidence =
        "+Z up, read from the engine (spec 16: the ground query 0x001A92A8, the fall height, rotations about z only); " +
        "handedness not established until V-HAND (spec 16 [U]: the automap fits a right-handed frame stored bottom-row " +
        "first or a left-handed one stored top-row first); +Y forward is a placeholder Shared's basis pair needs, read by " +
        "no writer for a +Z-up basis of unknown handedness";

    /// <summary>The scene document's units: factor 1, provenance Unknown (see the type remarks).</summary>
    public static SceneUnits Units { get; } = new(1.0, SceneValueProvenance.Unknown, UnitEvidence);

    /// <summary>The scene document's basis: +Z up, +Y forward placeholder, handedness Unknown (see the type remarks).</summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.Unknown,
        normalizedByReader: false, SceneValueProvenance.Assumed, BasisEvidence);

    /// <summary>
    ///     The node transform of a drawable element, [R | R p / 4] as a row-vector matrix (see the type remarks).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The transform from the element's mesh (positions stored / 4) into the world document.</returns>
    public static Matrix4x4 ElementMatrix(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var rotation = BosElementRotation.Of(element);
        var (x, y) = rotation.Apply(element.PositionX, element.PositionY);
        return new Matrix4x4(
            (float)rotation.M11, (float)rotation.M21, 0f, 0f,
            (float)rotation.M12, (float)rotation.M22, 0f, 0f,
            0f, 0f, 1f, 0f,
            (float)(x * QuarterUnit), (float)(y * QuarterUnit), element.PositionZ * QuarterUnit, 1f);
    }

    /// <summary>A stored local position as a mesh position: each component divided by 4.</summary>
    /// <param name="stored">The stored quarter-unit position.</param>
    /// <returns>The position, exact in float32.</returns>
    public static Vector3 MeshPosition(BosVifInt3 stored)
    {
        return new Vector3(stored.X * QuarterUnit, stored.Y * QuarterUnit, stored.Z * QuarterUnit);
    }

    /// <summary>
    ///     The node transform of a water quad: the unit quad scaled by the square's side on x and y and moved to its
    ///     corner at height pz / 4 (spec 10).
    /// </summary>
    /// <param name="cornerX">The square's x corner, round(minX).</param>
    /// <param name="cornerY">The square's y corner, round(minY).</param>
    /// <param name="side">The square's side, round(maxX - minX).</param>
    /// <param name="height">pz / 4.</param>
    /// <returns>The row-vector transform.</returns>
    public static Matrix4x4 WaterMatrix(double cornerX, double cornerY, double side, double height)
    {
        return new Matrix4x4(
            (float)side, 0f, 0f, 0f,
            0f, (float)side, 0f, 0f,
            0f, 0f, 1f, 0f,
            (float)cornerX, (float)cornerY, (float)height, 1f);
    }

    /// <summary>The node transform of a marker: its x, y, z in world units (spec 14.1).</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The translation.</returns>
    public static Matrix4x4 MarkerMatrix(BosPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return Matrix4x4.CreateTranslation(placement.X, placement.Y, placement.Z);
    }
}
