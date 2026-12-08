namespace BethesdaMultitool;

/// <summary>
///     The UI work one live frame hands back to its host (R1 cut C1 lifts these writes out of
///     <c>WorldView3DControl.RenderFrameD3D12</c>): the weather-driven wind speed for the lighting panel's slider, the
///     HUD counts, and the frame's pacing sample for the HUD's frame-rate window. The body fills it by reference at the
///     points where it used to make those writes itself, so a frame that throws part-way still hands back exactly the
///     parts it reached; <c>OnRendering</c> publishes them after the body, in the body's former order (wind display,
///     then HUD, then pacing sample, which the HUD reads before this frame's sample joins it).
/// </summary>
/// <param name="WindSpeedDisplay">
///     The weather-driven wind speed for <c>LightingPanel.SetWindSpeedDisplay</c>; null when a manual override is set
///     or the body did not reach its wind setup.
/// </param>
/// <param name="HudReady">The body reached its HUD point and the five counts below are this frame's.</param>
/// <param name="HudVisibleCells">Visible cells (every loaded cell in an interior).</param>
/// <param name="HudTotalCells">Loaded cells.</param>
/// <param name="HudVisibleWater">Water draws.</param>
/// <param name="HudVisibleReferences">Placed references drawn.</param>
/// <param name="HudVisibleNavMesh">Navigation meshes drawn.</param>
/// <param name="PacingMilliseconds">
///     The frame's completion-to-completion time for the pacing window; null until the body has presented the frame
///     and measured its delivery interval. Independent of optional diagnostic sampling.
/// </param>
internal readonly record struct LiveFrameResult(
    float? WindSpeedDisplay,
    bool HudReady,
    int HudVisibleCells,
    int HudTotalCells,
    int HudVisibleWater,
    int HudVisibleReferences,
    int HudVisibleNavMesh,
    double? PacingMilliseconds)
{
    internal string? SkyPreviewLabel { get; init; }
}
