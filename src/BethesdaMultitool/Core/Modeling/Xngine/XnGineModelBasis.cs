using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The source basis an XnGine document declares (cut-1c plan section 6.4): up +Y, forward +Z, right +X,
///     right-handed, normalized by the reader, ReverseEngineered. FALL.EXE (RE-26), GAME.EXE (RE-27) and RG.EXE (RG-C1)
///     all display their native frame (+X right, +Y down, +Z into the screen at zero camera angles) right-handed, so one
///     rule serves every XnGine game: the reader turns the native frame a half turn about X, every position
///     <c>(X, -Y, -Z)</c>, every normal <c>(Nx, -Ny, -Nz) / 256</c> and every face in its stored corner order
///     (<see cref="WindingRuleId" />). The half turn is proper, so a document is the game's model, not its mirror image;
///     the GLB writer needs no rotation and the Blender writer rotates +90 degrees about X.
/// </summary>
/// <remarks>
///     Forward stays +Z. Under the half turn, +Z is native -Z: the side of an unrotated model that faces the engines'
///     zero-angle camera, whose screen right is +X, and the front (+Z, up +Y) every XnGine scene's flat billboard
///     declares. Shared's legacy billboard derivation (<c>SceneNodePresentation.TryDeriveBillboard</c>) also requires a
///     right-handed basis with up +Y, forward +Z and right absent or +X, although no XnGine flat carries a legacy
///     presentation any more: the Battlespire, Daggerfall and Redguard flats declare their typed camera-plane billboards
///     alone. Which way an authored character faces is not established. Up, forward and handedness are the ones the
///     former mirrored rule declared, so only
///     <see cref="WindingRuleId" />, <see cref="Evidence" />, the provenance and the right direction tell a document of
///     the former rule from one of this rule.
/// </remarks>
internal static class XnGineModelBasis
{
    /// <summary>
    ///     The stable identity of the reader's winding rule: the half turn about X (Y and Z negated), every face in its
    ///     stored corner order and every reference triangle unreversed. It replaced <c>bmt.xngine.faces-reversed/1</c>
    ///     (Y alone negated, every face reversed, which wrote the game's mirror image) on 2026-10-06.
    /// </summary>
    public const string WindingRuleId = "bmt.xngine.faces-stored/1";

    /// <summary>The evidence the declaration carries, kept short: it is repeated once per distinct source mesh.</summary>
    /// <remarks>
    ///     <para>
    ///         Every placed mesh of a composed scene carries its own copy of this text, and Shared's composition carrier
    ///         admits at most one Mi UTF-16 characters of original metadata per scene (ModelCompositionMetadata.Admit). A
    ///         Redguard map places up to 468 distinct meshes, so the full citation lives here and in
    ///         docs/formats/xngine-display-chirality-20261006.md, not in the runtime string.
    ///     </para>
    ///     <para>
    ///         Read from all three engines' code (RE-26 FALL.EXE, RE-27 GAME.EXE, RG-C1 RG.EXE, 2026-10-06; capstone and
    ///         unicorn on the shipped executables): each displays its native frame (+X right, +Y down, +Z into the screen
    ///         at zero camera angles) right-handed, with positive view and projector scales at every caller (FALL.EXE
    ///         set_projection 0x12A2D0, GAME.EXE 0xAF8A1..0xAF8F5, RG.EXE 0x3539F0), rows presented in order, and a
    ///         positive composite native-to-screen determinant in every emulated trial (FALL.EXE 80/80, GAME.EXE 120/120
    ///         and 6,041/6,041 retail placements, RG.EXE 233/233; RG.EXE's own face path draws 60/60 front faces through
    ///         the true projector and 0/60 through a mirrored one). The one inferred link, shared by all three, is the DOS
    ///         video raster's top-left origin with rows running down.
    ///     </para>
    ///     <para>
    ///         +X is the zero-angle camera's screen right and +Z the side of an unrotated model that faces that camera
    ///         (which way an authored character faces is not established). The stored corner order is the orientation
    ///         GAME.EXE and RG.EXE draw as the front: both recompute a plane's normal from its first corners at load
    ///         (GAME.EXE 0x8727B, RG.EXE 0x348D3C) and cull by it, and Battlespire's stored order runs counter-clockwise
    ///         about its stored normal on 265,535 of 265,548 retail planes. FALL.EXE's cull was not read.
    ///     </para>
    /// </remarks>
    public const string Evidence =
        "read from all three engines' code (RE-26 FALL.EXE, RE-27 GAME.EXE, RG-C1 RG.EXE, 2026-10-06; " +
        "docs/formats/xngine-display-chirality-20261006.md): each displays its native frame (+X right, +Y down, +Z into " +
        "the screen) right-handed. The reader maps a native point to (X, -Y, -Z), the half turn about X, and a plane " +
        "normal to (Nx, -Ny, -Nz) / 256; every face keeps its stored corner order (rule " + WindingRuleId +
        ", triangles by " + XnGineTriangulation.RuleId + ")";

    /// <summary>The declaration: up +Y, forward +Z, right +X, right-handed, normalized by the reader, ReverseEngineered.</summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitY, Vector3.UnitZ, SceneHandedness.RightHanded,
        normalizedByReader: true, SceneValueProvenance.ReverseEngineered, Evidence, right: Vector3.UnitX);
}
