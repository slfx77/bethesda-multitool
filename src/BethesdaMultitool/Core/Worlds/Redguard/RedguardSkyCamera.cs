using System.Numerics;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The two camera words RG.EXE's sky reads, from the world view's camera (docs/formats/redguard-rg-exe-sky-20261015.md
///     section 7): the band reads only A, the pitch [0x3B67B8], and B, the yaw [0x3B67BC] ([V] 21), never the position,
///     roll, lean or shake.
/// </summary>
/// <remarks>
///     <para>
///         RG.EXE's forward vector is (sin B cos A, sin A, cos B cos A) in its native frame (+X right, +Y down, +Z
///         forward): A &gt; 0 looks down and a growing B turns right, settled by emulating its camera builder, transform
///         and projector ([V] "A &gt; 0 LOOKS DOWN"). The document frame is native under Q = diag(1, -1, -1)
///         (<see cref="RedguardWorldFrame" />), so a document forward f is the native d = (f.x, -f.y, -f.z), and A =
///         asin(d.y), B = atan2(d.x, d.z), in 2,048 units a turn.
///     </para>
///     <para>
///         Rounding to the nearest unit with ties away from zero, then masking to 11 bits, is BMT's presentation rule
///         (RG.EXE's angles are integers already). The start pose, facing the map's top (document -Z), is A = 0, B = 0,
///         the golden frames' camera. Camera glide ([V] A1: RG.EXE's sky can lag its scene by one frame while the camera
///         moves) is not modeled: the sky and the scene share one camera.
///     </para>
///     <para>
///         FALL.EXE's sky reads its camera the same way (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md, S4),
///         so the rule lives in <see cref="XnGineViewAngles" />, which this delegates to unchanged.
///     </para>
/// </remarks>
internal static class RedguardSkyCamera
{
    /// <summary>Angle units per radian: 2,048 a turn.</summary>
    public const double UnitsPerRadian = XnGineViewAngles.UnitsPerRadian;

    /// <summary>RG.EXE's pitch and yaw words for a document forward direction (<see cref="XnGineViewAngles.Angles" />).</summary>
    /// <param name="documentForward">The camera's forward direction in document coordinates; any nonzero length.</param>
    /// <returns>A and B, each 0 to 2,047.</returns>
    /// <exception cref="ArgumentException">The direction is zero or not finite.</exception>
    public static (int Pitch, int Yaw) Angles(Vector3 documentForward)
    {
        return XnGineViewAngles.Angles(documentForward);
    }
}
