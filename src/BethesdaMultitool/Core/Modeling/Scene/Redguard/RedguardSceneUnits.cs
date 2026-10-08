using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Placement transforms into the cut-1c mesh document frame: native coordinates under Q = diag(1, -1, -1), the
///     reader's normalization. Engine world w = M n + T becomes document = (Q M Q) d + Q T for a document vertex d = Q n.
///     MPOB stores native positions (placed at 256 (pos &gt;&gt; 8)); MPSO and MPSF store world positions. Meters are
///     applied only by a writer.
/// </summary>
/// <remarks>
///     <para>
///         The rotations are read from RG.EXE (RG-C1, 2026-10-06; <see cref="RedguardSceneAssembler.PlacementRotation" />
///         and <see cref="RedguardSceneAssembler.StaticTransform" /> state them as the engine's world = M p): an MPOB
///         matrix is FUN_00082FC2's Ry(-b) Rx(-a) Rz(-c) of the 0x7FF-masked words (0x8303A..0x83094; 3,147 of 3,147
///         retail placements emulated), an MPSO matrix the stored row-major 4.28 words copied verbatim (0x92CDA..0x92CEE)
///         and applied as M n by the draw path (0x348786, 0x34EA04, 0x34E714, 0x348A1A).
///     </para>
///     <para>
///         The frame (<see cref="FrameEvidence" />): RG.EXE displays its native frame (+X right, +Y down, +Z forward)
///         right-handed, so the reader normalizes a native point by Q, a half turn about X, and the scene maps the engine's
///         world by the same Q: every placement is Q M Q, a rotation for every MPOB and as near one as the 4.28 words are
///         for an MPSO, and the scene is a proper image of the game. The scene keeps the placed documents' units and basis,
///         so each transform carries only the RGM frame's conversion.
///     </para>
/// </remarks>
internal static class RedguardSceneUnits
{
    /// <summary>The placement rule the transforms follow.</summary>
    internal const string PlacementRuleId = "bmt.redguard.rgm.placement/2";

    /// <summary>The evidence the placement rule carries.</summary>
    internal const string PlacementEvidence =
        "read from RG.EXE (RG-C1, 2026-10-06, capstone + unicorn): an MPOB position is native units (world units x 256) " +
        "and RG.EXE places it at 256 (pos >> 8), the render position being the arithmetic shift of each stored " +
        "component (sar 8 at 0x91F2E..0x91F5F on load, repeated per frame at 0xAFFD2..0xB0064; 0 of 3,147 retail rows " +
        "have a non-zero low byte); an MPOB rotation is FUN_00082FC2's Ry(-b) Rx(-a) Rz(-c) of the 0x7FF-masked " +
        "2,048-per-turn words (0x8303A..0x83094; 3,147 of 3,147 retail placements emulated); MPSO and MPSF positions are " +
        "world units, second component vertical, Y down, and an MPSO rotation is its stored row-major 4.28 matrix " +
        "copied verbatim (0x92CDA..0x92CEE) and applied as world = M p (0x348786, 0x34EA04, 0x34E714, 0x348A1A); in the " +
        "document frame (native units, Q = diag(1, -1, -1), the reader's normalization) a placement is (Q M Q) d + Q P " +
        "with P in native units, proper for every MPOB";

    /// <summary>The frame rule: one statement of the scene's proper frame (see <see cref="FrameEvidence" />).</summary>
    internal const string FrameRuleId = "bmt.redguard.rgm.frame/1";

    /// <summary>Why the scene frame is proper: RG.EXE's display chirality and the reader's normalization by Q.</summary>
    internal const string FrameEvidence =
        "read from RG.EXE (RG-C1, 2026-10-06): the engine displays its native frame (+X right, +Y down, +Z forward) " +
        "right-handed (camera Rz(c) Rx(a) Ry(-b) at 0x34E200 with view scales positive at every set_clip/set_persp " +
        "caller; projector sx = ((x ClipX inv) >> 32 + 256 CenterX + 128) >> 3, sy likewise with z > 0 in front, " +
        "0x348A79..0x348AFB; the native-to-screen Jacobian positive in 159 of 159 emulated trials; rows drawn and " +
        "presented in order through YAddresses, whose top-left raster is the one inferred link, backed by the upright " +
        "MAPMAP.GXA and rgmap.gxa art); the cut-1c reader normalizes a native mesh point n to Q n with " +
        "Q = diag(1, -1, -1), a half turn about X, keeping each face's stored corner order, and the scene maps the " +
        "engine's world w by the same Q, so every placement is Q M Q and the scene is a proper image of the game (the " +
        "staged diag(1, -1, 1) frame fitted the emulated engine world on all 27 maps only as its mirror image, det -1); " +
        "the terrain's triangles, which the builder winds up as RG.EXE draws them, keep that corner order and face up " +
        "under Q";

    /// <summary>The scene document's units: the Redguard mesh row (1/20,480 m per native unit, Assumed) with the scene's evidence.</summary>
    internal static SceneUnits Units { get; } = CreateUnits();

    /// <summary>The existing cut-1c mesh basis; this component does not change renderer admission.</summary>
    internal static SceneSourceBasis Basis => XnGineModelBasis.Basis;

    /// <summary>
    ///     Converts a source MPOB row: Q times RG.EXE's measured negative-angle rotation times Q, at 256 (pos &gt;&gt; 8)
    ///     under Q.
    /// </summary>
    /// <param name="row">The MPOB row.</param>
    /// <returns>The row-vector document transform.</returns>
    internal static Matrix4x4 Object(RedguardRgmPlacement row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var frame = Matrix4x4.CreateScale(1, -1, -1);
        var result = frame * RedguardSceneAssembler.PlacementRotation(row.Rotation) * frame;
        result.Translation = ObjectPosition(row.Position);
        return result;
    }

    /// <summary>Converts a source MPSO matrix without orthogonalizing its authored 4.28 values.</summary>
    /// <param name="row">The MPSO row.</param>
    /// <returns>The row-vector document transform.</returns>
    internal static Matrix4x4 Static(RedguardRgmStaticMesh row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var frame = Matrix4x4.CreateScale(1, -1, -1);
        var result = frame * RedguardSceneAssembler.StaticTransform(row) * frame;
        result.Translation = WorldPosition(row.Position);
        return result;
    }

    /// <summary>The document transform of an MPSF flat: its world position alone (a flat carries no rotation).</summary>
    /// <param name="row">The MPSF row.</param>
    /// <returns>The translation into native units under Q.</returns>
    internal static Matrix4x4 Flat(RedguardRgmFlat row)
    {
        return Matrix4x4.CreateTranslation(WorldPosition(row.Position));
    }

    /// <summary>Maps a world-unit translation to native mesh units under Q = diag(1, -1, -1), rounded once to float32.</summary>
    /// <param name="position">A world-unit position (MPSO, MPSF).</param>
    /// <returns>The native-unit position (x 256, Y and Z negated).</returns>
    internal static Vector3 WorldPosition(RedguardRgmVector position) => new(
        (float)(position.X * 256d), (float)(position.Y * -256d), (float)(position.Z * -256d));

    /// <summary>
    ///     Maps an MPOB native position to where RG.EXE draws it, 256 (pos &gt;&gt; 8) with an arithmetic shift per
    ///     component, under Q = diag(1, -1, -1), exact in float32 (multiples of 256 below 2^32 in magnitude).
    /// </summary>
    /// <param name="position">The MPOB position, native units (world units x 256).</param>
    /// <returns>The native-unit document position.</returns>
    internal static Vector3 ObjectPosition(RedguardRgmVector position) => new(
        (float)(256L * (position.X >> 8)), (float)(-256L * (position.Y >> 8)), (float)(-256L * (position.Z >> 8)));

    private static SceneUnits CreateUnits()
    {
        var mesh = ClassicModelUnits.For(BethesdaGame.Redguard);
        return new SceneUnits(mesh.MetersPerUnit, mesh.Provenance,
            "scene document in the placed meshes' native units (MPOB native, MPSO and MPSF world units x 256, " +
            PlacementRuleId + "): " + mesh.Evidence);
    }
}
