using System.Numerics;

namespace BethesdaMultitool;

/// <summary>
///     What one 3D export tile (<c>WorldView3DControl.RenderProjectionTileAsync</c>) reads from the control's fields
///     and XAML besides its arguments, read ONCE on the UI thread where the tile first needs the world, before it
///     resolves its tonemap (R1 cut C1). The lighting, fog and sky toggles the tile overrides for its own b3 bind, and
///     the renderer flags it saves and restores, stay field writes and reads.
/// </summary>
/// <param name="World">The world context, for the tonemap and the b3 bind.</param>
/// <param name="CameraNearPlane">
///     The live camera's near plane (handed with no depth SRV, so the shaders do not use it).
/// </param>
/// <param name="CameraPosition">
///     The live camera's position: its height still splits translucent references around the water surface in the
///     export, as it did before C1.
/// </param>
/// <param name="HdrGuiActive">The HDR screen effect, as the live frame reads it: it scales the sky the tile's water mirrors.</param>
internal readonly record struct ExportTileFrameInputs(
    FrameWorldContext World,
    float CameraNearPlane,
    Vector3 CameraPosition,
    bool HdrGuiActive);
