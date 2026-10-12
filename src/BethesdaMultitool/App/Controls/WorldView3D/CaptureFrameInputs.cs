using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     Everything the offscreen scene capture (<c>WorldView3DControl.CaptureSceneCoreAsync</c>) reads from the
///     control's fields and XAML, read ONCE on the UI thread where the capture first needs them, before it selects the
///     camera cell's water (R1 cut C1). The prime and real passes read this record; what the capture writes before it
///     reads it (the camera far plane, the frame clock, the tonemap telemetry, the capture SRV slots and reflection
///     flags, the values every b3 bind and shadow pass publish) stays a field read, and the helpers it calls keep
///     their own field reads until C2, except the world context, which they receive from here.
/// </summary>
/// <param name="World">The world context, resolved once for the whole capture.</param>
/// <param name="Game">The loaded game (<see cref="BethesdaGame.Unknown" /> without data).</param>
/// <param name="IsInterior">An interior cell is loaded.</param>
/// <param name="HdrGuiActive">The Screen effects radio is on HDR.</param>
/// <param name="CameraPosition">The camera position the profiler set and the live frames settled at.</param>
/// <param name="CameraForward">The camera's forward axis.</param>
/// <param name="CameraNearPlane">The camera's near plane.</param>
/// <param name="RenderDistance">The streaming radius, in world units.</param>
/// <param name="CellSize">The active worldspace's cell edge, in world units.</param>
/// <param name="ShowTerrain">The Terrain layer toggle.</param>
/// <param name="ShowReferences">The Meshes (placed references) layer toggle.</param>
/// <param name="ShowWater">The Water layer toggle.</param>
/// <param name="ShowSky">The Skybox toggle.</param>
/// <param name="ShowLighting">The Lighting toggle.</param>
/// <param name="ShowShadows">The Shadows toggle.</param>
/// <param name="WaterReflectionActive">The Water Reflections toggle AND its environment kill-switch.</param>
/// <param name="WindStrength">The manual wind override; null follows the weather.</param>
/// <param name="WindClockSeconds">The live SpeedTree wind clock (the capture does not advance it).</param>
/// <param name="GameHour">The time-of-day hour.</param>
/// <param name="GameDay">The lunar-cycle day.</param>
/// <param name="ClimateTiming">The active climate's sunrise, sunset and moon-phase timing.</param>
/// <param name="PlacedLightCountAtEntry">
///     The placed lights the last b3 bind (the last live frame) selected, which the capture logs before its own bind
///     replaces them.
/// </param>
internal readonly record struct CaptureFrameInputs(
    FrameWorldContext World,
    BethesdaGame Game,
    bool IsInterior,
    bool HdrGuiActive,
    Vector3 CameraPosition,
    Vector3 CameraForward,
    float CameraNearPlane,
    float RenderDistance,
    float CellSize,
    bool ShowTerrain,
    bool ShowReferences,
    bool ShowWater,
    bool ShowSky,
    bool ShowLighting,
    bool ShowShadows,
    bool WaterReflectionActive,
    float? WindStrength,
    float WindClockSeconds,
    float GameHour,
    float GameDay,
    AtmosphereState.ClimateTiming ClimateTiming,
    int PlacedLightCountAtEntry);
