// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The display transform that ends a standalone viewer scene. Read by the live viewer's frame
///     (BethesdaSceneViewerControl.RenderNativeFrame: the actor preview, the dialogue speaker view and the model
///     previews) and by every windowless native capture (NpcNativeCapture12.SetCaptureScene: render npc --gpu with or
///     without --portrait, the Actors tab's native tiles, dialogue speak and model tiles). World views choose their own
///     (<see cref="GpuTonemapSettings.ForGame" /> and the world captures) and never read this.
///     <para>
///         Owner ruling of December 17, 2026: nothing uses GammaAces, pow(ACES(x^2.2), 1/2.2), any more, and the mode
///         is removed. Every standalone scene, of every game and purpose (people and creatures, raw NIFs, standalone
///         geometry, classic meshes and levels), ends with the plain clamp: tonemap.frag.hlsl mode 0 returns
///         saturate(hdr.rgb), with no exposure. No cell grade is added: a standalone scene has no cell.
///     </para>
///     <para>
///         History. December 8, 2026: Fallout 3 and New Vegas actors left GammaAces, which shows a scene value 0.5 as
///         0.60 and raised New Vegas face contrast from 30 to 39% and saturation from 0.09 to 0.13. December 16, 2026:
///         Skyrim's followed; its own tone step multiplies a color by one factor taken from its luminance, while
///         GammaAces bends red, green and blue each on its own and showed the brown skin of Adara (00013385) as 160,
///         79, 54 instead of 133, 77, 60. December 17, 2026: every other scene; on Oblivion's Jauffre the robe's
///         average went from 82, 61, 34 under GammaAces to 78, 63, 43 under the clamp.
///     </para>
/// </summary>
internal static class BethesdaViewerDisplayTransformPolicy
{
    /// <summary>
    ///     The scene value of the stated model-tile backdrop: 128 of 255, which the plain clamp shows as itself
    ///     (AssetModelThumbnailPersistence.StatedBackdropTileRule spells it as display-gray128). It was 0.425 under
    ///     GammaAces, which showed that as 127.9.
    /// </summary>
    internal const float StatedBackdropSceneValue = 128f / 255f;

    /// <summary>
    ///     The scene's transform before the diagnostic overrides: the plain clamp
    ///     (<see cref="GpuTonemapSettings.ClampDefaults" />) for every game and purpose. No environment variable is read.
    /// </summary>
    internal static GpuTonemapSettings Canonical => GpuTonemapSettings.ClampDefaults;

    /// <summary>
    ///     The scene's transform as drawn: <see cref="Canonical" /> through
    ///     <see cref="GpuTonemapSettings.ApplyOverrides" /> (the FALLOUT_VIEWER_TONEMAP, _BLOOM, _TES4_BLOOM_PASSES and
    ///     _EXPOSURE diagnostics). Computed on each call, once per live frame and once per capture scene, and never
    ///     cached: the override tests set FALLOUT_VIEWER_TONEMAP per test, and a process-level value would go stale by
    ///     test order. It costs a few environment reads, as the world view already pays each frame.
    /// </summary>
    /// <returns>The settings the live surface or the capture target resolves with.</returns>
    internal static GpuTonemapSettings Resolve() => GpuTonemapSettings.ApplyOverrides(Canonical);
}
