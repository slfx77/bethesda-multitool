using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The outcome of <see cref="NifModelCameraLens.Map" />: exactly one Shared lens, or the refusal that leaves the
///     camera native, together with the lens shift the centered Shared lens cannot carry.
/// </summary>
/// <param name="Perspective">The perspective lens, or null.</param>
/// <param name="Orthographic">The orthographic lens, or null.</param>
/// <param name="Refusal">Why no lens represents the frustum, or null when one does.</param>
/// <param name="ShiftX">
///     (Right + Left) / (Right - Left), in double: the horizontal offset of the projection center in normalized device
///     coordinates, which the centered lens drops (0 for a symmetric frustum).
/// </param>
/// <param name="ShiftY">(Top + Bottom) / (Top - Bottom), likewise vertically.</param>
internal sealed record NifModelCameraLensResult(
    ScenePerspectiveCamera? Perspective,
    SceneOrthographicCamera? Orthographic,
    string? Refusal,
    double ShiftX,
    double ShiftY)
{
    /// <summary>True when a lens represents the frustum.</summary>
    public bool IsMapped => Refusal is null;

    /// <summary>True when the frustum is off-center, so the centered lens drops a shift (Degraded).</summary>
    public bool HasShift => ShiftX != 0 || ShiftY != 0;
}
