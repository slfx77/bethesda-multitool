using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>One initial eye bearing for the native standalone scene viewer.</summary>
internal readonly record struct BethesdaViewerOrbitPreset(
    float AzimuthDegrees,
    float ElevationDegrees);

/// <summary>
///     Presentation defaults shared by the native mesh and actor viewer. Scene purpose is explicit
///     so actor-facing choices cannot accidentally change raw-NIF inspection or dedicated sky framing.
/// </summary>
internal static class BethesdaViewerPresentationPolicy
{
    private const float DefaultAssetAzimuthDegrees = 315f;
    private const float DefaultAssetElevationDegrees = 30f;

    private const float RawSkyElevationDegrees = -30f;

    // Bethesda actors face world +Y. The native camera measures compass bearing clockwise from +Y,
    // so its frontal eye is 0 degrees. Do not copy the sprite renderer's numeric 90-degree preset:
    // that renderer measures azimuth counter-clockwise from +X, making the same +Y eye read as 90.
    private const float ActorFrontAzimuthDegrees = 0f;
    private const float ActorFrontElevationDegrees = 0f;
    private const float OrbitDegreesPerPixel = 0.35f;

    /// <summary>
    ///     The near-black clear of the scenes that keep their earlier backdrop: classic levels (a level is a world)
    ///     and the purposes no live view produces.
    /// </summary>
    private static readonly Vector4 NeutralSceneClearColor =
        new(0.025f, 0.03f, 0.04f, 1f);

    /// <summary>
    ///     The viewer's navy: the scene-clear input that GammaAces maps to the compatibility WebView's
    ///     <c>#1a1a2e</c> display background (App/Assets/npc-viewer.html), shown as 26, 26, 46 of 255. The native
    ///     scene target is HDR and is tonemapped before presentation, so clearing it directly to 26/255, 26/255,
    ///     46/255 would make the final backdrop too dark. The live viewer only: no capture or tile reads it.
    /// </summary>
    internal static readonly Vector4 NavySceneClearColor =
        new(0.14683776f, 0.14683776f, 0.21248831f, 1f);

    /// <summary>
    ///     Scene value of the stated model-tile backdrop: GammaAces displays it as 128 of 255 (127.9). A model
    ///     that adds to or multiplies what lies behind it is captured over it, opaque, with the live blend
    ///     pipelines.
    /// </summary>
    internal const float StatedBackdropSceneGray = 0.425f;

    /// <summary>
    ///     Whether a capture's display transform shows <see cref="StatedBackdropSceneGray" /> as 128 of 255: exactly
    ///     the GammaAces defaults every model capture target starts with. Under any FALLOUT_VIEWER_* tonemap override
    ///     or FALLOUT_VIEWER_HDR=0 (no tonemap pass) the backdrop mode is declined and the model keeps its refusal.
    /// </summary>
    /// <param name="settings">The capture target's tonemap settings.</param>
    /// <param name="tonemapPassOn">
    ///     Whether the scene target is the HDR float format, so the tonemap pass runs (false under
    ///     FALLOUT_VIEWER_HDR=0, where the clear is shown as round(0.425 x 255) = 108, not 128).
    /// </param>
    internal static bool AdmitsStatedBackdrop(GpuTonemapSettings settings, bool tonemapPassOn) =>
        tonemapPassOn && settings == GpuTonemapSettings.GammaAcesDefaults;

    /// <summary>
    ///     The live viewer's frame clear. A raw NIF (Model Tools > Viewer and the Explore > Assets preview), one
    ///     classic model (the Assets preview pane) and an actor take the one navy, in the light and the dark theme
    ///     alike; a classic level and every other purpose keep the neutral near-black. Ours, not a game's: a
    ///     standalone model has no cell, sky or weather behind it.
    /// </summary>
    internal static Vector4 ResolveSceneClearColor(BethesdaViewerScenePurpose purpose)
    {
        return purpose is BethesdaViewerScenePurpose.RawNif or BethesdaViewerScenePurpose.ClassicMesh ||
               IsActorAppearance(purpose)
            ? NavySceneClearColor
            : NeutralSceneClearColor;
    }

    /// <summary>Resolves the initial orbit without inferring actor identity from asset names.</summary>
    internal static BethesdaViewerOrbitPreset ResolveInitialOrbit(
        BethesdaViewerScenePurpose purpose,
        bool dedicatedRawSky)
    {
        if (dedicatedRawSky)
        {
            return new BethesdaViewerOrbitPreset(
                DefaultAssetAzimuthDegrees,
                RawSkyElevationDegrees);
        }

        return IsActorAppearance(purpose)
            ? new BethesdaViewerOrbitPreset(
                ActorFrontAzimuthDegrees,
                ActorFrontElevationDegrees)
            : new BethesdaViewerOrbitPreset(
                DefaultAssetAzimuthDegrees,
                DefaultAssetElevationDegrees);
    }

    /// <summary>
    ///     Converts a pointer drag into the classic direct-manipulation orbit used by the former
    ///     WebView and the sister tools' Three.js OrbitControls. Dragging right moves the eye toward
    ///     screen-left so the model follows the pointer; dragging down moves the eye toward screen-up.
    ///     The purpose remains explicit so actor and raw-view contracts stay independent.
    /// </summary>
    internal static Vector2 OrbitDegreesForPointerDelta(
        Vector2 pixelDelta,
        BethesdaViewerScenePurpose purpose)
    {
        if (!float.IsFinite(pixelDelta.X) ||
            !float.IsFinite(pixelDelta.Y) ||
            !Enum.IsDefined(purpose))
        {
            return Vector2.Zero;
        }

        return new Vector2(
            pixelDelta.X * OrbitDegreesPerPixel,
            pixelDelta.Y * OrbitDegreesPerPixel);
    }

    private static bool IsActorAppearance(BethesdaViewerScenePurpose purpose)
    {
        return purpose is BethesdaViewerScenePurpose.NpcAppearance or
            BethesdaViewerScenePurpose.CreatureAppearance;
    }
}
