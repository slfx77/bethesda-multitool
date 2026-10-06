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
///     units, Y negated by the reader) into the same frame, and the writers apply the units and basis once at the root.
/// </summary>
/// <remarks>
///     <para>
///         Units: the Battlespire row of <see cref="ClassicModelUnits" /> (2^-14 m per native unit, Assumed, RE-4), the
///         mesh documents' own unit. Basis: <see cref="XnGineModelBasis.Basis" /> (+Y up, +Z forward, right-handed,
///         normalized by the reader). The composer requires the caller to include every unit and basis conversion in the
///         placement transform (Shared <c>ModelScenePlacement</c>), and the scene declares the meshes' own units and basis,
///         so the transform carries only the BS6 frame's conversion.
///     </para>
///     <para>
///         The BS6 frame (measured, CLAUDE.md and <c>Bs6SceneAssembler</c>): <c>POSI</c> is in WORLD units (a mesh point is
///         native / 256 world units) with its SECOND component vertical and Y DOWN, the frame the meshes are authored in.
///         <c>ANGS</c> is 2,048 units per turn, component k a rotation about axis k, UNNEGATED, applied Y first, then X,
///         then Z, each the standard right-handed rotation (System.Numerics' <c>CreateRotationX/Y/Z</c>, which the legacy
///         assembler multiplies). This type re-states that math rather than calling the legacy assembler.
///     </para>
///     <para>
///         The document transform (column vectors, F = diag(1, -1, 1) the reader's Y negation): a document vertex
///         d = F n of native point n lands at F (R (n / 256) + P) 256 = (F R F) d + 256 F P, with R = Rz Rx Ry. As a
///         System.Numerics row-vector matrix that is (F R F) transposed with the translation row (256 Px, -256 Py,
///         256 Pz). The rotation is evaluated in double precision with sine and cosine exact on quarter turns (multiples of
///         512 units), then rounded to float32 once; the translation is exact (every retail |POSI| is below 65,536, so
///         256 P is an integer below 2^24; measured maximum 49,933).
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
    public const string PlacementRuleId = "bmt.battlespire.bs6.placement/1";

    /// <summary>The evidence the placement rule carries.</summary>
    public const string PlacementEvidence =
        "POSI is in world units (mesh native / 256) with the second component vertical and Y down; ANGS is 2,048 units " +
        "per turn, components about X, Y and Z, unnegated, applied Y then X then Z (measured: CLAUDE.md, Bs6SceneAssembler; " +
        "L8's 7volc ring stands up and faces inward); in the document frame (native units, Y negated) a placement is " +
        "(F R F) d + 256 F P with F = diag(1, -1, 1)";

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
        var (sx, cx) = SinCos(angles.X);
        var (sy, cy) = SinCos(angles.Y);
        var (sz, cz) = SinCos(angles.Z);

        // Column-vector rotations: Rx (y' = c y - s z), Ry (x' = c x + s z), Rz (x' = c x - s y).
        double[,] rx = { { 1, 0, 0 }, { 0, cx, -sx }, { 0, sx, cx } };
        double[,] ry = { { cy, 0, sy }, { 0, 1, 0 }, { -sy, 0, cy } };
        double[,] rz = { { cz, -sz, 0 }, { sz, cz, 0 }, { 0, 0, 1 } };
        var rotation = Multiply(rz, Multiply(rx, ry));

        // D = F R F; the row-vector matrix holds D transposed (M[i][j] = D[j][i]).
        double[] flip = [1, -1, 1];
        var d = new double[3, 3];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                d[r, c] = flip[r] * rotation[r, c] * flip[c];
            }
        }

        return new Matrix4x4(
            (float)d[0, 0], (float)d[1, 0], (float)d[2, 0], 0f,
            (float)d[0, 1], (float)d[1, 1], (float)d[2, 1], 0f,
            (float)d[0, 2], (float)d[1, 2], (float)d[2, 2], 0f,
            Translation(position.X), -Translation(position.Y), Translation(position.Z), 1f);
    }

    /// <summary>The document-space transform of a flat: its POSI alone (a flat carries no ANGS).</summary>
    /// <param name="position">The flat's POSI, in world units.</param>
    /// <returns>The translation (256 Px, -256 Py, 256 Pz).</returns>
    public static Matrix4x4 FlatMatrix(Bs6Vector position)
    {
        return Matrix4x4.CreateTranslation(Translation(position.X), -Translation(position.Y), Translation(position.Z));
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
