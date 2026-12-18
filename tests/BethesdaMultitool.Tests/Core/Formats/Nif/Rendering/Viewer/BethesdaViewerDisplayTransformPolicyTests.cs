// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     NPC-FACE-2 test (a): the canonical display transform. Owner ruling of December 17, 2026: nothing uses GammaAces;
///     every standalone scene, of every game and purpose, ends with the plain clamp (Fallout 3 and New Vegas actors did
///     from December 8, Skyrim's from December 16, 2026).
///     Canonical reads no environment variable, so these cases need no collection; the cases that set
///     FALLOUT_VIEWER_TONEMAP are BethesdaViewerDisplayTransformOverrideTests.
/// </summary>
public sealed class BethesdaViewerDisplayTransformPolicyTests
{
    /// <summary>
    ///     The canonical transform is exactly <see cref="GpuTonemapSettings.ClampDefaults" />: the plain clamp at
    ///     exposure 1 with a neutral grade and no bloom (the form of GpuTonemapSettings.ForGame's Morrowind arm). Near
    ///     miss: a clamp built on another preset (the FO3/NV engine exterior defaults with the clamp mode) changes
    ///     exposure and grade fields.
    /// </summary>
    [Fact]
    public void EverySceneEndsWithThePlainClamp()
    {
        var canonical = BethesdaViewerDisplayTransformPolicy.Canonical;

        Assert.Equal(GpuTonemapMode.LegacyClamp, canonical.Mode);
        Assert.Equal(GpuTonemapSettings.ClampDefaults, canonical);
        Assert.Equal(1f, canonical.Exposure);
        Assert.Equal(0f, canonical.TintAmount);
        Assert.False(canonical.BloomEnabled);
        Assert.NotEqual(GpuTonemapSettings.EngineExteriorDefaults with { Mode = GpuTonemapMode.LegacyClamp },
            canonical);
    }

    /// <summary>
    ///     GammaAces is no mode any more, so nothing can pick it: no member is named so and the number 1 it had names
    ///     none. Near miss: the member kept but unused, which an override or a preset could still choose.
    /// </summary>
    [Fact]
    public void GammaAcesIsNoMode()
    {
        Assert.DoesNotContain("GammaAces", Enum.GetNames<GpuTonemapMode>());
        Assert.False(Enum.IsDefined((GpuTonemapMode)1));
        Assert.True(Enum.IsDefined(GpuTonemapMode.LegacyClamp));
    }
}
