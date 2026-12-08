// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     MODEL-PREVIEWS (design 3.1, 6.1 tests 6 to 8): a model that adds to or multiplies what lies behind it is drawn
///     over one stated gray. The display values come from the GammaAces twin in
///     <see cref="BethesdaViewerPreviewLightPolicyTests" />, written from the shader as read.
/// </summary>
public sealed class StatedBackdropTests
{
    /// <summary>
    ///     The backdrop's scene value 0.425 shows as 127.9 of 255. Near miss: the preview's own clear 0.025 shows 3.2,
    ///     so every multiplying model would be a black square.
    /// </summary>
    [Fact]
    public void StatedBackdropDisplaysAsMidGray()
    {
        Assert.Equal(0.425f, BethesdaViewerPresentationPolicy.StatedBackdropSceneGray);
        Assert.InRange(Display(BethesdaViewerPresentationPolicy.StatedBackdropSceneGray), 127.0, 129.0);
        Assert.InRange(Display(0.025), 3.0, 3.5);
    }

    /// <summary>
    ///     A 0.5 texel multiplied into the gray (ZERO/SRC_COLOR) shows 46.0; added to it (ONE/ONE) it shows 225.8.
    ///     Near miss: a black backdrop gives multiply 0 for every texel, so a multiplying model shows no texture.
    /// </summary>
    [Fact]
    public void MultiplyAndAddOverTheBackdropMoveBothWays()
    {
        const double texel = 0.5;
        var gray = (double)BethesdaViewerPresentationPolicy.StatedBackdropSceneGray;
        Assert.Equal(46.0, Display(gray * texel), 0.5);
        Assert.Equal(225.8, Display(gray + texel), 0.5);
    }

    /// <summary>
    ///     The persistence marker spells the backdrop's gray. Near miss: the gray changed without the marker would
    ///     serve tiles drawn over the old backdrop.
    /// </summary>
    [Fact]
    public void MarkerSpellsTheBackdrop()
    {
        Assert.Equal("stated-backdrop/v1;scene-gray0.425;opaque",
            AssetModelThumbnailPersistence.StatedBackdropTileRule);
        var spelled = BethesdaViewerPresentationPolicy.StatedBackdropSceneGray.ToString("0.###",
            CultureInfo.InvariantCulture);
        Assert.Contains("scene-gray" + spelled + ";", AssetModelThumbnailPersistence.StatedBackdropTileRule,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A model's backdrop is admitted only under its canonical GammaAces settings, the ones a model capture target
    ///     is set to; a tonemap mode, exposure or bloom override declines it, since the gray would then not show as
    ///     128. Near miss: admitting any LegacyClamp or GammaAces mode would print "shown as 128 of 255" under
    ///     FALLOUT_VIEWER_TONEMAP=off or FALLOUT_VIEWER_EXPOSURE. With no tonemap pass (FALLOUT_VIEWER_HDR=0, the
    ///     settings unchanged) it is declined too: the clear then shows as 108. Near miss: a predicate that looks at
    ///     the settings alone admits that last row.
    /// </summary>
    [Fact]
    public void BackdropIsAdmittedOnlyUnderTheDefaultTransform()
    {
        var defaults = GpuTonemapSettings.GammaAcesDefaults;
        Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { Mode = GpuTonemapMode.LegacyClamp }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { Exposure = 2f }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { BloomEnabled = !defaults.BloomEnabled }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, defaults, tonemapPassOn: false));
    }

    /// <summary>
    ///     NPC-FACE-2 test (e): the backdrop follows the scene's canonical display transform. Under the plain clamp of
    ///     a Fallout 3 actor the gray's scene value is 128 / 255, which the clamp shows as 128, and those settings
    ///     admit it; under GammaAces it stays 0.425. Settings that differ from the canonical decline in both directions
    ///     (catches a test of the mode against a fixed value instead of the canonical), and so does a missing tonemap
    ///     pass. Near miss: the GammaAces gray under the clamp would show as round(0.425 x 255) = 108.
    /// </summary>
    [Fact]
    public void TheBackdropFollowsTheCanonicalTransform()
    {
        var clamp = BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Fallout3,
            BethesdaViewerScenePurpose.NpcAppearance);
        var aces = GpuTonemapSettings.GammaAcesDefaults;
        Assert.Equal(GpuTonemapMode.LegacyClamp, clamp.Mode);

        var clampGray = BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue(clamp);
        Assert.Equal(128f / 255f, clampGray);
        Assert.Equal(128, (int)MathF.Round(clampGray * 255f));
        Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(clamp, clamp, true));
        Assert.Equal(0.425f, BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue(aces));
        Assert.Equal(108, (int)MathF.Round(0.425f * 255f));

        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(aces, clamp, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(clamp, aces, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(clamp, clamp, tonemapPassOn: false));
    }

    private static double Display(double scene) => BethesdaViewerPreviewLightPolicyTests.Display(scene);
}
