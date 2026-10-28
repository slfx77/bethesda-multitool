using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The units, bases and placement matrix of the Shadowkey documents (cut-2 plan
///     <c>docs/design/cut2-shadowkey-reader-plan-20260928.md</c>, section 5.3 and decision D7; design section 4.1, row
///     "Shadowkey meshes and zones"). Owned here rather than in <c>Core/Modeling/Units/ClassicModelUnits.cs</c> so this
///     track does not touch a cut-1c file; the row can move there once cut 1c lands.
/// </summary>
/// <remarks>
///     <para>
///         One unit serves mesh, sky and zone: 1/512 m (0.5 m per tile, 256 mesh units per tile), exact in binary, so
///         every coordinate stays an exact integer (tile corners x 256, heights raw 8.8, placements raw 24.8) and the
///         writers' root scale is exact. Assumed, pending RE-6 (<c>6r51.app</c>).
///     </para>
///     <para>
///         Mesh and sky: +Y up, +Z forward, right-handed AFTER the reader's x negation
///         (<see cref="ShadowkeyRecordHandedness" />: every document shows a record with its x negated and each face's
///         corners reversed, as <c>6r51.app</c> draws it); +Z forward stays Assumed. Zone: +Z up, -Y forward,
///         right-handed (the zone camera 0x10073760 is a proper rotation, read 2026-10-26; the row as a whole stays
///         Assumed).
///     </para>
///     <para>
///         The placement matrix (<see cref="PlacementMatrix(ShadowkeyEntity)" />, row vectors applied left to right) is
///         <c>6r51.app</c>'s mesh composite (0x10056EB0, read and emulated 2026-10-27,
///         docs/formats/shadowkey-6r51-entity-composite-20261027.md): the drawer draws record vertex v at
///         E (s v) + (x, (s16) z - 64, y) in (x, height, row), E = Ry(Angle2 + 0x8000) Rx(+Angle0) Rz(-Angle1)
///         (0x10073A70; the unique match of 1,296 three-rotation products over 46 emulated cases), s = s16 +0x5E / 256,
///         the -64 at 0x10057190. On the mirrored record that is, in BMT's (x, row, height),
///         scale(s) x rotateZ(+A1) x rotateX(+A0) x <see cref="MeshToZone" /> x rotateZ(-A2) x translate(x, y, z - 64),
///         a proper map (determinant +s^3), equal at Angle0 = Angle1 = 0 to the earlier yaw-only matrix but for the drop.
///         The sky is the same composite with its yaw offset by a quarter turn, scale 2 and lifted 270 above the eye
///         (<see cref="SkyMatrix" />).
///     </para>
///     <para>
///         The <see cref="BethesdaModelRegistration.GameOption" /> app option may be absent, <c>auto</c> or name
///         Shadowkey (any case); any other value throws <see cref="ArgumentException" />, because the user asserted a
///         game a Shadowkey file cannot belong to.
///     </para>
/// </remarks>
internal static class ShadowkeyModelUnits
{
    /// <summary>Meters per Shadowkey mesh unit: 0.5 m per tile over 256 units per tile, exact in binary.</summary>
    public const double MetersPerUnit = 1.0 / 512;

    /// <summary>Mesh units per tile (the placements' 24.8 and the heights' 8.8 fixed point).</summary>
    public const int UnitsPerTile = 256;

    /// <summary>Binary-angle units per turn of <see cref="ShadowkeyEntity.Angle2" />.</summary>
    public const int AngleUnitsPerTurn = 65536;

    /// <summary>A quarter turn in binary-angle units.</summary>
    public const int QuarterTurn = AngleUnitsPerTurn / 4;

    /// <summary>The reverse-engineering item that could replace the row (design section 4.4).</summary>
    public const string ReverseEngineeringItem = "RE-6";

    /// <summary>The evidence every mesh, sky and zone document states for its unit (plan section 5.3).</summary>
    public const string UnitEvidence =
        "0.5 m per tile, 256 mesh units per tile: 8 of the 10 door meshes are 1,036 units, 4.047 tiles, against the " +
        "4.0-tile standard room height of 43,082 of 66,829 prototypes (BMT measurement, " +
        "SK/ShadowkeyZoneSceneBuilder.MeshUnitsPerTile); the mesh unit is the placement unit: 6r51.app's mesh drawer " +
        "adds each vertex, scaled by the 8.8 entity scale, to the 24.8 placement position with no other factor " +
        "(0x10057284..0x1005731C, 0x10057190); RE-6 (6r51.app) pending for the meter";

    /// <summary>
    ///     The short evidence the per-slot placement documents of a zone state: the composition carries each placed
    ///     document's unit evidence per placement, so the full text is stated once, on the zone document.
    /// </summary>
    public const string PlacementUnitEvidence = "Shadowkey mesh units, 1/512 m (see the zone document; RE-6)";

    /// <summary>The evidence of the mesh and sky basis.</summary>
    public const string MeshBasisEvidence =
        "the second vertex component is up (pine tree 1,897 units tall, humanoid tunic 657); +Z forward is Assumed; " +
        ShadowkeyRecordHandedness.Evidence + "; 75 of 79 closed records are counter-clockwise from outside when read " +
        "right-handed as stored, which the mirror with reversed corners keeps";

    /// <summary>The short mesh-basis evidence of a placement document (see <see cref="PlacementUnitEvidence" />).</summary>
    public const string PlacementBasisEvidence = "Shadowkey mesh basis, +Y up (see the zone document)";

    /// <summary>The evidence of the zone basis.</summary>
    public const string ZoneBasisEvidence =
        "the .zmp grid is row-major with x fastest and heights rise with the .zcp 8.8 values; placements map mesh +Y " +
        "to zone +Z and mesh +Z to zone -Y (measured: 7,687 blocked vertices against 21,017 for the legacy map), so " +
        "forward is -Y; the zone's own handedness is read from 6R51.APP (2026-10-26): the camera 0x10073760 is a proper " +
        "rotation of (x, height, row), so (x, row, height) read +Z-up right-handed shows the game unmirrored; the " +
        "placements' x mirror is read (0x10073A70, 2026-10-27) and applied by the mesh reader";

    /// <summary>The mesh and sky unit row.</summary>
    public static SceneUnits Units { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>The placement documents' unit row: the same factor with the short evidence.</summary>
    public static SceneUnits PlacementUnits { get; } =
        new(MetersPerUnit, SceneValueProvenance.Assumed, PlacementUnitEvidence);

    /// <summary>The mesh and sky basis: +Y up, +Z forward, right-handed, Assumed.</summary>
    public static SceneSourceBasis MeshBasis { get; } = new(Vector3.UnitY, Vector3.UnitZ, SceneHandedness.RightHanded,
        normalizedByReader: false, SceneValueProvenance.Assumed, MeshBasisEvidence);

    /// <summary>The placement documents' basis: the mesh basis with the short evidence.</summary>
    public static SceneSourceBasis PlacementBasis { get; } = new(Vector3.UnitY, Vector3.UnitZ,
        SceneHandedness.RightHanded, normalizedByReader: false, SceneValueProvenance.Assumed, PlacementBasisEvidence);

    /// <summary>The zone basis: +Z up, -Y forward, right-handed, Assumed.</summary>
    public static SceneSourceBasis ZoneBasis { get; } = new(Vector3.UnitZ, -Vector3.UnitY, SceneHandedness.RightHanded,
        normalizedByReader: false, SceneValueProvenance.Assumed, ZoneBasisEvidence);

    /// <summary>
    ///     The mesh-to-zone basis map M as a row-vector matrix: (x, y, z) to (x, -z, y), determinant +1. Its rows are the
    ///     images of mesh +X (zone +X), mesh +Y (zone +Z) and mesh +Z (zone -Y).
    /// </summary>
    public static Matrix4x4 MeshToZone { get; } = new(
        1, 0, 0, 0,
        0, 0, 1, 0,
        0, -1, 0, 0,
        0, 0, 0, 1);

    /// <summary>The mesh drawer's height drop: every placed mesh but the camera's is drawn 64 below its z (0x10057190).</summary>
    public const int PlacedOriginDrop = 64;

    /// <summary>The sky entity's 8.8 scale, 2.0 (InitLevel writes +0x5E = 0x200, 0x10026858..0x10026880).</summary>
    public const ushort SkyRawScale = 0x200;

    /// <summary>The sky's lift above the eye in mesh units (0x1005794C: mov #0x10C, add #2).</summary>
    public const int SkyLift = 270;

    /// <summary>
    ///     The sky's yaw against a placed mesh's: the sky drawer adds -0x4000 to +0xB6 (0x100579B4) where the mesh drawer
    ///     adds +0x8000 (0x100571F4), a quarter turn more in the placement rule's terms.
    /// </summary>
    public const int SkyYawOffset = QuarterTurn;

    /// <summary>
    ///     The placement's yaw-only first-row x and y entries, <c>m00 = fl32(s cos t)</c> and <c>m01 = fl32(s sin t)</c>
    ///     with <c>s = RawScale / 256</c> and <c>t = -2 pi Angle2 / 65536</c> evaluated in binary64 and rounded once; a
    ///     quarter turn (0 included) takes the exact cosine and sine. Equal to <c>M11</c> and <c>M12</c> of
    ///     <see cref="RotationMatrix" /> at Angle0 = Angle1 = 0 (kept for the cover oracle's yaw-sign control).
    /// </summary>
    public static (float M00, float M01) RotationEntries(int angle2, ushort rawScale)
    {
        var scale = rawScale / 256.0;
        double cosine;
        double sine;
        if (angle2 % QuarterTurn == 0)
        {
            var quarter = (int)(((-(long)angle2 / QuarterTurn) % 4 + 4) % 4);
            (cosine, sine) = quarter switch
            {
                0 => (1.0, 0.0),
                1 => (0.0, 1.0),
                2 => (-1.0, 0.0),
                _ => (0.0, -1.0)
            };
        }
        else
        {
            var theta = -Math.Tau * angle2 / AngleUnitsPerTurn;
            cosine = Math.Cos(theta);
            sine = Math.Sin(theta);
        }

        return ((float)(scale * cosine), (float)(scale * sine));
    }

    /// <summary>
    ///     The rotation and scale of <c>6r51.app</c>'s mesh composite on the mirrored record, as a row-vector matrix in
    ///     BMT's zone frame with no translation (see the type remarks): rows
    ///     <c>s (c1 c2 - s1 s0 s2, -c1 s2 - s1 s0 c2, s1 c0)</c>, <c>s (-s1 c2 - c1 s0 s2, -c1 s0 c2 + s1 s2, c1 c0)</c>
    ///     and <c>s (-c0 s2, -c0 c2, -s0)</c>, the images of record x (negated by the reader), y and z, with
    ///     <c>ck = cos(2 pi Ak / 65536)</c>, <c>sk = sin(2 pi Ak / 65536)</c>.
    /// </summary>
    /// <remarks>
    ///     Each angle is read as the drawer reads it, the low 16 bits signed (the loader stores u16, the drawer loads s16;
    ///     0x10025EC0..0x10025FCC), and the scale likewise (s16 +0x5E). Cosines and sines are binary64, exact (0, +-1) on
    ///     a quarter turn; every entry is formed in binary64 and rounded once to float32, so quarter turns on all three
    ///     angles give exact entries. The game's 2,048-entry 8.8 sine table (0x100F4954) and its truncated &gt;&gt; 8
    ///     products are not reproduced (a stated approximation: the game's own result also depends on the per-frame
    ///     camera truncation, which a static document cannot hold).
    /// </remarks>
    /// <param name="angle0">The record's Angle0 (pitch about record x).</param>
    /// <param name="angle1">The record's Angle1 (roll about record z, negated).</param>
    /// <param name="angle2">The record's Angle2 (yaw).</param>
    /// <param name="rawScale">The 8.8 scale.</param>
    /// <returns>The matrix (translation 0, M44 1).</returns>
    public static Matrix4x4 RotationMatrix(int angle0, int angle1, int angle2, ushort rawScale)
    {
        var s = unchecked((short)rawScale) / 256.0;
        var (c0, s0) = Turn(angle0);
        var (c1, s1) = Turn(angle1);
        var (c2, s2) = Turn(angle2);
        return new Matrix4x4(
            (float)(s * (c1 * c2 - s1 * s0 * s2)), (float)(s * (-c1 * s2 - s1 * s0 * c2)), (float)(s * (s1 * c0)), 0,
            (float)(s * (-s1 * c2 - c1 * s0 * s2)), (float)(s * (-c1 * s0 * c2 + s1 * s2)), (float)(s * (c1 * c0)), 0,
            (float)(s * (-c0 * s2)), (float)(s * (-c0 * c2)), (float)(s * -s0), 0,
            0, 0, 0, 1);
    }

    /// <summary>
    ///     The placement transform of one <c>.ent</c> record, mesh units to zone units (row vectors), at the record's own
    ///     scale (<see cref="PlacementMatrix(ShadowkeyEntity, ushort)" />).
    /// </summary>
    public static Matrix4x4 PlacementMatrix(ShadowkeyEntity placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return PlacementMatrix(placement, placement.RawScale);
    }

    /// <summary>
    ///     The placement transform of one <c>.ent</c> record at a given 8.8 scale (a script may set another; the caller
    ///     passes it): <see cref="RotationMatrix" /> of the record's three angles plus the translation
    ///     (RawX, RawY, (s16) RawZ - <see cref="PlacedOriginDrop" />) (the loader stores z with strh, the drawer
    ///     subtracts 0x40 for every entity that is not the camera, 0x10057190). Read and emulated: 0x10073A70 builds the
    ///     rotation, 0x100571F4 adds the half turn to the yaw, 0x10057284..0x1005731C scale each vertex; the 8.8 table and
    ///     the &gt;&gt; 8 truncations are not reproduced.
    /// </summary>
    public static Matrix4x4 PlacementMatrix(ShadowkeyEntity placement, ushort rawScale)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var matrix = RotationMatrix(placement.Angle0, placement.Angle1, placement.Angle2, rawScale);
        matrix.M41 = placement.RawX;
        matrix.M42 = placement.RawY;
        matrix.M43 = unchecked((short)placement.RawZ) - PlacedOriginDrop;
        return matrix;
    }

    /// <summary>
    ///     The sky node's transform: the placement rule at Angle2 <see cref="SkyYawOffset" />, scale
    ///     <see cref="SkyRawScale" />, lifted <see cref="SkyLift" />: rows [0 -2 0] [0 0 2] [-2 0 0], translation
    ///     (0, 0, 270), exact. The sky drawer (0x10057890) builds E = 0x10073A70(+0xA8, +0xB2, +0xB6 - 0x4000), scales every
    ///     vertex by +0x5E with no shortcut and translates by (0, 270, 0) in (x, height, row) with no camera position, and
    ///     the sky entity's angles are always 0 (0x10026858..0x10026880), so the node is eye-relative: Shared's sky
    ///     presentation keeps a sky node's own transform and adds the camera position (ScenePresentationWorkspace).
    /// </summary>
    public static Matrix4x4 SkyMatrix { get; } = Lifted(RotationMatrix(0, 0, SkyYawOffset, SkyRawScale));

    /// <summary>
    ///     The 2D map heading of a placement: the yaw of the image of record +Z (the declared mesh forward, Assumed) under
    ///     the placement composite, projected on the ground, in radians from map +X toward map +Y (the map point of
    ///     document (x, y) is (x, -y)): <c>atan2(c0 c2, -c0 s2)</c>, the direction reversed under a negative scale; null
    ///     when the record is pitched exactly upright (c0 = 0) or the scale is 0. At Angle0 = 0 it is
    ///     <c>pi / 2 + 2 pi Angle2 / 65536</c>; the x mirror and the roll do not enter (record z is the roll's axis).
    /// </summary>
    public static double? PlacementHeading(ShadowkeyEntity placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var scale = unchecked((short)placement.RawScale);
        var (c0, _) = Turn(placement.Angle0);
        if (c0 == 0 || scale == 0)
        {
            return null;
        }

        var (c2, s2) = Turn(placement.Angle2);
        var sign = Math.Sign(scale);
        return Math.Atan2(sign * c0 * c2, sign * -c0 * s2);
    }

    /// <summary>cos and sin of a binary angle read as s16 (65,536 a turn): exact on a quarter turn, binary64 otherwise.</summary>
    private static (double Cos, double Sin) Turn(int angle)
    {
        var a = unchecked((short)angle);
        if (a % QuarterTurn == 0)
        {
            return ((a / QuarterTurn % 4 + 4) % 4) switch
            {
                0 => (1.0, 0.0),
                1 => (0.0, 1.0),
                2 => (-1.0, 0.0),
                _ => (0.0, -1.0)
            };
        }

        var theta = Math.Tau * a / AngleUnitsPerTurn;
        return (Math.Cos(theta), Math.Sin(theta));
    }

    private static Matrix4x4 Lifted(Matrix4x4 rotation)
    {
        rotation.M43 = SkyLift;
        return rotation;
    }

    /// <summary>
    ///     Resolves the game option: absent, <c>auto</c> or Shadowkey keeps the Shadowkey rows; anything else throws.
    /// </summary>
    /// <exception cref="ArgumentException">The game option names a game other than Shadowkey.</exception>
    public static void RequireShadowkey(IReadOnlyDictionary<string, string> appOptions)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        if (!appOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), nameof(BethesdaGame.Shadowkey), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The {BethesdaModelRegistration.GameOption} option '{value}' names a game other than Shadowkey, but a " +
                $"Shadowkey mesh record or zone belongs only to Shadowkey (use shadowkey or auto)."),
            nameof(appOptions));
    }

    /// <summary>One culture-invariant line for <c>mesh formats</c>: the factor, its provenance and the RE item.</summary>
    public static string DescribeRow()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Shadowkey meshes and zones: {MetersPerUnit:R} m per mesh unit | {SceneValueProvenance.Assumed} | {ReverseEngineeringItem}");
    }
}
