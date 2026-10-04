using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Maps an NiCamera's stored frustum (<see cref="NifModelCameraFrustum" />) to a Shared lens (cut 2). Pure: no state,
///     no source access.
/// </summary>
/// <remarks>
///     <para>
///         ReverseEngineered (FNV PC 1.4.0.525 runtime image; two independent reads that agree,
///         TestOutput/cut2-nif-cameras-20261002/re/read-a.md sections 1.2 and 2 and read-b.md Q2): Left, Right, Top and
///         Bottom are signed extents on the plane at unit distance along the view direction, not at the near plane, and
///         Near and Far are distances along it. <c>NiDX9Renderer::Do_SetCameraData</c> (0xE6C780) builds the D3D9
///         projection as _11 = 2/(R-L), _22 = 2/(T-B), _31 = -(R+L)/(R-L), _32 = -(T+B)/(T-B), _33 = F/(F-N),
///         _43 = -N F/(F-N) (perspective) and _11 = 2/(R-L), _22 = 2/(T-B), _33 = 1/(F-N), _41 = -(R+L)/(R-L),
///         _42 = -(T+B)/(T-B) (orthographic), and <c>NiCamera::WorldToCameraMatrix</c> (0xA70BA0) agrees; a numeric
///         control refutes the near-plane reading (read A section 1.2).
///     </para>
///     <para>
///         Perspective: yfov = 2 atan((T - B) / 2), aspectRatio = (R - L) / (T - B), znear = N, zfar = F. For a
///         symmetric frustum (627 of 627 retail cameras) that is yfov = 2 atan(T) = atan(T) - atan(B) and aspect R / T,
///         and the glTF projection (scale 1/(aspect tan(yfov/2)) and 1/tan(yfov/2)) equals the engine's 2/(R-L) and
///         2/(T-B) exactly in real arithmetic. Orthographic: xmag = (R - L) / 2, ymag = (T - B) / 2, znear = N,
///         zfar = F. Everything is computed in double from the stored floats.
///     </para>
///     <para>
///         An off-center frustum (L != -R or B != -T) has no glTF or Shared lens: the lens shift is dropped and the
///         extents kept, so the centered projection differs from the engine's by exactly the offset
///         (<see cref="NifModelCameraLensResult.ShiftX" />, <see cref="NifModelCameraLensResult.ShiftY" />) in normalized
///         device coordinates; the reader reports it (Degraded). The total-angle alternative atan(T) - atan(B) was not
///         chosen because it would also rescale the image. A frustum outside the lens domain (a non-finite value; a zero
///         or mirrored perspective extent, which glTF's positive yfov and aspectRatio cannot express; a perspective near
///         plane that is not positive; an orthographic near plane below zero or a zero orthographic extent; a far plane
///         not beyond the near plane) is refused with the reason, never clamped.
///     </para>
/// </remarks>
internal static class NifModelCameraLens
{
    /// <summary>Maps one stored frustum.</summary>
    /// <param name="frustum">The stored frustum.</param>
    /// <returns>The lens with its dropped shift, or the refusal.</returns>
    public static NifModelCameraLensResult Map(NifModelCameraFrustum frustum)
    {
        if (!frustum.IsFinite)
        {
            return Refused("a frustum value is not finite");
        }

        var width = (double)frustum.Right - frustum.Left;
        var height = (double)frustum.Top - frustum.Bottom;
        double near = frustum.Near;
        double far = frustum.Far;
        var shiftX = width != 0 ? ((double)frustum.Right + frustum.Left) / width : 0;
        var shiftY = height != 0 ? ((double)frustum.Top + frustum.Bottom) / height : 0;
        if (frustum.IsOrthographic)
        {
            if (width == 0 || height == 0)
            {
                return Refused("an orthographic extent is zero");
            }

            if (near < 0)
            {
                return Refused("the orthographic near plane is negative");
            }

            if (!(far > near))
            {
                return Refused("the far plane is not beyond the near plane");
            }

            return new NifModelCameraLensResult(null,
                new SceneOrthographicCamera(width / 2, height / 2, near, far), null, shiftX, shiftY);
        }

        if (!(width > 0) || !(height > 0))
        {
            return Refused("a perspective extent is zero or mirrored (Right <= Left or Top <= Bottom)");
        }

        if (!(near > 0))
        {
            return Refused("the perspective near plane is not positive");
        }

        if (!(far > near))
        {
            return Refused("the far plane is not beyond the near plane");
        }

        var verticalFieldOfView = 2 * Math.Atan(height / 2);
        var aspect = width / height;
        if (!double.IsFinite(aspect) || !(aspect > 0) || !(verticalFieldOfView > 0))
        {
            return Refused("the aspect ratio or field of view is not a finite positive number");
        }

        return new NifModelCameraLensResult(new ScenePerspectiveCamera(verticalFieldOfView, near, far, aspect), null,
            null, shiftX, shiftY);
    }

    private static NifModelCameraLensResult Refused(string reason)
    {
        return new NifModelCameraLensResult(null, null, reason, 0, 0);
    }
}
