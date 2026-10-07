using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Units, basis and placement transforms of the Daggerfall dungeon scenes (cut-2 SCENE-3D plan, slice S3): the composed
///     document keeps the cut-1c XnGine document conventions, so every placement transform maps a mesh document (native
///     units, normalized by the reader to (X, -Y, -Z)) into the same frame, and the writers apply the units and basis once
///     at the root.
/// </summary>
/// <remarks>
///     <para>
///         Units: the Daggerfall row of <see cref="ClassicModelUnits" /> (1/10,240 m per native unit, Assumed, RE-2), the
///         mesh documents' own unit; a block unit is 256 native units. Basis: <see cref="XnGineModelBasis.Basis" /> (+Y up,
///         +Z forward, right-handed, normalized by the reader). The composer requires the caller to include every unit and
///         basis conversion in the placement transform (Shared <c>ModelScenePlacement</c>), and the scene declares the
///         meshes' own units and basis, so the transform carries only the block frame's conversion.
///     </para>
///     <para>
///         The block frame, read from FALL.EXE (1.07 and 1.0; RE-26, 2026-10-06): an object's X, Y, Z are block units with
///         Y DOWN, placed with no component negated (rdb_parse_objects 0x366B1..0x3670D); its model resource's X, Y and Z
///         rotations are 2,048 units per turn (a stored value is DIVIDED by 5.68889 to give degrees, never multiplied) and
///         build_rotation_3x3 (0x137000) turns them into R = Rz(Z) Rx(X) Ry(-Y): Y NEGATED, X and Z not, applied Y first,
///         then X, then Z, each the standard right-handed rotation; and a dungeon block at grid cell (X, Z) is offset by
///         +2048 X and +2048 Z natively. In column vectors the engine places a native mesh point n at
///         w = R n / 256 + P + (2048 X, 0, 2048 Z) block units.
///     </para>
///     <para>
///         The document frame (<see cref="FrameEvidence" />): FALL.EXE displays its native frame right-handed, so the
///         reader normalizes a native point by Q = diag(1, -1, -1), a half turn about X (d = Q n, +Y up), and the scene maps
///         the engine's world the same way, s = 256 (Q w + (0, 0, 2048)): the block's far z edge lands at z = 0, a dungeon
///         block at grid (X, Z) lands at (2048 X, 0, -2048 Z) (Z NEGATED, X not), and a document vertex d lands at
///         s = (Q R Q) d + 256 (Px + 2048 X, -Py, 2048 - Pz - 2048 Z). The linear part Q R Q is a rotation (determinant +1),
///         so every model placement is proper and the scene is a proper image of the engine's world: nothing is reflected,
///         in the scene or in a placement. As a System.Numerics row-vector matrix that is (Q R Q) transposed with the
///         translation row. The rotation is evaluated in double precision with sine and cosine exact on quarter turns (512
///         units), then rounded to float32 once; the translation is exact (256 times an integer below 2^16 in magnitude,
///         below 2^24).
///     </para>
///     <para>
///         A flat is a camera-facing billboard: its transform is the same translation with an identity rotation.
///     </para>
/// </remarks>
internal static class DaggerfallSceneUnits
{
    /// <summary>
    ///     Native mesh units per block unit (<c>XnGineMesh.PointDivisor</c>; FALL.EXE shifts block positions left by 8 before
    ///     the vertex transform, 0x1401E8..0x140212).
    /// </summary>
    public const int NativeUnitsPerBlockUnit = 256;

    /// <summary>Rotation units in one full turn.</summary>
    public const int AngleUnitsPerTurn = 2048;

    /// <summary>Rotation units in one quarter turn, where sine and cosine are exact.</summary>
    public const int QuarterTurn = AngleUnitsPerTurn / 4;

    /// <summary>The side of one dungeon block in block units, the frame's z offset and the grid step.</summary>
    public const int BlockSide = DaggerfallRdbBlock.UnitsPerBlock;

    /// <summary>The placement rule the transforms follow.</summary>
    public const string PlacementRuleId = "bmt.daggerfall.rdb.placement/2";

    /// <summary>The evidence the placement rule carries.</summary>
    public const string PlacementEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-26, 2026-10-06, capstone + unicorn): rdb_parse_objects " +
        "(0x366B1..0x3670D) places an object at base + (x + 2048 gx, y, z + 2048 gz) block units, Y down, nothing " +
        "negated, and its model resource's dwords +0/+4/+8 are the X, Y and Z rotations (0x3634C..0x36364); " +
        "build_rotation_3x3 (0x137000) builds Rz(Z) Rx(X) Ry(-Y) at 2,048 units per turn (divide by 5.68889 for degrees, " +
        "never multiply): Y NEGATED, X and Z not, applied Y then X then Z; one block unit is 256 native units " +
        "(0x1401E8..0x140212); emulated through 0xC7F14, Ry(-Y) matches 22,961/22,961 retail RDB placements and the " +
        "unnegated Y 11,587 (failing exactly the 11,374 with Y % 1024 != 0), X negated 22,548, Z negated 22,476, the " +
        "reversed order 22,490; in the document frame (native units, Q = diag(1, -1, -1), the reader's normalization) a " +
        "model is (Q R Q) d + 256 (Px + 2048 X, -Py, 2048 - Pz - 2048 Z), a rotation (determinant +1), a dungeon block at " +
        "grid (X, Z) landing at (2048 X, 0, -2048 Z); a flat is that translation with no rotation";

    /// <summary>The frame rule: one statement of the scene's proper frame (see <see cref="FrameEvidence" />).</summary>
    public const string FrameRuleId = "bmt.daggerfall.rdb.frame/1";

    /// <summary>
    ///     Why the scene frame and every placement are proper: FALL.EXE's display chirality (RE-26) and the reader's
    ///     normalization of a native point by Q = diag(1, -1, -1).
    /// </summary>
    public const string FrameEvidence =
        "read from FALL.EXE (RE-26, 2026-10-06): the engine displays its native frame (+X right, +Y down, +Z forward) " +
        "right-handed (view scales and Kx/Ky positive at every set_projection caller, 0x12A2D0; the projector maps " +
        "sx = cx + x Kx / z, sy = cy + y Ky / z with z > 0 in front, 0x14059E..0x1405D8; the back buffer is copied to " +
        "0xA0000 row by row in order, 0x14398A..0x1439A3, under BIOS mode 13h, 0x14389D, whose top-left raster is the " +
        "one inferred link); the cut-1c reader normalizes a native mesh point n to Q n with Q = diag(1, -1, -1), a half " +
        "turn about X, keeping each face's stored corner order, and the scene maps the engine's world w (block units) " +
        "the same way, 256 (Q w + (0, 0, 2048)), so every model placement is Q R Q, a rotation (determinant +1), a flat " +
        "only moves, and the scene is a proper image of the engine's world (measured: it fits the emulated engine world " +
        "with L = diag(1, -1, -1), det +1, rms 0, on Privateer's Hold, Scourg Barrow, Wayrest and The House of " +
        "Moringyth); nothing is reflected, so no reflected-face rule is declared and no writer needs a negative scale";

    /// <summary>The scene document's units: the Daggerfall mesh row, with the scene's own evidence in front.</summary>
    public static SceneUnits Units { get; } = CreateUnits();

    /// <summary>The scene document's basis: the XnGine reader's normalized +Y-up basis.</summary>
    public static SceneSourceBasis Basis => XnGineModelBasis.Basis;

    /// <summary>The document-space transform of one model placement (see the type remarks), as a row-vector matrix.</summary>
    /// <param name="x">The object's X in block units.</param>
    /// <param name="y">The object's Y in block units (down).</param>
    /// <param name="z">The object's Z in block units.</param>
    /// <param name="xRotation">The model resource's X rotation, 2,048 units per turn.</param>
    /// <param name="yRotation">
    ///     The model resource's Y rotation, 2,048 units per turn, applied negated (Ry(-Y)) as FALL.EXE applies
    ///     it.
    /// </param>
    /// <param name="zRotation">The model resource's Z rotation, 2,048 units per turn.</param>
    /// <param name="gridX">The dungeon grid column (0 for a single block).</param>
    /// <param name="gridZ">The dungeon grid row (0 for a single block).</param>
    /// <returns>The affine transform from the mesh document into the scene document.</returns>
    public static Matrix4x4 ModelMatrix(int x, int y, int z, int xRotation, int yRotation, int zRotation, int gridX,
        int gridZ)
    {
        var (sx, cx) = SinCos(xRotation);
        var (sy, cy) = SinCos(yRotation);
        var (sz, cz) = SinCos(zRotation);

        // Column-vector rotations as FALL.EXE builds them (build_rotation_3x3 0x137000: Rz(C) Rx(A) Ry(-B)): Rx
        // (y' = c y - s z), Ry of the NEGATED Y angle (x' = c x - s z, z' = s x + c z), Rz (x' = c x - s y). The sine's
        // sign is written into the matrix rather than negating the angle, so int.MinValue never overflows.
        double[,] rx = { { 1, 0, 0 }, { 0, cx, -sx }, { 0, sx, cx } };
        double[,] ry = { { cy, 0, -sy }, { 0, 1, 0 }, { sy, 0, cy } };
        double[,] rz = { { cz, -sz, 0 }, { sz, cz, 0 }, { 0, 0, 1 } };
        var rotation = Multiply(rz, Multiply(rx, ry));

        // D = Q R Q with Q = diag(1, -1, -1): the scene frame on the left, the reader's normalization on the right; the
        // row-vector matrix holds D transposed (M[i][j] = D[j][i]).
        double[] frame = [1, -1, -1];
        var d = new double[3, 3];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                d[r, c] = frame[r] * rotation[r, c] * frame[c];
            }
        }

        var translation = Translation(x, y, z, gridX, gridZ);
        return new Matrix4x4(
            (float)d[0, 0], (float)d[1, 0], (float)d[2, 0], 0f,
            (float)d[0, 1], (float)d[1, 1], (float)d[2, 1], 0f,
            (float)d[0, 2], (float)d[1, 2], (float)d[2, 2], 0f,
            translation.X, translation.Y, translation.Z, 1f);
    }

    /// <summary>The document-space transform of a flat: its translation alone (a billboard carries no rotation).</summary>
    /// <param name="x">The flat's X in block units.</param>
    /// <param name="y">The flat's Y in block units (down).</param>
    /// <param name="z">The flat's Z in block units.</param>
    /// <param name="gridX">The dungeon grid column (0 for a single block).</param>
    /// <param name="gridZ">The dungeon grid row (0 for a single block).</param>
    /// <returns>The translation.</returns>
    public static Matrix4x4 FlatMatrix(int x, int y, int z, int gridX, int gridZ)
    {
        return Matrix4x4.CreateTranslation(Translation(x, y, z, gridX, gridZ));
    }

    /// <summary>
    ///     The document-space translation of an object's position: 256 (x + 2048 X, -y, 2048 - z - 2048 Z), exact in
    ///     float32 while each component stays below 2^24 in magnitude.
    /// </summary>
    /// <param name="x">The X in block units.</param>
    /// <param name="y">The Y in block units (down).</param>
    /// <param name="z">The Z in block units.</param>
    /// <param name="gridX">The dungeon grid column.</param>
    /// <param name="gridZ">The dungeon grid row.</param>
    /// <returns>The translation in native document units.</returns>
    public static Vector3 Translation(int x, int y, int z, int gridX, int gridZ)
    {
        var tx = ((double)x + (double)BlockSide * gridX) * NativeUnitsPerBlockUnit;
        var ty = -(double)y * NativeUnitsPerBlockUnit;
        var tz = ((double)BlockSide - z - (double)BlockSide * gridZ) * NativeUnitsPerBlockUnit;
        return new Vector3((float)tx, (float)ty, (float)tz);
    }

    /// <summary>
    ///     The sine and cosine of a rotation value: exact (0 or +-1) on every quarter turn, else <see cref="Math.SinCos" /> of
    ///     2 pi units / 2,048 in double precision.
    /// </summary>
    /// <param name="units">The angle in 2,048 units per turn (any integer; reduced modulo a turn).</param>
    /// <returns>The sine and the cosine.</returns>
    public static (double Sin, double Cos) SinCos(int units)
    {
        var reduced = (int)(((long)units % AngleUnitsPerTurn + AngleUnitsPerTurn) % AngleUnitsPerTurn);
        if (reduced % QuarterTurn == 0)
        {
            return (reduced / QuarterTurn) switch
            {
                0 => (0d, 1d),
                1 => (1d, 0d),
                2 => (0d, -1d),
                _ => (-1d, 0d)
            };
        }

        return Math.SinCos(2 * Math.PI * reduced / AngleUnitsPerTurn);
    }

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        var product = new double[3, 3];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                product[r, c] = a[r, 0] * b[0, c] + a[r, 1] * b[1, c] + a[r, 2] * b[2, c];
            }
        }

        return product;
    }

    private static SceneUnits CreateUnits()
    {
        var mesh = ClassicModelUnits.For(BethesdaGame.Daggerfall);
        return new SceneUnits(mesh.MetersPerUnit, mesh.Provenance,
            "scene document in the placed meshes' native units (block units x 256, " + PlacementRuleId + "): " +
            mesh.Evidence);
    }
}
