// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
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
    ///     The backdrop is admitted only under the default GammaAces settings, the ones every model capture target
    ///     starts with; a tonemap mode, exposure or bloom override declines it, since the gray would then not show as
    ///     128. Near miss: admitting any LegacyClamp or GammaAces mode would print "shown as 128 of 255" under
    ///     FALLOUT_VIEWER_TONEMAP=off or FALLOUT_VIEWER_EXPOSURE. With no tonemap pass (FALLOUT_VIEWER_HDR=0, the
    ///     settings unchanged) it is declined too: the clear then shows as 108. Near miss: a predicate that looks at
    ///     the settings alone admits that last row.
    /// </summary>
    [Fact]
    public void BackdropIsAdmittedOnlyUnderTheDefaultTransform()
    {
        var defaults = GpuTonemapSettings.GammaAcesDefaults;
        Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { Mode = GpuTonemapMode.LegacyClamp }, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults with { Exposure = 2f }, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { BloomEnabled = !defaults.BloomEnabled }, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, tonemapPassOn: false));
    }

    private static double Display(double scene) => BethesdaViewerPreviewLightPolicyTests.Display(scene);
}
