// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     MODEL-PREVIEWS (design 3.1, 6.1 tests 6 to 8): a model that adds to or multiplies what lies behind it is drawn
///     over one stated gray. Every standalone scene ends with the plain clamp (owner ruling of December 17, 2026); the
///     display values come from its twin in <see cref="BethesdaViewerPreviewLightPolicyTests" />, written from the
///     shader as read.
/// </summary>
public sealed class StatedBackdropTests
{
    /// <summary>
    ///     The backdrop's scene value 128 / 255 shows as 128 of 255. Near miss: the preview's own clear 0.025 shows
    ///     6.375, so every multiplying model would be a nearly black square.
    /// </summary>
    [Fact]
    public void StatedBackdropDisplaysAsMidGray()
    {
        Assert.Equal(128f / 255f, BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue);
        Assert.Equal(128.0, Display(BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue), 3);
        Assert.Equal(6.375, Display(0.025), 3);
    }

    /// <summary>
    ///     A 0.25 texel multiplied into the gray (ZERO/SRC_COLOR) shows 32; added to it (ONE/ONE) it shows 191.75.
    ///     Near miss: a black backdrop gives multiply 0 for every texel, so a multiplying model shows no texture.
    /// </summary>
    [Fact]
    public void MultiplyAndAddOverTheBackdropMoveBothWays()
    {
        const double texel = 0.25;
        var gray = (double)BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue;
        Assert.Equal(32.0, Display(gray * texel), 3);
        Assert.Equal(191.75, Display(gray + texel), 3);
        Assert.Equal(0.0, Display(0.0 * texel));
    }

    /// <summary>
    ///     The persistence marker spells the backdrop's gray as the clamp shows it. Near miss: the gray changed without
    ///     the marker would serve tiles drawn over the old backdrop, as v1 (the scene gray 0.425 under GammaAces) would.
    /// </summary>
    [Fact]
    public void MarkerSpellsTheBackdrop()
    {
        Assert.Equal("stated-backdrop/v2;display-gray128;opaque",
            AssetModelThumbnailPersistence.StatedBackdropTileRule);
        var spelled = ((int)MathF.Round(BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue * 255f))
            .ToString(CultureInfo.InvariantCulture);
        Assert.Contains("display-gray" + spelled + ";", AssetModelThumbnailPersistence.StatedBackdropTileRule,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A model's backdrop is admitted only under the canonical settings, the ones a capture target is set to; another
    ///     mode, an exposure or a bloom override declines it, since the gray would then not show as 128. Near miss:
    ///     admitting by the mode alone would print "shown as 128 of 255" under FALLOUT_VIEWER_EXPOSURE. With no tonemap
    ///     pass (FALLOUT_VIEWER_HDR=0, the settings unchanged) it is declined too. Near miss: a predicate that looks at
    ///     the settings alone admits that last row.
    /// </summary>
    [Fact]
    public void BackdropIsAdmittedOnlyUnderTheDefaultTransform()
    {
        var defaults = BethesdaViewerDisplayTransformPolicy.Canonical;
        Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { Mode = GpuTonemapMode.EngineFo3Fnv }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { Exposure = 2f }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(
            defaults with { BloomEnabled = !defaults.BloomEnabled }, defaults, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(defaults, defaults, tonemapPassOn: false));
    }

    /// <summary>
    ///     NPC-FACE-2 test (e): the gray's scene value is 128 / 255, which the canonical plain clamp shows as 128.
    ///     Settings that differ from the canonical decline in both directions (catches a test of the mode against a
    ///     fixed value instead of the canonical). Near miss: the former GammaAces gray 0.425 under the clamp would show
    ///     as round(0.425 x 255) = 108.
    /// </summary>
    [Fact]
    public void TheBackdropFollowsTheCanonicalTransform()
    {
        var clamp = BethesdaViewerDisplayTransformPolicy.Canonical;
        var engine = clamp with { Mode = GpuTonemapMode.EngineFo3Fnv };
        Assert.Equal(GpuTonemapMode.LegacyClamp, clamp.Mode);

        var gray = BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue;
        Assert.Equal(128, (int)MathF.Round(gray * 255f));
        Assert.NotEqual(0.425f, gray);
        Assert.Equal(108, (int)MathF.Round(0.425f * 255f));

        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(engine, clamp, true));
        Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(clamp, engine, true));
    }

    private static double Display(double scene) => BethesdaViewerPreviewLightPolicyTests.Display(scene);
}
