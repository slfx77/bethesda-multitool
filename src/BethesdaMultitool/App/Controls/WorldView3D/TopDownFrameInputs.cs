namespace BethesdaMultitool;

/// <summary>
///     What the 2D map's top-down pass (<c>WorldView3DControl.RenderTopDownAsync</c>) reads from the control's fields
///     and XAML, read ONCE on the UI thread right after its world sync (R1 cut C1). The sync can change the selected
///     world, the cell size and the camera near plane, so nothing is read before it; everything the pass reads after it
///     comes from here. The pass's own state (the interior ceiling clip, the reused target) and the renderer flags it
///     saves, overrides and restores stay field reads.
/// </summary>
/// <param name="World">The world context after the sync, for the b3 bind and the tonemap it resolves.</param>
/// <param name="MaxFinalDimension">The caller's long-edge cap for the returned raster.</param>
/// <param name="CellSize">The active worldspace's cell edge, in world units.</param>
/// <param name="CameraNearPlane">
///     The camera's near plane (handed to water with no depth SRV, so the shader does not use it).
/// </param>
internal readonly record struct TopDownFrameInputs(
    FrameWorldContext World,
    int MaxFinalDimension,
    float CellSize,
    float CameraNearPlane);
