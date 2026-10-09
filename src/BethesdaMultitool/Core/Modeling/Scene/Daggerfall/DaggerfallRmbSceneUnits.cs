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
///         (0x84CB3..0x84CBC). Every angle is 2,048 units per turn and Y is down.
///     </para>
///     <para>
///         Rotation and height, read from FALL.EXE 1.07 and the 1.0 CD and independently verified (RE-31, 2026-10-08;
///         <c>docs/formats/daggerfall-fall-exe-rmb-content-20261008.md</c>): every RMB model, a sub-block's or the block's
///         own (misc), renders through setup_model_instance, which hands the record's dwords at +0x30, +0x34 and +0x38
///         (A, B, C, each masked to 11 bits) to build_rotation_3x3, R = Rz(C) Rx(A) Ry(-B) (<see cref="MiscRotationEvidence" />);
///         a sub-block model's B already holds the sub-block's yaw. Heights (<see cref="VerticalEvidence" />): a misc model
///         or flat at H + y, a sub-block model or flat at H(slot) - 6 + y (FALL.EXE 1.0: - 4), H the terrain height under
///         it; inside a location FALL.EXE flattens the terrain under the city to one height, so a block document takes
///         H = 0, its ground plane (<see cref="GroundHeight" />). A sub-block flat composes like a model offset
///         (<see cref="SubBlockFlatPosition" />). So the engine places a sub-block model's native point n at
///         W = (X0 + slot.x, -6 + y, Z0 - slot.z) + Ry(-theta) (Pxz) + R(A, B + theta, C) n / 256 block units, theta the
///         sub-block's yaw and Pxz the model's (x, z) offset; a misc model at (X0 + x, y, Z0 + z) + R(A, B, C) n / 256.
///     </para>
///     <para>
///         The document frame (<see cref="FrameEvidence" />): the RDB scene's map, s = 256 (Q W + (0, 0, 4096)) with
///         Q = diag(1, -1, -1), the block side being 4,096 here: the block at column 0, row 0 spans x and z from 0 to
///         4096 x 256, its far edge at z = 0; a block at (c, r) lands at (4096 c, 0, -4096 r) x 256 (Z NEGATED, X not, as
///         in the dungeon grid); and a mesh is placed by Q R Q, a rotation (determinant +1). The rotation comes from
///         <see cref="DaggerfallSceneUnits.ModelMatrix" /> (double precision, exact on quarter turns, rounded once to
///         float32); a translation is 256 times the engine position, exact while it stays below 2^24 in magnitude, which
///         <see cref="MaximumGridSide" /> keeps.
///     </para>
///     <para>
///         Not modeled (stated, never guessed): the absolute terrain height of a location (the flattened height depends on
///         the generated terrain); FALL.EXE 1.07's lift of a sub-block model with y &gt; 0 and ObjectId1 &gt; 10 by its
///         mesh's height (0x84C38..0x84CA4; no retail exterior model meets it, <see cref="WouldLift" />); and the location
///         base and row order a city's layout applies (sub_888C2, sub_88551): <see cref="Translation" /> takes the engine's
///         (column, row) as given.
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

    /// <summary>
    ///     The terrain height H a block document places on: 0, the document's ground plane (inside a location FALL.EXE
    ///     flattens the terrain under the city to one height, sub_88281; see <see cref="VerticalEvidence" />).
    /// </summary>
    public const int GroundHeight = 0;

    /// <summary>
    ///     The block units FALL.EXE 1.07 raises a sub-block's models and flats above the terrain (sub_1e854's H(slot) - 6,
    ///     0x1E8D6); FALL.EXE 1.0 raises them by 4 (sub_1e610, <c>sub eax, 4</c> at 0x1E68F). The scene follows 1.07.
    /// </summary>
    public const int SubBlockRaise = 6;

    /// <summary>
    ///     Block units from a block's far edge Z0 to the north edge of its ground: the terrain's 256-unit tile grid lies on
    ///     multiples of 256 and every retail location's Z is one more than one (RE-30's centring, Z = 32768 floor(lat / 128)
    ///     + 2048 (8 - h) + 1, and the special sites' local 14,081), so sub_88551's stamp (row 0x80 - ((Z0 &amp; 0x7FFF)
    ///     &gt;&gt; 8)) puts a block's ground row 0 between Z0 - 1 - 256 and Z0 - 1 (RE-31). The northmost row of a
    ///     location with 8 block rows is the exception: its far edge meets (Z0 &amp; 0x7FFF) == 1 and the stamp writes its
    ///     ground one tile row further south (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />).
    /// </summary>
    public const int GroundNorthOffset = 1;

    /// <summary>The placement rule the transforms follow.</summary>
    public const string PlacementRuleId = "bmt.daggerfall.rmb.placement/2";

    /// <summary>The evidence the placement rule carries.</summary>
    public const string PlacementEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-26, 2026-10-06, and RE-31, 2026-10-08, both independently verified): " +
        "load_city_blocks puts a block's origin at X0 = col << 12 and Z0 = (row + 1) << 12, its far edge " +
        "(0x1ED26..0x1ED4F); sub_1E854 places a sub-block at (X0 + slot.x, Z0 - slot.z) (0x1E88E..0x1E8C1), the RMB path's " +
        "only reflection; sub_84A7C turns a model's or flat's (x, z) offset by the sub-block's Ry(-yaw) (sub_8302D: " +
        "x' = c x - s z, z' = s x + c z; emulated on 304 cases within 1.97 units, Ry(+yaw) 7,888 off), adds it unreflected " +
        "(0x84BFF..0x84C2B, 0x84CEF..0x84D23) and adds the sub-block yaw to the model's +0x34 (0x84CB3); sub_1E928 adds " +
        "(X0, Z0) to the block's own models and flats with no turn or mirror (0x1EA48..0x1EA80, 0x1EAB2..0x1EADE); every " +
        "model renders through setup_model_instance and build_rotation_3x3 (0x137000), Rz(C) Rx(A) Ry(-B) of the record's " +
        "+0x30/+0x34/+0x38 at 2,048 units per turn (" + MiscRotationRuleId + "); heights by " + VerticalRuleId + "; the " +
        "engine composition keeps all 9,982 retail exterior sub-block models inside their block square (z 8 to 4,032); in " +
        "the document frame (native units, Q = diag(1, -1, -1)) a model is (Q R Q) d + 256 (X + 4096 col, -Y, " +
        "4096 - Z - 4096 row) with (X, Y, Z) the engine position in its block, a rotation (determinant +1); a flat is that " +
        "translation with no rotation";

    /// <summary>The misc-model rotation rule (read; the identity predates RE-31, when it was an inference).</summary>
    public const string MiscRotationRuleId = "bmt.daggerfall.rmb.misc-rotation/2";

    /// <summary>The evidence of <see cref="MiscRotationRuleId" />.</summary>
    public const string MiscRotationEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, 2026-10-08, independently verified V3/V5/V6): sub_830c7 kind " +
        "0x38 (0x83CA3..0x83D36) passes each block-level model record's &rec[4] to sub_1401d4, draw_model_list " +
        "(0x12A7FD) hands it to setup_model_instance, which reads record +0x30/+0x34/+0x38 into build_rotation_3x3 " +
        "(0x14029D..0x1402AB): R = Rz(C) Rx(A) Ry(-B), each masked to 11 bits, 2,048 units per turn, with no block turn " +
        "(sub_1E928 never writes +0x30..+0x38); the builder emulated on 2,000 of 2,000 random triples in both builds, the " +
        "vertex transform M v (not its transpose); sub-block models take the same path (kind 0x2B) after sub_84A7C adds " +
        "the sub-block yaw to +0x34; retail: A = 0 on all 9,153 block-level models, C non-zero only on WITCAA05.RMB model 7 " +
        "(ARCH3D 41710, C = 8), B not a whole turn on 4,283; sign control (contact of elongated misc models with their " +
        "neighbors): Ry(-B) against Ry(+B) 54:3 on quarter turns and 123:17 oblique";

    /// <summary>The vertical rule.</summary>
    public const string VerticalRuleId = "bmt.daggerfall.rmb.vertical/1";

    /// <summary>The evidence of <see cref="VerticalRuleId" />.</summary>
    public const string VerticalEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, 2026-10-08, independently verified V11/V13/V15/V16): a block-level " +
        "model or flat is placed at Y = H(X, Z) + y (0x1EA76, 0x1EAD4), a sub-block's models and flats at " +
        "Y = H(slot) - 6 + y (sub_1e854 0x1E8D6, then 0x84CA7 and 0x84D1A; FALL.EXE 1.0 subtracts 4, 0x1E68F), the block " +
        "object at H(X0, Z0) - 8 (0x1E5BF), Y down, with H the terrain height sub_14b45b (integer code; the transcription " +
        "matches the shipped routine on 4,000 of 4,000 random points per build); sub_88281 flattens the terrain under a " +
        "location to 1 + the mean of its border heights (read; that the rectangle covers every city object was measured " +
        "by the investigator, 0 of 355,436 objects outside it, and NOT checked by the verifier), so inside a city H is one " +
        "value and a block document takes H = 0, its ground plane, which gives every relative height exactly; the stored y " +
        "is added as it is (sign control: the lowest point of 9,025 of the 9,153 retail misc models lies within 4 units " +
        "of H with +y, 455 with -y); FALL.EXE 1.07 also lifts a sub-block model with y > 0 and ObjectId1 > 10 by its mesh " +
        "height (0x84C38..0x84CA4), which no retail exterior model meets and the scene does not model";

    /// <summary>The sub-block flat rule.</summary>
    public const string SubBlockFlatRuleId = "bmt.daggerfall.rmb.subblock-flat/1";

    /// <summary>The evidence of <see cref="SubBlockFlatRuleId" />.</summary>
    public const string SubBlockFlatEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, independently verified V9/V10): sub_84a7c (0x84CEF..0x84D23) " +
        "turns a sub-block flat's (x, z) by the sub-block's yaw through sub_8302d (the model-offset turn) and adds " +
        "(X0 + slot.x, H(slot) - 6, Z0 - slot.z), with no lift; measured (verifier): the retail sub-block flats (156 " +
        "TEXTURE.199 #8, one 199 #10, one 210 #0 in SENT7.RMB) store their BLOCK-ABSOLUTE position in the sub-block's " +
        "frame (Ry(-yaw) applied to the stored value alone lands within 64 units of the flat's own building on 158 of 158), " +
        "so the engine's composition, which adds the slot again, puts 114 of the 158 outside their block; the scene places " +
        "them where the engine does and reports it";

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
    /// <returns>
    ///     (slot.x + c x - s z, H - 6 + y, 4096 - slot.z + s x + c z), (s, c) the sine and cosine of the sub-block's yaw.
    /// </returns>
    public static (double X, double Y, double Z) SubBlockModelPosition(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model)
    {
        return SubBlockPosition(sub, model.XPos, model.YPos, model.ZPos);
    }

    /// <summary>The engine position of a sub-block's exterior flat in its block, composed as a model offset.</summary>
    /// <param name="sub">The sub-block.</param>
    /// <param name="flat">One of its exterior flats.</param>
    /// <returns>(slot.x + c x - s z, H - 6 + y, 4096 - slot.z + s x + c z).</returns>
    public static (double X, double Y, double Z) SubBlockFlatPosition(DaggerfallRmbSubRecord sub, DaggerfallRmbFlat flat)
    {
        return SubBlockPosition(sub, flat.XPos, flat.YPos, flat.ZPos);
    }

    /// <summary>The engine position of one of the block's own (misc) models: (x, H + y, 4096 + z).</summary>
    /// <param name="model">The misc model.</param>
    /// <returns>The position in block units, Y down.</returns>
    public static (double X, double Y, double Z) MiscModelPosition(DaggerfallRmbModel model)
    {
        return (model.XPos, (double)GroundHeight + model.YPos, BlockSide + (double)model.ZPos);
    }

    /// <summary>The engine position of one of the block's own (misc) flats: (x, H + y, 4096 + z).</summary>
    /// <param name="flat">The misc flat.</param>
    /// <returns>The position in block units, Y down.</returns>
    public static (double X, double Y, double Z) MiscFlatPosition(DaggerfallRmbFlat flat)
    {
        return (flat.XPos, (double)GroundHeight + flat.YPos, BlockSide + (double)flat.ZPos);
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
    /// <returns>
    ///     Q Rz(C) Rx(A) Ry(-(B + theta)) Q with the translation 256 (X + 4096 col, -Y, 4096 - Z - 4096 row) of
    ///     <see cref="SubBlockModelPosition" />.
    /// </returns>
    public static Matrix4x4 SubBlockModelMatrix(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model, int column, int row)
    {
        var (x, y, z) = SubBlockModelPosition(sub, model);
        return Placement(model.XRotation, SubBlockModelYaw(sub, model), model.ZRotation, x, y, z, column, row);
    }

    /// <summary>The document-space transform of one of the block's own (misc) models, as a row-vector matrix.</summary>
    /// <param name="model">The misc model.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>Q Rz(C) Rx(A) Ry(-B) Q with the translation of the engine position (x, H + y, 4096 + z).</returns>
    public static Matrix4x4 MiscModelMatrix(DaggerfallRmbModel model, int column, int row)
    {
        var (x, y, z) = MiscModelPosition(model);
        return Placement(model.XRotation, model.YRotation, model.ZRotation, x, y, z, column, row);
    }

    /// <summary>The document-space transform of one of the block's own (misc) flats: its translation alone.</summary>
    /// <param name="flat">The misc flat.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>The translation of the engine position (x, H + y, 4096 + z).</returns>
    public static Matrix4x4 MiscFlatMatrix(DaggerfallRmbFlat flat, int column, int row)
    {
        var (x, y, z) = MiscFlatPosition(flat);
        return Matrix4x4.CreateTranslation(Translation(x, y, z, column, row));
    }

    /// <summary>The document-space transform of a sub-block's exterior flat: its translation alone.</summary>
    /// <param name="sub">The sub-block.</param>
    /// <param name="flat">One of its exterior flats.</param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>The translation of <see cref="SubBlockFlatPosition" />.</returns>
    public static Matrix4x4 SubBlockFlatMatrix(DaggerfallRmbSubRecord sub, DaggerfallRmbFlat flat, int column, int row)
    {
        var (x, y, z) = SubBlockFlatPosition(sub, flat);
        return Matrix4x4.CreateTranslation(Translation(x, y, z, column, row));
    }

    /// <summary>
    ///     The engine position of the north-west vertex of a block's ground tile (row 0 north, column 0 west):
    ///     (256 column, H, 4096 - 1 - 256 row) (<see cref="GroundNorthOffset" />).
    /// </summary>
    /// <param name="tileRow">The tile row, 0 to 15.</param>
    /// <param name="tileColumn">The tile column, 0 to 15.</param>
    /// <returns>The position in block units, Y down.</returns>
    public static (double X, double Y, double Z) TileVertexPosition(int tileRow, int tileColumn)
    {
        return ((double)DaggerfallRmbBlock.UnitsPerTile * tileColumn, GroundHeight,
            (double)BlockSide - GroundNorthOffset - (double)DaggerfallRmbBlock.UnitsPerTile * tileRow);
    }

    /// <summary>
    ///     The document-space transform of a scenery flat: its translation alone, at the north-west vertex of its tile on the
    ///     ground (RE-31, sub_13E69C: the flat stands on the terrain at the vertex whose scenery byte names it).
    /// </summary>
    /// <param name="vertex">
    ///     The map vertex the stamp writes the scenery byte to, row x 16 + column, row 0 north (its RMB cell, or one row
    ///     south on a block whose ground is shifted, <see cref="DaggerfallRmbSceneGround.StampedVertex" />).
    /// </param>
    /// <param name="column">The block's grid column (0 for a block read alone).</param>
    /// <param name="row">The block's grid row (0 for a block read alone).</param>
    /// <returns>The translation of <see cref="TileVertexPosition" />.</returns>
    public static Matrix4x4 SceneryMatrix(int vertex, int column, int row)
    {
        var (x, y, z) = TileVertexPosition(vertex / DaggerfallRmbBlock.TilesPerSide,
            vertex % DaggerfallRmbBlock.TilesPerSide);
        return Matrix4x4.CreateTranslation(Translation(x, y, z, column, row));
    }

    /// <summary>Whether an engine position in a block lies inside the block's square (x and z within 0 to 4,096).</summary>
    /// <param name="x">The engine X in the block.</param>
    /// <param name="z">The engine Z in the block.</param>
    /// <returns>True inside the square, edges included.</returns>
    public static bool IsInsideBlock(double x, double z)
    {
        return x is >= 0 and <= BlockSide && z is >= 0 and <= BlockSide;
    }

    /// <summary>
    ///     Whether FALL.EXE 1.07 would lift a sub-block model by its mesh's height (y &gt; 0 and ObjectId1 &gt; 10,
    ///     0x84C38..0x84C4F; the scene does not model the lift, and no retail exterior model meets the condition).
    /// </summary>
    /// <param name="model">A sub-block model.</param>
    /// <returns>True when the condition holds.</returns>
    public static bool WouldLift(DaggerfallRmbModel model)
    {
        return model.YPos > 0 && (ushort)model.ObjectId1 > 10;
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

    private static (double X, double Y, double Z) SubBlockPosition(DaggerfallRmbSubRecord sub, int x, int y, int z)
    {
        ArgumentNullException.ThrowIfNull(sub);
        var (s, c) = DaggerfallSceneUnits.SinCos(sub.YRotation);
        return (sub.XPos + (c * x - s * z), (double)GroundHeight - SubBlockRaise + y,
            BlockSide - (double)sub.ZPos + (s * x + c * z));
    }

    private static Matrix4x4 Placement(int xRotation, int yRotation, int zRotation, double x, double y, double z,
        int column, int row)
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(0, 0, 0, xRotation, yRotation, zRotation, 0, 0);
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
