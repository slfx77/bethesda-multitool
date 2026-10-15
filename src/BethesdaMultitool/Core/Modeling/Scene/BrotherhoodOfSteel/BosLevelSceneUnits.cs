using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Units, basis and node transforms of the BoS level scene (BoS level plan, slice S4, "Basis" and "World document").
/// </summary>
/// <remarks>
///     <para>
///         Units: the BoS world unit, ONE INCH (0.0254 m), Assumed, the scale the owner ruled on 2026-10-14 ("units Unknown
///         unless the owner rules an Assumed scale", the plan's rule). No code names a length unit, so the factor stays
///         Assumed, and <see cref="UnitEvidence" /> states the evidence for both readings the data allow: the drawn sizes
///         fit people only at the inch (10 of 10 size checks and 3 of 3 speeds, 0 of each at the half inch), while the
///         physics fit the half inch (gravity 1 g, the jump apex and the step: 3 of 3, 0 at the inch). The writers apply
///         the factor once, on their coordinate parent, so a GLB is in meters. Element bounds, placements, ground heights
///         and cell sizes share that unit; element vertices are stored in quarter units (spec 5.1).
///     </para>
///     <para>
///         Basis: +Z up [C ground query 0x001A92A8, the fall height, rotations about z only] (spec 16), RIGHT-HANDED
///         (V-HAND, 2026-10-12, investigator and independent verifier: the game displays its stored frame right-handed, x East
///         and y North by its own compass; view build 0x001AF5D0, projection 0x00139BA8, VU1 program 70, the automap
///         0x001B07B8, and wall signs plus a mirror-coded floor stencil that read correctly only that way), so the writers
///         rotate +Z onto their up axis without reflecting and the output is the game's picture, not its mirror. Never
///         declare it left-handed: Shared would then reflect along the forward axis. The forward direction is not
///         established; +Y (the compass North) is declared because Shared's basis needs an up and forward pair, and Shared's
///         writers use it for no reflection. Provenance ReverseEngineered.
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

    /// <summary>Meters per world unit: one inch (Assumed; see <see cref="UnitEvidence" />).</summary>
    public const double MetersPerUnit = 0.0254;

    /// <summary>The evidence of the unit row: both readings the data allow, and why the inch is taken.</summary>
    public const string UnitEvidence =
        "the BoS world unit (element bounds, placements, ground heights, cell sizes; element vertices are quarter units " +
        "divided by 4, spec 5.1), Assumed 1 inch: no code names a length unit and the data allow two readings " +
        "(bos-xbox-boost-re-20261014, independently verified). The inch: the drawn sizes fit people only there (player " +
        "bind-pose heights 63.7 to 76.1, the human NPC record height 72 = 6 ft, Nadia and Cain 66 = 5 ft 6 in): 10 of 10 " +
        "size checks and 3 of 3 speeds, 0 of each at the half inch. The half inch: the gravity 0x4440E9C7 = 32.1522 " +
        "ft/s^2 x 24 exactly (9.8 m/s^2 in feet) is 1 g there and 2 g at the inch, and the jump apex 58.3 and the 11 to " +
        "12 unit step fit it, 3 of 3 physics checks, 0 at the inch. The sizes decide; neither executable holds a length " +
        "conversion";

    /// <summary>The evidence of the basis row.</summary>
    public const string BasisEvidence =
        "+Z up, read from the engine (spec 16: the ground query 0x001A92A8, the fall height, rotations about z only); " +
        "right-handed, x East and y North by the in-game compass (V-HAND 2026-10-12: view build 0x001AF5D0, projection " +
        "0x00139BA8, VU1 program 70, automap 0x001B07B8 rows drawn bottom-up, signs legible only so; spec 16); +Y forward " +
        "is the compass North, a declared pair member Shared's writers use for no reflection";

    /// <summary>The scene document's units: one inch a unit, provenance Assumed (see the type remarks).</summary>
    public static SceneUnits Units { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>The scene document's basis: +Z up, +Y forward (compass North), right-handed (see the type remarks).</summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.RightHanded,
        normalizedByReader: false, SceneValueProvenance.ReverseEngineered, BasisEvidence);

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
