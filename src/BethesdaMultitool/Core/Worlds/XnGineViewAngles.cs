using System.Numerics;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The two camera words an XnGine sky reads, A the pitch and B the yaw, from the world viewer's camera: RG.EXE's sky
///     (<c>RedguardSkyCamera</c>, docs/formats/redguard-rg-exe-sky-20261015.md section 7) and FALL.EXE's
///     (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md, S4) share one convention, so one rule serves both.
/// </summary>
/// <remarks>
///     <para>
///         Both engines' forward vector is (sin B cos A, sin A, cos B cos A) in their native frame (+X right or east, +Y
///         down, +Z forward or north): A &gt; 0 looks down and a growing B turns right, clockwise seen from above (RG.EXE:
///         its camera builder, transform and projector emulated; FALL.EXE: build_rotation_3x3 0x137000 and the rotate
///         0x13749E emulated, 28 of 28 cases). Each world's documents map the native frame by Q = diag(1, -1, -1) (plus a
///         translation), so a document forward f is the native d = (f.x, -f.y, -f.z), and A = asin(d.y), B = atan2(d.x,
///         d.z), in 2,048 units a turn.
///     </para>
///     <para>
///         Rounding to the nearest unit with ties away from zero, then masking to 11 bits, is BMT's presentation rule (the
///         engines' angles are integers already). A pose facing document -Z (the map's top, north in a Daggerfall
///         exterior) is A = 0, B = 0. Neither sky reads the camera's position or roll.
///     </para>
/// </remarks>
internal static class XnGineViewAngles
{
    /// <summary>Angle units per radian: 2,048 a turn.</summary>
    public const double UnitsPerRadian = 1024 / Math.PI;

    /// <summary>The pitch and yaw words for a document forward direction.</summary>
    /// <param name="documentForward">The camera's forward direction in document coordinates; any nonzero length.</param>
    /// <returns>A and B, each 0 to 2,047.</returns>
    /// <exception cref="ArgumentException">The direction is zero or not finite.</exception>
    public static (int Pitch, int Yaw) Angles(Vector3 documentForward)
    {
        double x = documentForward.X, y = -(double)documentForward.Y, z = -(double)documentForward.Z;
        var length = Math.Sqrt(x * x + y * y + z * z);
        if (!double.IsFinite(length) || length <= 0)
        {
            throw new ArgumentException("The camera's forward direction is zero or not finite.", nameof(documentForward));
        }

        var pitch = Math.Asin(Math.Clamp(y / length, -1, 1));
        var yaw = Math.Atan2(x / length, z / length);
        return (Units(pitch), Units(yaw));
    }

    /// <summary>Radians in 2,048 units a turn, rounded half away from zero and masked to 11 bits.</summary>
    private static int Units(double radians)
    {
        return (int)Math.Round(radians * UnitsPerRadian, MidpointRounding.AwayFromZero) & 2047;
    }
}
