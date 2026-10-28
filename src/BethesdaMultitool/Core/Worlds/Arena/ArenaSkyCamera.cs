using System.Numerics;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The two camera terms ACD.EXE's exterior background depends on, from a BMT camera
///     (docs/formats/arena-acd-exe-exterior-sky-20261026.md section 4): the game's heading word and the band's shift in
///     image rows.
/// </summary>
/// <remarks>
///     <para>
///         <b>Heading</b> [Assumed: BMT's rounding of an integer game word]: from the document forward f (+X east, +Y up,
///         +Z south; <see cref="ArenaWorldFrame" />), h = round half away from zero (atan2(-f.X, f.Z) x 256 / pi) &amp; 511,
///         the inverse of <see cref="ArenaWorldFrame.HeadingForward" /> (exact on its 512 headings: 0 south, 0x80 west,
///         0x100 north, 0x180 east, clockwise). A vertical forward gives heading 0. The sky therefore turns in the game's
///         1/512-turn steps while BMT's world turns continuously (owner call O8: keep the game's integer word).
///     </para>
///     <para>
///         <b>Shift</b> S (owner call O2, the recorded recommendation: the band follows the lens's horizon): S = round half
///         away from zero (M22 tan(p) Hi / 2) image rows, p = atan2(f.Y, sqrt(f.X^2 + f.Z^2)) positive up, M22 the
///         projection's vertical scale, Hi the image height, clamped to -2,048 to 2,047; 0 for an orthographic lens. The
///         game has no pitch (re-6); everything in its background is placed from the horizon row, which its walk and swim
///         bobs move, so a shift of that row is the game's own degree of freedom applied to BMT's pitch. Roll is ignored.
///     </para>
/// </remarks>
internal static class ArenaSkyCamera
{
    /// <summary>The smallest shift.</summary>
    public const int MinimumShift = -2048;

    /// <summary>The largest shift.</summary>
    public const int MaximumShift = 2047;

    /// <summary>The game's heading word of a document forward direction (see the type remarks).</summary>
    /// <param name="forward">The camera's forward direction in document coordinates.</param>
    /// <returns>0 to 511.</returns>
    /// <exception cref="ArgumentException">A component is not finite.</exception>
    public static int Heading(Vector3 forward)
    {
        if (!float.IsFinite(forward.X) || !float.IsFinite(forward.Y) || !float.IsFinite(forward.Z))
        {
            throw new ArgumentException("The forward direction is not finite.", nameof(forward));
        }

        if (forward is { X: 0f, Z: 0f })
        {
            return 0;
        }

        var steps = Math.Atan2(-forward.X, forward.Z) * 256 / Math.PI;
        return (int)Math.Round(steps, MidpointRounding.AwayFromZero) & 511;
    }

    /// <summary>The band's shift in image rows for a camera and an image height (see the type remarks).</summary>
    /// <param name="camera">The camera frame the view draws with.</param>
    /// <param name="imageHeight">The image height, at least 1.</param>
    /// <returns><see cref="MinimumShift" /> to <see cref="MaximumShift" />; 0 for an orthographic lens.</returns>
    public static int Shift(CameraFrame camera, int imageHeight)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentOutOfRangeException.ThrowIfLessThan(imageHeight, 1);
        if (!camera.Lens.IsPerspective)
        {
            return 0;
        }

        var forward = camera.Pose.Forward;
        var pitch = Math.Atan2(forward.Y, Math.Sqrt((double)forward.X * forward.X + (double)forward.Z * forward.Z));
        var rows = camera.Projection.M22 * Math.Tan(pitch) * imageHeight / 2;
        if (double.IsNaN(rows))
        {
            return 0;
        }

        return (int)Math.Clamp(Math.Round(rows, MidpointRounding.AwayFromZero), MinimumShift, MaximumShift);
    }
}
