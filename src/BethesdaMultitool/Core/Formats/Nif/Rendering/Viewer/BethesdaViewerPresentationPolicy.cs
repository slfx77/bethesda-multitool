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
    ///     46/255 would make the final backdrop too dark under GammaAces. Under the plain clamp of a Fallout 3 or New
    ///     Vegas actor the navy is #1A1A2E / 255 instead (the frame clear with the Viewer background setting). The
    ///     live viewer only: no capture or tile reads it.
    /// </summary>
    internal static readonly Vector4 NavySceneClearColor =
        new(0.14683776f, 0.14683776f, 0.21248831f, 1f);

    /// <summary>
    ///     Scene value of the stated model-tile backdrop under GammaAces, which displays it as 128 of 255 (127.9); the
    ///     value a capture clears to follows its scene's canonical transform
    ///     (<see cref="BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue" />). A model that adds to or
    ///     multiplies what lies behind it is captured over it, opaque, with the live blend pipelines.
    /// </summary>
    internal const float StatedBackdropSceneGray = 0.425f;

    /// <summary>
    ///     Whether a capture's display transform shows the stated backdrop's scene value
    ///     (<see cref="BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue" />) as 128 of 255: exactly the
    ///     scene's canonical transform (GammaAces for a model, the plain clamp for a Fallout 3 or New Vegas actor). A
    ///     FALLOUT_VIEWER_* tonemap, exposure or bloom override that changes the settings, or FALLOUT_VIEWER_HDR=0 (no
    ///     tonemap pass), declines the backdrop mode and the model keeps its refusal. An override that leaves the
    ///     settings equal to the canonical (FALLOUT_VIEWER_TONEMAP=off on a Fallout 3 or New Vegas actor) changes
    ///     nothing and is admitted.
    /// </summary>
    /// <param name="settings">The capture target's tonemap settings, the resolved transform.</param>
    /// <param name="canonical">
    ///     The scene's canonical transform (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" />).
    /// </param>
    /// <param name="tonemapPassOn">
    ///     Whether the scene target is the HDR float format, so the tonemap pass runs (false under
    ///     FALLOUT_VIEWER_HDR=0, where the GammaAces clear is shown as round(0.425 x 255) = 108, not 128).
    /// </param>
    internal static bool AdmitsStatedBackdrop(GpuTonemapSettings settings, GpuTonemapSettings canonical,
        bool tonemapPassOn) =>
        tonemapPassOn && settings == canonical;

    /// <summary>
    ///     Whether the viewer's backdrop values (the navy, a chosen color, the picture's texels) are authored through
    ///     the inverse of GammaAces for <paramref name="canonical" />: every transform but the plain clamp, as all were
    ///     before the ruling of December 8, 2026 (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" /> gives
    ///     only these two). The plain clamp (tonemap.frag.hlsl mode 0, saturate(hdr.rgb) with no exposure) shows a
    ///     scene value from 0 to 1 as itself, so under it a display byte's scene value is the byte over 255.
    /// </summary>
    /// <param name="canonical">The scene's canonical transform, never the resolved one.</param>
    /// <returns>True for GammaAces; false for the plain clamp.</returns>
    internal static bool InvertsGammaAces(GpuTonemapSettings canonical) =>
        canonical.Mode != GpuTonemapMode.LegacyClamp;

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
    ///     The values follow the scene's canonical display transform, never the resolved one, so a game whose
    ///     canonical is GammaAces keeps exactly these values under any FALLOUT_VIEWER_TONEMAP override: under GammaAces
    ///     the navy is <see cref="NavySceneClearColor" />; under the plain clamp of a Fallout 3 or New Vegas actor it
    ///     is #1A1A2E / 255, which the clamp shows as 26, 26, 46 as GammaAces shows the constant.
    ///     Read by the live panel's frame only: no tile, thumbnail or windowless capture calls it.
    /// </summary>
    /// <param name="purpose">The scene's purpose.</param>
    /// <param name="backdrop">The setting the live views use (<see cref="ViewerBackdrop.ForEnvironment" />).</param>
    /// <param name="canonical">
    ///     The scene's canonical transform (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" />).
    /// </param>
    /// <returns>The scene clear, alpha 1.</returns>
    internal static Vector4 ResolveSceneClearColor(BethesdaViewerScenePurpose purpose, ViewerBackdrop backdrop,
        GpuTonemapSettings canonical)
    {
        ArgumentNullException.ThrowIfNull(backdrop);
        if (!TakesViewerBackdrop(purpose))
        {
            return NeutralSceneClearColor;
        }

        if (backdrop.Kind == ViewerBackdropKind.Color)
        {
            return SceneClearForDisplayColor(backdrop.Rgb, canonical);
        }

        return InvertsGammaAces(canonical)
            ? NavySceneClearColor
            : SceneClearForDisplayColor(ViewerBackdrop.NavyRgb, canonical);
    }

    /// <summary>
    ///     The scene clear that <paramref name="canonical" /> shows as the display color <paramref name="rgb" />
    ///     (0xRRGGBB, sRGB). Under GammaAces each channel goes through <see cref="InverseGammaAces" />: for #1A1A2E it
    ///     is <see cref="NavySceneClearColor" /> to five decimals, the way that constant was made. Under the plain
    ///     clamp each channel is its byte over 255 (<see cref="InvertsGammaAces" />).
    /// </summary>
    /// <param name="rgb">The display color.</param>
    /// <param name="canonical">The scene's canonical transform, never the resolved one.</param>
    /// <returns>The scene clear, alpha 1.</returns>
    internal static Vector4 SceneClearForDisplayColor(uint rgb, GpuTonemapSettings canonical)
    {
        var red = ((rgb >> 16) & 0xFFu) / 255f;
        var green = ((rgb >> 8) & 0xFFu) / 255f;
        var blue = (rgb & 0xFFu) / 255f;
        return InvertsGammaAces(canonical)
            ? new Vector4(InverseGammaAces(red), InverseGammaAces(green), InverseGammaAces(blue), 1f)
            : new Vector4(red, green, blue, 1f);
    }

    /// <summary>
    ///     The inverse of the viewer's GammaAces display transform for one channel: the display value is decoded with
    ///     the power 2.2, the ACES fit m = x (2.51 x + 0.03) / (x (2.43 x + 0.59) + 0.14) is solved for x (the root of
    ///     (2.43 m - 2.51) x^2 + (0.59 m - 0.03) x + 0.14 m = 0 that is 0 or more), and x is encoded with the power
    ///     1 / 2.2. 0 gives 0, 1 gives the scene value GammaAces shows as exactly 1. The background pass's shader
    ///     (viewer_backdrop.frag.hlsl) evaluates the same expression per texel.
    /// </summary>
    /// <param name="displayValue">The display value, 0 to 1 (clamped; not finite reads as 0).</param>
    /// <returns>The scene value.</returns>
    internal static float InverseGammaAces(float displayValue)
    {
        var display = float.IsFinite(displayValue) ? Math.Clamp((double)displayValue, 0.0, 1.0) : 0.0;
        var mapped = Math.Pow(display, 2.2);
        var a = (2.43 * mapped) - 2.51;
        var b = (0.59 * mapped) - 0.03;
        var c = 0.14 * mapped;
        var linear = (-b - Math.Sqrt((b * b) - (4.0 * a * c))) / (2.0 * a);
        return (float)Math.Pow(Math.Max(linear, 0.0), 1.0 / 2.2);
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
