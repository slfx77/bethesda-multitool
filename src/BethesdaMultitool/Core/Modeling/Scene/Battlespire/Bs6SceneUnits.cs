using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Units, basis and placement transforms of the Battlespire level scene (cut-2 SCENE-3D plan, slice S1): the composed
///     document keeps the cut-1c XnGine document conventions, so every placement transform maps a mesh document (native
///     units, turned a half turn about X by the reader) into the same frame, and the writers apply the units and basis
///     once at the root.
/// </summary>
/// <remarks>
///     <para>
///         Units: the Battlespire row of <see cref="ClassicModelUnits" /> (2^-14 m per native unit, Assumed, RE-4), the
///         mesh documents' own unit. Basis: <see cref="XnGineModelBasis.Basis" /> (+Y up, +Z forward, +X right,
///         right-handed, normalized by the reader). The composer requires the caller to include every unit and basis
///         conversion in the placement transform (Shared <c>ModelScenePlacement</c>), and the scene declares the meshes'
///         own units and basis, so the transform carries only the BS6 frame's conversion.
///     </para>
///     <para>
///         The BS6 frame, read from GAME.EXE V1.5 (RE-27, 2026-10-06; capstone and unicorn on the shipped bytes, verified
///         independently): <c>POSI</c> is in WORLD units (a mesh point is native / 256 world units) with its SECOND
///         component vertical and Y DOWN, the frame the meshes are authored in. The OBJD parser stores <c>ANGS</c> as the
///         words obj+1/+3/+5 (0x243AF..0x243DC), sub_3d724 passes them sign-extended (0x3D8B0..0x3D8F7) to the rotation
///         builder sub_89004 (0x89004..0x89126), and sub_89004 builds R = Rz(Z) Rx(X) Ry(-Y) at 2,048 units per turn: the
///         Y angle NEGATED, X and Z not, applied Y first, then X, then Z, each the standard right-handed rotation of a
///         column vector. Emulated, that matches all 7,426 retail placements; the unnegated Y fails exactly the 1,718
///         whose Y is not a multiple of 1,024, and it is a 2Y error that a placement checked on its own cannot show. L8's
///         7volc ring fixes only the X sign: all 14 panels carry ANGS (512, 0, 0), so it cannot see the Y sign, and
///         inward facing survives every isometry, so it cannot see chirality either.
///     </para>
///     <para>
///         The frame (RE-27): GAME.EXE shows its native frame (+X right, +Y down, +Z into the screen at zero camera angles)
///         RIGHT-HANDED (positive projector scales at every caller, rows presented in order, the composite native-to-screen
///         determinant positive in every emulated trial; the VBE top-left raster origin is the one inferred link). The
///         XnGine reader therefore writes a native point n as d = Q n with Q = diag(1, -1, -1), the half turn about X, a
///         proper map, and the scene document uses the same Q.
///     </para>
///     <para>
///         The document transform (column vectors): a document vertex d = Q n of native point n lands at
///         Q (R (n / 256) + P) 256 = (Q R Q) d + 256 Q P, with Q R Q = Rz(-Z) Rx(X) Ry(Y), determinant +1: every placement
///         is proper and none carries a reflection. As a System.Numerics row-vector matrix that is (Q R Q) transposed with
///         the translation row (256 Px, -256 Py, -256 Pz). The rotation is evaluated in double precision with sine and
///         cosine exact on quarter turns (multiples of 512 units), then rounded to float32 once; the translation is exact
///         (every retail |POSI| is below 65,536, so 256 P is an integer below 2^24; measured maximum 49,933).
///     </para>
/// </remarks>
internal static class Bs6SceneUnits
{
    /// <summary>Native mesh units per BS6 world unit (<c>XnGineMesh.PointDivisor</c>).</summary>
    public const int NativeUnitsPerWorldUnit = 256;

    /// <summary>ANGS units in one full turn.</summary>
    public const int AngleUnitsPerTurn = 2048;

    /// <summary>ANGS units in one quarter turn, where sine and cosine are exact.</summary>
    public const int QuarterTurn = AngleUnitsPerTurn / 4;

    /// <summary>The placement rule the transforms follow.</summary>
    public const string PlacementRuleId = "bmt.battlespire.bs6.placement/2";

    /// <summary>The evidence the placement rule carries.</summary>
    public const string PlacementEvidence =
        "read from GAME.EXE V1.5 (RE-27, 2026-10-06, emulated and verified): POSI is in world units (mesh native / 256) " +
        "with the second component vertical and Y down; ANGS is 2,048 units per turn, the words obj+1/+3/+5 " +
        "(0x243AF..0x243DC) passed sign-extended (0x3D8B0..0x3D8F7) to sub_89004 (0x89004..0x89126), which builds " +
        "Rz(Z) Rx(X) Ry(-Y): Y negated, X and Z not (all 7,426 retail placements; the unnegated Y fails the 1,718 " +
        "whose Y is not a multiple of 1,024; L8's 7volc ring fixes only the X sign); GAME.EXE shows its native frame " +
        "right-handed, so the document frame is the XnGine reader's half turn Q = diag(1, -1, -1) and a placement is " +
        "(Q R Q) d + 256 Q P, determinant +1";

    /// <summary>The scene document's units: the Battlespire mesh row, with the scene's own evidence in front.</summary>
    public static SceneUnits Units { get; } = CreateUnits();

    /// <summary>The scene document's basis: the XnGine reader's normalized +Y-up basis.</summary>
    public static SceneSourceBasis Basis => XnGineModelBasis.Basis;

    /// <summary>
    ///     The document-space placement transform of one object (see the type remarks), as a row-vector matrix.
    /// </summary>
    /// <param name="position">The object's POSI, in world units.</param>
    /// <param name="angles">The object's ANGS, in 2,048 units per turn.</param>
    /// <returns>The affine transform from the mesh document into the scene document.</returns>
    public static Matrix4x4 PlacementMatrix(Bs6Vector position, Bs6Vector angles)
    {
        var rotation = Rotation(angles);

        // D = Q R Q with Q = diag(1, -1, -1); the row-vector matrix holds D transposed (M[i][j] = D[j][i]).
        double[] halfTurn = [1, -1, -1];
        var d = new double[3, 3];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                d[r, c] = halfTurn[r] * rotation[r, c] * halfTurn[c];
            }
        }

        return new Matrix4x4(
            (float)d[0, 0], (float)d[1, 0], (float)d[2, 0], 0f,
            (float)d[0, 1], (float)d[1, 1], (float)d[2, 1], 0f,
            (float)d[0, 2], (float)d[1, 2], (float)d[2, 2], 0f,
            Translation(position.X), -Translation(position.Y), -Translation(position.Z), 1f);
    }

    /// <summary>The document-space transform of a flat: its POSI alone (a flat carries no ANGS).</summary>
    /// <param name="position">The flat's POSI, in world units.</param>
    /// <returns>The translation (256 Px, -256 Py, -256 Pz), the flat's POSI under Q.</returns>
    public static Matrix4x4 FlatMatrix(Bs6Vector position)
    {
        return Matrix4x4.CreateTranslation(Translation(position.X), -Translation(position.Y),
            -Translation(position.Z));
    }

    /// <summary>
    ///     The placement rotation in GAME.EXE's native frame, R = Rz(Z) Rx(X) Ry(-Y) (a mesh point n lands at
    ///     R (n / 256) + POSI, see the type remarks), as nine float32s row by row (R[r][c] at 3 r + c), each rounded once
    ///     from the double-precision product <see cref="PlacementMatrix" /> uses: what the lit world view moves a level's
    ///     point lights into a placed mesh's frame with (<c>BattlespirePointLighting.TryList</c>). GAME.EXE builds its own
    ///     float32 matrix from its sine table, so the last bit of an entry can differ.
    /// </summary>
    /// <param name="angles">The object's ANGS, in 2,048 units per turn.</param>
    /// <returns>R, row by row.</returns>
    public static float[] NativeRotation(Bs6Vector angles)
    {
        var rotation = Rotation(angles);
        var values = new float[9];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                values[r * 3 + c] = (float)rotation[r, c];
            }
        }

        return values;
    }

    /// <summary>
    ///     The sine and cosine of an ANGS value: exact (0 or +-1) on every quarter turn, else <see cref="Math.SinCos" /> of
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

    /// <summary>A POSI component in native units, as float32 (exact while |256 v| is below 2^24).</summary>
    private static float Translation(int worldUnits)
    {
        return (float)((double)worldUnits * NativeUnitsPerWorldUnit);
    }

    /// <summary>R = Rz(Z) Rx(X) Ry(-Y) in double precision, GAME.EXE's sub_89004 (see the type remarks).</summary>
    private static double[,] Rotation(Bs6Vector angles)
    {
        var (sx, cx) = SinCos(angles.X);
        var (sy, cy) = SinCos(angles.Y);
        var (sz, cz) = SinCos(angles.Z);

        // Column-vector rotations of GAME.EXE's sub_89004, Rz(Z) Rx(X) Ry(-Y): Rx (y' = c y - s z), Ry(-Y)
        // (x' = c x - s z; the sine's sign is written into the matrix, so no angle is negated), Rz (x' = c x - s y).
        double[,] rx = { { 1, 0, 0 }, { 0, cx, -sx }, { 0, sx, cx } };
        double[,] ry = { { cy, 0, -sy }, { 0, 1, 0 }, { sy, 0, cy } };
        double[,] rz = { { cz, -sz, 0 }, { sz, cz, 0 }, { 0, 0, 1 } };
        return Multiply(rz, Multiply(rx, ry));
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
        var mesh = ClassicModelUnits.For(BethesdaGame.Battlespire);
        return new SceneUnits(mesh.MetersPerUnit, mesh.Provenance,
            "scene document in the placed meshes' native units (POSI world units x 256, " + PlacementRuleId + "): " +
            mesh.Evidence);
    }
}
