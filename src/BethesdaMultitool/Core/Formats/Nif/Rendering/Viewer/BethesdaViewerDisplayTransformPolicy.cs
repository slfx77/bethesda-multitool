// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The display transform that ends a standalone viewer scene, per game and purpose. Read by the live viewer's frame
///     (BethesdaSceneViewerControl.RenderNativeFrame: the actor preview and the dialogue speaker view) and by every
///     windowless native capture (NpcNativeCapture12.SetCaptureScene: render npc --gpu with or without --portrait, the
///     Actors tab's native tiles, dialogue speak and model tiles). World views choose their own
///     (<see cref="GpuTonemapSettings.ForGame" /> and the world captures) and never read this.
///     <para>
///         Owner ruling of December 8, 2026: Fallout 3 and New Vegas actor previews and portraits end with a plain
///         clamp (tonemap.frag.hlsl mode 0 returns saturate(hdr.rgb) with no exposure) instead of GammaAces,
///         pow(ACES(x^2.2), 1/2.2), which shows a scene value 0.5 as 0.60 and raised New Vegas face contrast from 30
///         to 39% and saturation from 0.09 to 0.13. Every other game keeps GammaAces until its original's tone step is
///         checked. No cell grade is added: a standalone actor has no cell.
///     </para>
///     <para>
///         Skyrim's was checked on December 16, 2026: its step multiplies a color by one factor taken from its
///         luminance (imagespace002.fxp pair 13, ApplySkyrimTonemapBlendCinematic in tonemap.frag.hlsl), so it never
///         shifts a color, while GammaAces bends red, green and blue each on its own and showed the brown skin of
///         Adara (00013385) as orange: 160, 79, 54 instead of 133, 77, 60. Its people and creatures end with the clamp
///         too. Its factor needs the adapted light of a scene, which a standalone actor does not have.
///     </para>
/// </summary>
internal static class BethesdaViewerDisplayTransformPolicy
{
    /// <summary>
    ///     The scene's transform before the diagnostic overrides: the plain clamp for a Fallout 3, New Vegas or Skyrim NPC or
    ///     creature, GammaAces for every other pair (the transform every native actor target started with before the
    ///     ruling). The clamp is written as <see cref="GpuTonemapSettings.ForGame" /> writes Morrowind's
    ///     (GammaAcesDefaults with the LegacyClamp mode), so every field but the mode is the default's. Creatures count
    ///     as actors here: the ruling says "actor previews and portraits" (NPC-FACE-2 OPEN 10).
    /// </summary>
    /// <param name="game">The scene's game.</param>
    /// <param name="purpose">The scene's purpose.</param>
    /// <returns>The canonical settings; no environment variable is read.</returns>
    internal static GpuTonemapSettings Canonical(BethesdaGame game, BethesdaViewerScenePurpose purpose) =>
        game is (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim) &&
        purpose is (BethesdaViewerScenePurpose.NpcAppearance or BethesdaViewerScenePurpose.CreatureAppearance)
            ? GpuTonemapSettings.GammaAcesDefaults with { Mode = GpuTonemapMode.LegacyClamp }
            : GpuTonemapSettings.GammaAcesDefaults;

    /// <summary>
    ///     The scene's transform as drawn: <see cref="Canonical" /> through
    ///     <see cref="GpuTonemapSettings.ApplyOverrides" /> (the FALLOUT_VIEWER_TONEMAP, _BLOOM, _TES4_BLOOM_PASSES and
    ///     _EXPOSURE diagnostics). Computed on each call, once per live frame and once per capture scene, and never
    ///     cached: the override tests set FALLOUT_VIEWER_TONEMAP per test, and a process-level value would go stale by
    ///     test order. It costs a few environment reads, as the world view already pays each frame.
    /// </summary>
    /// <param name="game">The scene's game.</param>
    /// <param name="purpose">The scene's purpose.</param>
    /// <returns>The settings the live surface or the capture target resolves with.</returns>
    internal static GpuTonemapSettings Resolve(BethesdaGame game, BethesdaViewerScenePurpose purpose) =>
        GpuTonemapSettings.ApplyOverrides(Canonical(game, purpose));

    /// <summary>
    ///     The scene value of the stated model-tile backdrop that <paramref name="canonical" /> shows as 128 of 255.
    ///     GammaAces keeps <see cref="BethesdaViewerPresentationPolicy.StatedBackdropSceneGray" /> (0.425, shown as
    ///     127.9); the plain clamp shows a scene value as itself, so its value is 128 / 255. Model tiles are raw NIF,
    ///     standalone geometry and classic purposes, whose canonical transform is GammaAces, so the persisted marker
    ///     (AssetModelThumbnailPersistence.StatedBackdropTileRule, scene-gray 0.425) still spells their backdrop.
    /// </summary>
    /// <param name="canonical">The canonical transform (<see cref="Canonical" />), never the resolved one.</param>
    /// <returns>The gray scene value of the opaque clear.</returns>
    internal static float StatedBackdropSceneValue(GpuTonemapSettings canonical) =>
        BethesdaViewerPresentationPolicy.InvertsGammaAces(canonical)
            ? BethesdaViewerPresentationPolicy.StatedBackdropSceneGray
            : 128f / 255f;
}
