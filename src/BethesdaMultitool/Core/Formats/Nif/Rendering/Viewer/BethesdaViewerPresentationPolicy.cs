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
    ///     The viewer's navy: the compatibility WebView's <c>#1a1a2e</c> display background
    ///     (App/Assets/npc-viewer.html), 26, 26, 46 of 255, as its bytes over 255. Every standalone scene ends with the
    ///     plain clamp (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" />), which shows a scene value from 0
    ///     to 1 as itself, so the clamp shows these as 26, 26, 46. (Under GammaAces, until the owner ruling of December
    ///     17, 2026, the clear was its inverse, 0.14683776, 0.14683776, 0.21248831.) The live viewer only: no capture or
    ///     tile reads it.
    /// </summary>
    internal static readonly Vector4 NavySceneClearColor =
        new(26f / 255f, 26f / 255f, 46f / 255f, 1f);

    /// <summary>
    ///     Whether a capture's display transform is exactly the canonical one, so the stated backdrop's scene value
    ///     (<see cref="BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue" />) shows as the 128 of 255 the tile
    ///     marker states. A model that adds to or multiplies what lies behind it is then captured over it, opaque, with
    ///     the live blend pipelines. A FALLOUT_VIEWER_* tonemap, exposure or bloom override that changes the settings,
    ///     or FALLOUT_VIEWER_HDR=0 (no tonemap pass), declines the backdrop mode and the model keeps its refusal, as
    ///     those overrides keep every tile from the disk. An override that leaves the settings equal to the canonical
    ///     (FALLOUT_VIEWER_TONEMAP=off) changes nothing and is admitted.
    /// </summary>
    /// <param name="settings">The capture target's tonemap settings, the resolved transform.</param>
    /// <param name="canonical">
    ///     The scene's canonical transform (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" />).
    /// </param>
    /// <param name="tonemapPassOn">
    ///     Whether the scene target is the HDR float format, so the tonemap pass runs (false under
    ///     FALLOUT_VIEWER_HDR=0).
    /// </param>
    internal static bool AdmitsStatedBackdrop(GpuTonemapSettings settings, GpuTonemapSettings canonical,
        bool tonemapPassOn) =>
        tonemapPassOn && settings == canonical;

    /// <summary>
    ///     The live viewer's frame clear. A raw NIF (Model Tools > Viewer and the Explore > Assets preview), one
    ///     classic model (the Assets preview pane) and an actor take the one navy, in the light and the dark theme
    ///     alike; a classic level and every other purpose keep the neutral near-black. Ours, not a game's: a
    ///     standalone model has no cell, sky or weather behind it.
    /// </summary>
    internal static Vector4 ResolveSceneClearColor(BethesdaViewerScenePurpose purpose)
    {
        return TakesViewerBackdrop(purpose)
            ? NavySceneClearColor
            : NeutralSceneClearColor;
    }

    /// <summary>
    ///     Whether a purpose's live view takes the person's Viewer background (Settings): exactly the purposes that
    ///     take the navy (a raw NIF, one classic model, an actor). A classic level and every other purpose never do.
    /// </summary>
    /// <param name="purpose">The scene's purpose.</param>
    /// <returns>True when the view draws the setting.</returns>
    internal static bool TakesViewerBackdrop(BethesdaViewerScenePurpose purpose) =>
        purpose is BethesdaViewerScenePurpose.RawNif or BethesdaViewerScenePurpose.ClassicMesh or
            BethesdaViewerScenePurpose.StandaloneGeometry ||
        IsActorAppearance(purpose);

    /// <summary>
    ///     The LIVE viewer's frame clear with the person's Viewer background: for a purpose that takes it, the chosen
    ///     color's scene value (<see cref="SceneClearForDisplayColor" />) for the color kind, else the navy (the image
    ///     kind is drawn over this clear by the background pass); every other purpose keeps the neutral near-black.
    ///     Every standalone scene ends with the plain clamp, which shows a scene value from 0 to 1 as itself, so each
    ///     value is its display bytes over 255; a FALLOUT_VIEWER_TONEMAP override never changes them.
    ///     Read by the live panel's frame only: no tile, thumbnail or windowless capture calls it.
    /// </summary>
    /// <param name="purpose">The scene's purpose.</param>
    /// <param name="backdrop">The setting the live views use (<see cref="ViewerBackdrop.ForEnvironment" />).</param>
    /// <returns>The scene clear, alpha 1.</returns>
    internal static Vector4 ResolveSceneClearColor(BethesdaViewerScenePurpose purpose, ViewerBackdrop backdrop)
    {
        ArgumentNullException.ThrowIfNull(backdrop);
        if (!TakesViewerBackdrop(purpose))
        {
            return NeutralSceneClearColor;
        }

        return backdrop.Kind == ViewerBackdropKind.Color
            ? SceneClearForDisplayColor(backdrop.Rgb)
            : NavySceneClearColor;
    }

    /// <summary>
    ///     The scene clear that the plain clamp shows as the display color <paramref name="rgb" /> (0xRRGGBB, sRGB):
    ///     each channel's byte over 255. For #1A1A2E it is <see cref="NavySceneClearColor" />.
    /// </summary>
    /// <param name="rgb">The display color.</param>
    /// <returns>The scene clear, alpha 1.</returns>
    internal static Vector4 SceneClearForDisplayColor(uint rgb)
    {
        var red = ((rgb >> 16) & 0xFFu) / 255f;
        var green = ((rgb >> 8) & 0xFFu) / 255f;
        var blue = (rgb & 0xFFu) / 255f;
        return new Vector4(red, green, blue, 1f);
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
