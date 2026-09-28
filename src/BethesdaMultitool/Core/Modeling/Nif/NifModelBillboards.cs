using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Maps an NiBillboardNode's stored Billboard Mode to Shared's <see cref="SceneBillboard" /> as the FNV/Fallout 3
///     engine faces it (RE-25, docs/formats/nif-animation-engine-behavior-20260925.md; the verifier's corrections and the
///     2026-09-27 runtime re-check apply). Pure.
/// </summary>
/// <remarks>
///     <para>
///         The engine switches on <c>value &amp; 7</c> (RotateToCamera, GECK <c>and eax,7</c> at 0x82F1CF, byte-identical
///         in FalloutNV.exe 1.4.0.525). Bit 3 is the update-controllers flag LoadBinary sets on every load, so stored
///         values 8 to 15 are bit-identical to 0 to 7 (2,400 of 2,400 scenes), and 6 and 7 do not face. Every encoding
///         has a zero pivot and anchor (the rotation pivots at the node's world origin; translation and scale are
///         unchanged), keeps <see cref="SceneBillboard.RawMode" /> = the stored value, and the node-local front and up of
///         the Z-up NIF basis:
///     </para>
///     <list type="table">
///         <item>
///             <term>0 ALWAYS_FACE_CAMERA</term>
///             <description>
///                 CameraPlane, Rigid true, Roll NodeUp, Front +Z, Up +Y: Z = -f, Y = the node's own animated +Y
///                 projected, X = Y x Z.
///             </description>
///         </item>
///         <item>
///             <term>1 ROTATE_ABOUT_UP</term>
///             <description>
///                 CameraPosition, LockedAxis +Y in the Node frame, Rigid false, Front +Z, Up +Y: the pre-facing world
///                 turned about its own animated +Y until +Z points at the projected camera position.
///             </description>
///         </item>
///         <item>
///             <term>2 RIGID_FACE_CAMERA</term>
///             <description>CameraPlane, Rigid true, Roll Camera, Front +Z, Up +Y: [r, u, -f].</description>
///         </item>
///         <item>
///             <term>3 ALWAYS_FACE_CENTER</term>
///             <description>
///                 CameraPosition, Rigid true, Roll NodeUp, Front +Z, Up +Y, with the plane-fallback cosine and the
///                 unfaced distance: Z = t, Y = the node's own +Y projected; mode 0 in the cone; unfaced in the ball.
///             </description>
///         </item>
///         <item>
///             <term>4 RIGID_FACE_CENTER</term>
///             <description>
///                 CameraPosition, Rigid true, Roll CameraSwung, Front +Z, Up +Y, with the same two thresholds:
///                 minarc(-f to t) [r, u, -f]; [r, u, -f] in the cone; unfaced in the ball.
///             </description>
///         </item>
///         <item>
///             <term>5 BSROTATE_ABOUT_UP</term>
///             <description>
///                 CameraPosition, LockedAxis +Z in the Document frame, Rigid true, Front +Y, Up +Z, Reflection +X: the
///                 pre-facing rotation is discarded, +Y is horizontal toward the camera, +Z is document (world) up,
///                 X = Z x Y (determinant -1).
///             </description>
///         </item>
///         <item>
///             <term>6, 7</term>
///             <description>No billboard (null): the node keeps its pre-facing world.</description>
///         </item>
///     </list>
///     <para>
///         Modes 3 and 4 carry <see cref="PlaneFallbackCosine" /> and <see cref="UnfacedDistanceSquared" />, and the
///         reader-established <see cref="SceneBillboard.PlaneFallbackEdge" /> where the source key bounds it
///         (<see cref="NifModelBillboardSource.PlaneFallbackEdge" />). Provenance and evidence come from the source key.
///     </para>
///     <para>
///         Not expressible in the contract, and left to the engine's measure-zero cases (RE-25 item 4): mode 0's fixed
///         frame [-r, -u, -f] within 1e-6 of +-Y0, mode 1's and mode 5's exact-zero projection (W0, and I for mode 5),
///         and the mirror of modes 3 and 4 when the camera looks exactly away from the node.
///     </para>
/// </remarks>
internal static class NifModelBillboards
{
    /// <summary>The bits of the stored value the engine switches on.</summary>
    public const ulong ModeMask = 7;

    /// <summary>Bit 3 of the stored value: the update-controllers flag, never part of the mode.</summary>
    public const ulong UpdateControllersBit = 8;

    /// <summary>
    ///     The plane-fallback cosine of modes 3 and 4: float32(0.999999) - 2^-25 = 0.9999989569187164. The runtime keeps
    ///     the camera plane while its float32 dot is at least float32(0.999999) (0xA7DD7D-0xA7DD90); this is the real
    ///     cosine at which that float32 compare switches (the midpoint below float32(0.999999)).
    /// </summary>
    public const double PlaneFallbackCosine = 0.9999989569187164;

    /// <summary>
    ///     The unfaced squared distance of modes 3 and 4: float32(0.001) = 0.0010000000474974513, compared strictly
    ///     (RotateToCenter returns false and the node is not faced while |c - p|^2 is below it).
    /// </summary>
    public const double UnfacedDistanceSquared = 0.0010000000474974513;

    /// <summary>The recorded rule for the pivot and anchor.</summary>
    public const string PivotRule =
        "pivot and anchor (0, 0, 0): the node's world origin (RE-25: the rotation pivots at the node origin; translation " +
        "and scale are unchanged)";

    /// <summary>The recorded rule for effective modes 6 and 7.</summary>
    public const string NoFacingRule =
        "none: effective modes 6 and 7 take RotateToCamera's default branch, whose face matrix is the identity, so the " +
        "node keeps its pre-facing world (RE-25)";

    /// <summary>The nif.xml option name of a value, or null for a value nif.xml does not define.</summary>
    public static string? ModeName(ulong rawMode)
    {
        return rawMode switch
        {
            0 => "ALWAYS_FACE_CAMERA",
            1 => "ROTATE_ABOUT_UP",
            2 => "RIGID_FACE_CAMERA",
            3 => "ALWAYS_FACE_CENTER",
            4 => "RIGID_FACE_CENTER",
            5 => "BSROTATE_ABOUT_UP",
            8 => "UNKNOWN_8",
            9 => "ROTATE_ABOUT_UP2",
            10 => "UNKNOWN_10",
            11 => "UNKNOWN_11",
            12 => "UNKNOWN_12",
            _ => null
        };
    }

    /// <summary>
    ///     The mode the engine applies to a stored value: <c>value &amp; 7</c>. It holds for every stored u16: the runtime
    ///     LoadBinary also keeps values above 15 (it stores them <c>| 8</c>, for example 16 as 0x18 and 65535 as 0xFFFF;
    ///     RE-25 runtime re-check, item 5(e)) and RotateToCamera reads only the low three bits.
    /// </summary>
    public static int EffectiveMode(ulong rawMode)
    {
        return (int)(rawMode & ModeMask);
    }

    /// <summary>Maps one stored mode under one source key.</summary>
    /// <param name="rawMode">The stored Billboard Mode, kept as <see cref="SceneBillboard.RawMode" />.</param>
    /// <param name="source">The read's source key (provenance, evidence and the plane-fallback edge).</param>
    /// <returns>The billboard, or null for effective modes 6 and 7, which do not face.</returns>
    public static SceneBillboard? Map(ulong rawMode, NifModelBillboardSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var zero = Vector3.Zero;
        var facing = source.FacingProvenance;
        var facingEvidence = source.FacingEvidence;
        var schedule = source.ScheduleProvenance;
        var scheduleEvidence = source.ScheduleEvidence;
        return EffectiveMode(rawMode) switch
        {
            0 => new SceneBillboard(SceneBillboardAim.CameraPlane, null, true, zero, zero, rawMode, Vector3.UnitZ,
                Vector3.UnitY, SceneBillboardRoll.NodeUp, lockedAxisFrame: null, facingProvenance: facing,
                facingEvidence: facingEvidence, scheduleProvenance: schedule, scheduleEvidence: scheduleEvidence),
            1 => new SceneBillboard(SceneBillboardAim.CameraPosition, Vector3.UnitY, false, zero, zero, rawMode,
                Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Node, facingProvenance: facing,
                facingEvidence: facingEvidence, scheduleProvenance: schedule, scheduleEvidence: scheduleEvidence),
            2 => new SceneBillboard(SceneBillboardAim.CameraPlane, null, true, zero, zero, rawMode, Vector3.UnitZ,
                Vector3.UnitY, SceneBillboardRoll.Camera, lockedAxisFrame: null, facingProvenance: facing,
                facingEvidence: facingEvidence, scheduleProvenance: schedule, scheduleEvidence: scheduleEvidence),
            3 => new SceneBillboard(SceneBillboardAim.CameraPosition, null, true, zero, zero, rawMode, Vector3.UnitZ,
                Vector3.UnitY, SceneBillboardRoll.NodeUp, lockedAxisFrame: null,
                planeFallbackCosine: PlaneFallbackCosine, unfacedDistanceSquared: UnfacedDistanceSquared,
                planeFallbackEdge: source.PlaneFallbackEdge, facingProvenance: facing, facingEvidence: facingEvidence,
                scheduleProvenance: schedule, scheduleEvidence: scheduleEvidence),
            4 => new SceneBillboard(SceneBillboardAim.CameraPosition, null, true, zero, zero, rawMode, Vector3.UnitZ,
                Vector3.UnitY, SceneBillboardRoll.CameraSwung, lockedAxisFrame: null,
                planeFallbackCosine: PlaneFallbackCosine, unfacedDistanceSquared: UnfacedDistanceSquared,
                planeFallbackEdge: source.PlaneFallbackEdge, facingProvenance: facing, facingEvidence: facingEvidence,
                scheduleProvenance: schedule, scheduleEvidence: scheduleEvidence),
            5 => new SceneBillboard(SceneBillboardAim.CameraPosition, Vector3.UnitZ, true, zero, zero, rawMode,
                Vector3.UnitY, Vector3.UnitZ, null, SceneBillboardAxisFrame.Document, reflection: Vector3.UnitX,
                facingProvenance: facing, facingEvidence: facingEvidence, scheduleProvenance: schedule,
                scheduleEvidence: scheduleEvidence),
            _ => null
        };
    }
}
