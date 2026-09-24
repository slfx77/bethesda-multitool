using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Maps an NiBillboardNode's stored Billboard Mode (nif.xml:4195-4245, BillboardMode) to Shared's
///     <see cref="SceneBillboard" /> (plan section 3, "Billboard modes"). Pure.
/// </summary>
/// <remarks>
///     <para>
///         Modes: 0 ALWAYS_FACE_CAMERA is CameraPlane with minimum-arc rotation (Rigid false); 2 RIGID_FACE_CAMERA is
///         CameraPlane, Rigid true; 3 ALWAYS_FACE_CENTER is CameraPosition, Rigid false; 4 RIGID_FACE_CENTER is
///         CameraPosition, Rigid true; 1 ROTATE_ABOUT_UP, 5 BSROTATE_ABOUT_UP and 9 ROTATE_ABOUT_UP2 are CameraPosition
///         locked to the world image of the node's local +Z (Gamebryo rotates these about the model's up axis, which is
///         local +Z in the Z-up source basis), with the rotation policy unresolved (Rigid null; the axis frame is an open
///         question, plan section 3). Every other value, including 8 (four FNV files, RE-14) and 10, keeps its raw mode
///         with no aim.
///     </para>
///     <para>
///         Every billboard keeps its raw mode, a zero pivot and anchor (Assumed: the node origin), and null Front, Up and
///         Roll: BMT's own front detection is a winding heuristic the contract excludes, and the NIF convention awaits an
///         RE item (plan decisions, 2026-09-24), so the Blender writer reports every NIF billboard Degraded.
///     </para>
///     <para>
///         The locked axis is expressed in document coordinates, as Shared declares; its magnitude is the node's world
///         scale along that axis and is kept, not normalized. A locked axis that is zero or not finite (a zero scale)
///         cannot be declared, so such an occurrence keeps its raw mode with no aim, and the caller reports it.
///     </para>
/// </remarks>
internal static class NifModelBillboards
{
    /// <summary>The recorded rule for the pivot and anchor.</summary>
    public const string PivotRule = "pivot and anchor (0, 0, 0): the node origin (Assumed)";

    /// <summary>The recorded rule for Front, Up and Roll.</summary>
    public const string OrientationRule =
        "Front, Up and Roll null: the NIF billboard convention is not established (RE item; BMT's winding-based " +
        "front detection is a heuristic the contract excludes)";

    /// <summary>The recorded rule for the rotate-about-up locked axis.</summary>
    public const string LockedAxisRule =
        "modes 1, 5 and 9: locked axis = the world image of the node's local +Z for this occurrence (the node's own " +
        "transform and its ancestors', composed in double, rounded once), magnitude kept";

    /// <summary>The nif.xml option name of a stored mode, or null for a value nif.xml does not define.</summary>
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

    /// <summary>True for the modes locked to the node's up axis (1, 5 and 9).</summary>
    public static bool IsRotateAboutUp(ulong rawMode)
    {
        return rawMode is 1 or 5 or 9;
    }

    /// <summary>Maps one stored mode for one occurrence.</summary>
    /// <param name="rawMode">The stored Billboard Mode.</param>
    /// <param name="worldUp">The world image of the node's local +Z for this occurrence (used by modes 1, 5 and 9).</param>
    /// <returns>The billboard, and why its aim is unresolved (null when the mode is mapped).</returns>
    public static (SceneBillboard Billboard, string? Unresolved) Map(ulong rawMode, Vector3 worldUp)
    {
        var zero = Vector3.Zero;
        switch (rawMode)
        {
            case 0:
                return (new SceneBillboard(SceneBillboardAim.CameraPlane, null, false, zero, zero, rawMode), null);
            case 2:
                return (new SceneBillboard(SceneBillboardAim.CameraPlane, null, true, zero, zero, rawMode), null);
            case 3:
                return (new SceneBillboard(SceneBillboardAim.CameraPosition, null, false, zero, zero, rawMode), null);
            case 4:
                return (new SceneBillboard(SceneBillboardAim.CameraPosition, null, true, zero, zero, rawMode), null);
        }

        if (IsRotateAboutUp(rawMode))
        {
            if (float.IsFinite(worldUp.X) && float.IsFinite(worldUp.Y) && float.IsFinite(worldUp.Z) &&
                worldUp != Vector3.Zero)
            {
                return (new SceneBillboard(SceneBillboardAim.CameraPosition, worldUp, null, zero, zero, rawMode),
                    null);
            }

            return (new SceneBillboard(null, null, null, zero, zero, rawMode), string.Create(
                CultureInfo.InvariantCulture,
                $"mode {rawMode} locks rotation to the node's up axis, but its world image ({worldUp.X:R}, " +
                $"{worldUp.Y:R}, {worldUp.Z:R}) is zero or not finite"));
        }

        return (new SceneBillboard(null, null, null, zero, zero, rawMode), string.Create(
            CultureInfo.InvariantCulture,
            $"mode {rawMode} ({ModeName(rawMode) ?? "undefined in nif.xml"}) has no established facing rule " +
            $"(RE-14 covers mode 8)"));
    }
}
