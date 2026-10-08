using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Units;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Units, frame and placement transforms of the Daggerfall RMB exterior scene (cut-2 SCENE-3D plan, slice S4), in the
///     cut-1c XnGine document conventions the RDB scene uses (<see cref="DaggerfallSceneUnits" />): every placement
///     transform maps a mesh document (native units, normalized by the reader to (X, -Y, -Z)) into the same frame, and the
///     writers apply the units and basis once at the root.
/// </summary>
/// <remarks>
///     <para>
///         The engine's block, read from FALL.EXE (RE-26, 2026-10-06; <c>docs/formats/daggerfall-fall-exe-scene-placement-
///         20261006.md</c> section 4): load_city_blocks puts a block at grid column c and row r at X0 = c &lt;&lt; 12 and
///         Z0 = (r + 1) &lt;&lt; 12, the block's FAR edge (0x1ED26..0x1ED4F, before the location base); sub_1E854 places a
///         sub-block at X = X0 + slot.x and Z = Z0 - slot.z (0x1E88E..0x1E8C1), the only reflection on the RMB path;
///         sub_84A7C turns a sub-block model's offset by the sub-block's Ry(-yaw) through sub_8302D (x' = c x - s z,
///         z' = s x + c z) and adds it unreflected (0x84BFF..0x84C2B), and adds the sub-block's yaw to the model's
///         (0x84CB3..0x84CBC), so the mesh turns by Ry(-(model yaw + sub-block yaw)); the block's own (misc) models and flats
///         are added to (X0, Z0) with no turn and no mirror (0x1EA48..0x1EA67, 0x1EAB2..0x1EAC6). Every yaw is 2,048 units
///         per turn and Y is down. So the engine places a sub-block model's native point n at
///         W = (X0 + slot.x, y, Z0 - slot.z) + Ry(-theta) (Pm + Ry(-psi) n / 256) block units, theta the sub-block's yaw,
///         psi the model's, Pm its offset; and a misc object at (X0 + x, y, Z0 + z).
///     </para>
///     <para>
///         The document frame (<see cref="FrameEvidence" />): the RDB scene's map, s = 256 (Q W + (0, 0, 4096)) with
///         Q = diag(1, -1, -1), the block side being 4,096 here: the block at column 0, row 0 spans x and z from 0 to
///         4096 x 256, its far edge at z = 0; a block at (c, r) lands at (4096 c, 0, -4096 r) x 256 (Z NEGATED, X not, as
///         in the dungeon grid); and a mesh is placed by Q R Q, a rotation (determinant +1), with R = Ry(-yaw) (an RMB model
///         record carries one rotation word, +0x34; the words beside it are zero on every retail exterior model, and on a
///         misc model +0x36 is that dword's high word, 0 or -1, which the engine's 0x7FF mask discards). The rotation comes
///         from <see cref="DaggerfallSceneUnits.ModelMatrix" /> (double precision, exact on quarter turns, rounded once to
///         float32); a translation is 256 times the engine position, exact while it stays below 2^24 in magnitude, which
///         <see cref="MaximumGridSide" /> keeps.
///     </para>
///     <para>
///         Not modeled (stated, never guessed): the terrain height FALL.EXE adds to a misc object's Y (sub_14B45B), the
///         vertical rule of sub-block models (0x84C38..0x84CB0; 981 retail exterior models have y != 0, 979 of them type
///         67, and the stored y is used as the legacy assembler uses it), and the location base and row order a city's
///         layout applies (sub_888C2, sub_88551, the row flip at 0x1ED7A..0x1ED90): <see cref="Translation" /> takes the
///         engine's (column, row) as given.
///     </para>
/// </remarks>
internal static class DaggerfallRmbSceneUnits
{
    /// <summary>The side of one RMB block in block units (load_city_blocks shifts the column and row by 12).</summary>
    public const int BlockSide = DaggerfallRmbBlock.UnitsPerBlock;

    /// <summary>
    ///     The most grid columns and rows a location may span: 16 keeps every translation (256 x 4,096 x 16 = 2^24) exact in
    ///     float32 (Assumed bound; retail locations span at most 8 x 8).
    /// </summary>
    public const int MaximumGridSide = 16;

    /// <summary>The placement rule the transforms follow.</summary>
    public const string PlacementRuleId = "bmt.daggerfall.rmb.placement/1";

    /// <summary>The evidence the placement rule carries.</summary>
    public const string PlacementEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-26, 2026-10-06): load_city_blocks puts a block's origin at " +
        "X0 = col << 12 and Z0 = (row + 1) << 12, its far edge (0x1ED26..0x1ED4F); sub_1E854 places a sub-block at " +
        "(X0 + slot.x, Z0 - slot.z) (0x1E88E..0x1E8C1), the RMB path's only reflection; sub_84A7C turns a model's offset " +
        "by the sub-block's Ry(-yaw) (sub_8302D: x' = c x - s z, z' = s x + c z; emulated on 304 cases within 1.97 units, " +
        "Ry(+yaw) 7,888 off), adds it unreflected (0x84BFF..0x84C2B) and adds the sub-block yaw to the model's " +
        "(0x84CB3..0x84CBC), the mesh rendering through build_rotation_3x3 (0x137000), Ry(-Y) at 2,048 units per turn; " +
        "the block's own models and flats are added to (X0, Z0) with no turn or mirror (0x1EA48..0x1EA67, " +
        "0x1EAB2..0x1EAC6); the engine composition keeps all 9,982 retail exterior sub-block models inside their block " +
        "square (z 8 to 4,032); in the document frame (native units, Q = diag(1, -1, -1)) a model is (Q R Q) d + " +
        "256 (X + 4096 col, -Y, 4096 - Z - 4096 row) with (X, Y, Z) the engine position in its block, a rotation " +
        "(determinant +1); a flat is that translation with no rotation";

    /// <summary>The misc-model rotation rule (an inference, said plainly).</summary>
    public const string MiscRotationRuleId = "bmt.daggerfall.rmb.misc-rotation/1";

    /// <summary>The evidence of <see cref="MiscRotationRuleId" />.</summary>
    public const string MiscRotationEvidence =
        "inferred, not read: a block's own (misc) model is the same 66-byte record as a sub-block model, whose only " +
        "rotation word is the dword at +0x34 that sub_84A7C adds the sub-block yaw to before the model renders through " +
        "build_rotation_3x3 (Ry(-Y)); the misc loader (0x1EA48..0x1EA80) moves the record's position and adds the " +
        "terrain height but was not read past that, so the misc mesh is placed by Ry(-yaw) of its own +0x34 word, the " +
        "one model render path FALL.EXE is known to have; 4,283 of the 9,153 retail misc models carry a non-zero yaw";

    /// <summary>The frame rule: one statement of the scene's proper frame (see <see cref="FrameEvidence" />).</summary>
    public const string FrameRuleId = "bmt.daggerfall.rmb.frame/1";

    /// <summary>Why the scene frame and every placement are proper.</summary>
    public const string FrameEvidence =
        "the RDB scene's frame (" + DaggerfallSceneUnits.FrameRuleId + ", read from FALL.EXE, RE-26): the engine displays " +
        "its native frame right-handed and the cut-1c reader normalizes a native mesh point n to Q n with " +
        "Q = diag(1, -1, -1), so the scene maps the engine's block W (block units) the same way, 256 (Q W + (0, 0, 4096)), " +
        "the RMB block side being 4,096; every model placement is Q R Q, a rotation, a flat only moves, and the scene is a " +
        "proper image of the engine's block (the sub-block's far-edge reflection is the engine's own placement, applied " +
        "to positions, never to a mesh)";

    /// <summary>The scene document's units: the Daggerfall mesh row, with the RMB scene's own evidence in front.</summary>
    public static SceneUnits Units { get; } = CreateUnits();

    /// <summary>The engine position of a sub-block model in its block (see the type remarks), in block units, Y down.</summary>
    /// <param name="sub">The sub-block.</param>
    /// <param name="model">One of its exterior models.</param>
    /// <returns>(slot.x + c x - s z, y, 4096 - slot.z + s x + c z), (s, c) the sine and cosine of the sub-block's yaw.</returns>
    public static (double X, double Y, double Z) SubBlockModelPosition(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model)
    {
        ArgumentNullException.ThrowIfNull(sub);
        var (s, c) = DaggerfallSceneUnits.SinCos(sub.YRotation);
        return (sub.XPos + (c * model.XPos - s * model.ZPos), model.YPos,
            BlockSide - (double)sub.ZPos + (s * model.XPos + c * model.ZPos));
    }

    /// <summary>The yaw a sub-block model's mesh turns by: the model's plus the sub-block's, reduced to one turn.</summary>
    /// <param name="sub">The sub-block.</param>
    /// <param name="model">One of its exterior models.</param>
    /// <returns>The yaw in [0, 2048).</returns>
    public static int SubBlockModelYaw(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model)
    {
        ArgumentNullException.ThrowIfNull(sub);
        return Reduce((long)model.YRotation + sub.YRotation);
    }

    /// <summary>The document-space transform of a sub-block's exterior model, as a row-vector matrix.</summary>
    /// <param name="sub">The sub-block.</param>
    /// <param name="model">One of its exterior models.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>(Q Ry(-(psi + theta)) Q) with the translation 256 (X + 4096 col, -Y, 4096 - Z - 4096 row).</returns>
    public static Matrix4x4 SubBlockModelMatrix(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model, int column, int row)
    {
        var (x, y, z) = SubBlockModelPosition(sub, model);
        return Placement(SubBlockModelYaw(sub, model), x, y, z, column, row);
    }

    /// <summary>The document-space transform of one of the block's own (misc) models, as a row-vector matrix.</summary>
    /// <param name="model">The misc model.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>(Q Ry(-psi) Q) with the translation of the engine position (x, y, 4096 + z).</returns>
    public static Matrix4x4 MiscModelMatrix(DaggerfallRmbModel model, int column, int row)
    {
        return Placement(Reduce(model.YRotation), model.XPos, model.YPos, BlockSide + (double)model.ZPos, column, row);
    }

    /// <summary>The document-space transform of one of the block's own (misc) flats: its translation alone.</summary>
    /// <param name="flat">The misc flat.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>The translation of the engine position (x, y, 4096 + z).</returns>
    public static Matrix4x4 MiscFlatMatrix(DaggerfallRmbFlat flat, int column, int row)
    {
        return Matrix4x4.CreateTranslation(Translation(flat.XPos, flat.YPos, BlockSide + (double)flat.ZPos, column,
            row));
    }

    /// <summary>
    ///     The document-space translation of an engine position in a block: 256 (x + 4096 col, -y, 4096 - z - 4096 row).
    /// </summary>
    /// <param name="x">The engine X in the block (block units).</param>
    /// <param name="y">The engine Y (block units, down).</param>
    /// <param name="z">The engine Z in the block (block units, the far edge at 4,096).</param>
    /// <param name="column">The block's grid column.</param>
    /// <param name="row">The block's grid row.</param>
    /// <returns>The translation in native document units.</returns>
    public static Vector3 Translation(double x, double y, double z, int column, int row)
    {
        var tx = (x + (double)BlockSide * column) * DaggerfallSceneUnits.NativeUnitsPerBlockUnit;
        var ty = -y * DaggerfallSceneUnits.NativeUnitsPerBlockUnit;
        var tz = ((double)BlockSide - z - (double)BlockSide * row) * DaggerfallSceneUnits.NativeUnitsPerBlockUnit;
        return new Vector3((float)tx, (float)ty, (float)tz);
    }

    /// <summary>
    ///     The document-space offset of a block at a grid cell relative to the same block read alone: (4096 col, 0,
    ///     -4096 row) x 256. A location too large for one composition places each block's own document by it.
    /// </summary>
    /// <param name="column">The block's grid column.</param>
    /// <param name="row">The block's grid row.</param>
    /// <returns>The translation.</returns>
    public static Matrix4x4 BlockOffset(int column, int row)
    {
        return Matrix4x4.CreateTranslation(Translation(0, 0, BlockSide, column, row));
    }

    private static Matrix4x4 Placement(int yaw, double x, double y, double z, int column, int row)
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, yaw, 0, 0, 0);
        matrix.Translation = Translation(x, y, z, column, row);
        return matrix;
    }

    private static int Reduce(long units)
    {
        return (int)((units % DaggerfallSceneUnits.AngleUnitsPerTurn + DaggerfallSceneUnits.AngleUnitsPerTurn) %
                     DaggerfallSceneUnits.AngleUnitsPerTurn);
    }

    private static SceneUnits CreateUnits()
    {
        var mesh = ClassicModelUnits.For(BethesdaGame.Daggerfall);
        return new SceneUnits(mesh.MetersPerUnit, mesh.Provenance,
            "scene document in the placed meshes' native units (block units x 256, " + PlacementRuleId + "): " +
            mesh.Evidence);
    }
}
