using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     Everything the live frame body (<c>WorldView3DControl.RenderFrameD3D12</c>) reads from the control's fields and
///     its XAML, read ONCE per frame on the UI thread by <c>OnRendering</c> right before the body runs (R1 cut C1). The
///     body reads this record instead of those fields. What the frame writes before it reads it stays a field read (the
///     camera far plane, the resolved sun direction, the bound atmosphere and light-tile addresses, the lazily created
///     targets and descriptor slots), and the helpers the body calls keep their own field reads until the shared pass
///     recorders (C2) take them as arguments; the world context is the exception, handed to them from here. Passed by
///     reference; building it allocates nothing.
/// </summary>
/// <param name="Tonemap">The frame's tonemap, adaptation included, as set on the swap chain before the body.</param>
/// <param name="World">The world context, resolved once for the tonemap and the body.</param>
/// <param name="Projection">The view's projection mode (<see cref="ProjectionMode.None" /> = perspective).</param>
/// <param name="AzimuthDegrees">The projection camera's azimuth.</param>
/// <param name="ProjectionFocus">The projection camera's focus point.</param>
/// <param name="CameraPosition">The perspective camera's position after this frame's controller update.</param>
/// <param name="CameraForward">The perspective camera's forward axis.</param>
/// <param name="CameraFovYRadians">The perspective camera's vertical field of view.</param>
/// <param name="CameraNearPlane">The perspective camera's near plane.</param>
/// <param name="RenderDistance">The streaming radius, in world units.</param>
/// <param name="CellSize">The active worldspace's cell edge, in world units.</param>
/// <param name="ShowTerrain">The Terrain layer toggle.</param>
/// <param name="ShowReferences">The Meshes (placed references) layer toggle.</param>
/// <param name="ShowWater">The Water layer toggle.</param>
/// <param name="ShowSky">The Skybox toggle.</param>
/// <param name="ShowLighting">The Lighting toggle.</param>
/// <param name="ShowShadows">The Shadows toggle.</param>
/// <param name="ShowWireframe">The cell-grid overlay toggle.</param>
/// <param name="ShowNavMesh">The navigation overlay toggle.</param>
/// <param name="ShowCollision">The collision-cage overlay toggle.</param>
/// <param name="WaterReflectionActive">The Water Reflections toggle AND its environment kill-switch.</param>
/// <param name="HdrGuiActive">The Screen effects radio is on HDR.</param>
/// <param name="IsInterior">An interior cell is loaded.</param>
/// <param name="Game">The loaded game (<see cref="BethesdaGame.Unknown" /> without data).</param>
/// <param name="GameHour">The time-of-day slider's hour.</param>
/// <param name="WindStrength">The manual wind override; null follows the weather.</param>
/// <param name="WindClockSeconds">The SpeedTree wind clock, advanced by <c>OnRendering</c> before the body.</param>
/// <param name="PinnedAnimationSeconds">
///     The profiler's pinned animation clock for the frame it reads back (--profile-end-backbuffer-clock): the
///     reference animation and wind, the sky and clouds and the water are drawn at this time instead of the live
///     clocks, as a pinned capture draws them. Null on every other frame.
/// </param>
/// <param name="PinnedShadowPrime">
///     This pinned frame is the readback's prime frame: it renders every sun-shadow cascade at the pinned time and
///     records no readback, so the next pinned frame samples shadows drawn at that time. False on every other frame.
/// </param>
/// <param name="HiddenCategories">
///     The view's hidden placed-object categories: the control's live set, which the body does not change.
/// </param>
/// <param name="CompositionScaleX">The render panel's horizontal composition (DPI) scale, for the LDR overlays.</param>
/// <param name="CompositionScaleY">The render panel's vertical composition (DPI) scale, for the LDR overlays.</param>
/// <param name="ExportFramingVisible">The Export tab is selected with valid bounds and "Show framing" on.</param>
/// <param name="ExportFramingLines">
///     The export framing edge list, rebuilt by <c>OnRendering</c> when it was dirty and the overlay draws.
/// </param>
/// <param name="ControllerMilliseconds">This frame's camera-controller update time, for the frame profiler.</param>
/// <param name="RawDeltaSeconds">This frame's raw (unfiltered) timestep, for the frame profiler.</param>
internal readonly record struct LiveFrameInputs(
    GpuTonemapSettings Tonemap,
    FrameWorldContext World,
    ProjectionMode Projection,
    float AzimuthDegrees,
    Vector3 ProjectionFocus,
    Vector3 CameraPosition,
    Vector3 CameraForward,
    float CameraFovYRadians,
    float CameraNearPlane,
    float RenderDistance,
    float CellSize,
    bool ShowTerrain,
    bool ShowReferences,
    bool ShowWater,
    bool ShowSky,
    bool ShowLighting,
    bool ShowShadows,
    bool ShowWireframe,
    bool ShowNavMesh,
    bool ShowCollision,
    bool WaterReflectionActive,
    bool HdrGuiActive,
    bool IsInterior,
    BethesdaGame Game,
    float GameHour,
    float? WindStrength,
    float WindClockSeconds,
    float? PinnedAnimationSeconds,
    bool PinnedShadowPrime,
    IReadOnlyCollection<PlacedObjectCategory> HiddenCategories,
    float CompositionScaleX,
    float CompositionScaleY,
    bool ExportFramingVisible,
    Vector3[]? ExportFramingLines,
    double ControllerMilliseconds,
    float RawDeltaSeconds)
{
    /// <summary>An orthographic, isometric or trimetric projection replaces the perspective camera.</summary>
    public bool ProjectionActive => Projection != ProjectionMode.None;
}
