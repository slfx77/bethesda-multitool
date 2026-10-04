namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The NiFrustum of one NiCamera exactly as stored: the six floats Frustum Left, Right, Top, Bottom, Near and Far and
///     the Use Orthographic Projection byte (nif.xml NiCamera). FNV PC <c>NiCamera::LoadBinary</c> (0xA71450) reads the
///     six floats into <c>m_kViewFrustum</c> (+0xDC to +0xF0) in this order and stores <c>m_bOrtho = (byte != 0)</c>
///     (+0xF4) (TestOutput/cut2-nif-cameras-20261002/MEASURE.md section 1).
/// </summary>
/// <param name="Left">Frustum Left: the signed left extent at unit distance along the view direction (orthographic: in view space).</param>
/// <param name="Right">Frustum Right: the signed right extent, likewise.</param>
/// <param name="Top">Frustum Top: the signed top extent, likewise.</param>
/// <param name="Bottom">Frustum Bottom: the signed bottom extent, likewise.</param>
/// <param name="Near">Frustum Near: the near clip distance along the view direction.</param>
/// <param name="Far">Frustum Far: the far clip distance along the view direction.</param>
/// <param name="OrthographicByte">The stored Use Orthographic Projection byte (any value; the engine tests it against zero).</param>
internal readonly record struct NifModelCameraFrustum(
    float Left,
    float Right,
    float Top,
    float Bottom,
    float Near,
    float Far,
    byte OrthographicByte)
{
    /// <summary>True when the engine renders the camera orthographically (the stored byte is not zero).</summary>
    public bool IsOrthographic => OrthographicByte != 0;

    /// <summary>True when every one of the six floats is finite.</summary>
    public bool IsFinite => float.IsFinite(Left) && float.IsFinite(Right) && float.IsFinite(Top) &&
                            float.IsFinite(Bottom) && float.IsFinite(Near) && float.IsFinite(Far);

    /// <summary>
    ///     True when the frustum is centered on the view direction, compared bit for bit as the census did (Left equals
    ///     -Right and Bottom equals -Top; 627 of 627 retail cameras). A non-finite frustum is never symmetric.
    /// </summary>
    public bool IsSymmetric => IsFinite && Left == -Right && Bottom == -Top;
}
