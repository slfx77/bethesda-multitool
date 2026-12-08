// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     NPC-FACE-2 test (q): the display transform under a FALLOUT_VIEWER_TONEMAP override, which production reads in
///     GpuTonemapSettings.ApplyOverrides. These are the only cases of the package that set the variable. In
///     <see cref="ProcessEnvironmentGroup" />, whose DisableParallelization keeps them apart from every reader in the
///     parallel collections; each case saves the variable and restores it in a finally, as GpuTonemapSettingsTests do.
/// </summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class BethesdaViewerDisplayTransformOverrideTests
{
    private const string TonemapVariable = "FALLOUT_VIEWER_TONEMAP";

    private static readonly Vector4 GammaAcesNavy = new(0.14683776f, 0.14683776f, 0.21248831f, 1f);

    /// <summary>
    ///     With "off", an Oblivion actor's canonical transform is still GammaAcesDefaults (catches a Canonical that
    ///     applies the overrides), so its navy stays 0.14683776, 0.14683776, 0.21248831: another game's backdrop is
    ///     unchanged under an override. Its resolved transform is the clamp (catches a Resolve that skips the
    ///     overrides), which differs from the canonical, so the stated backdrop declines.
    /// </summary>
    [Fact]
    public void OffKeepsAnotherGamesBackdropAndDeclinesItsStatedBackdrop()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "off");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Oblivion,
                BethesdaViewerScenePurpose.NpcAppearance);
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve(BethesdaGame.Oblivion,
                BethesdaViewerScenePurpose.NpcAppearance);

            Assert.Equal(GpuTonemapSettings.GammaAcesDefaults, canonical);
            Assert.Equal(GammaAcesNavy, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
                BethesdaViewerScenePurpose.NpcAppearance, ViewerBackdrop.Navy, canonical));
            Assert.Equal(GpuTonemapMode.LegacyClamp, resolved.Mode);
            Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }

    /// <summary>
    ///     With "aces", a Fallout 3 actor resolves to GammaAces while its canonical stays the clamp, so the stated
    ///     backdrop declines (its gray of 128 / 255 would not show as 128).
    /// </summary>
    [Fact]
    public void AcesOnAFalloutActorDeclinesTheStatedBackdrop()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "aces");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Fallout3,
                BethesdaViewerScenePurpose.NpcAppearance);
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve(BethesdaGame.Fallout3,
                BethesdaViewerScenePurpose.NpcAppearance);

            Assert.Equal(GpuTonemapMode.LegacyClamp, canonical.Mode);
            Assert.Equal(GpuTonemapMode.GammaAces, resolved.Mode);
            Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }

    /// <summary>
    ///     With "off", a Fallout 3 actor resolves to its own canonical clamp: nothing changed, so the stated backdrop
    ///     is admitted. Resolve is computed on each call: the same process first resolves the Fallout 3 actor under
    ///     "aces" and then under "off" (catches a value cached at the first call).
    /// </summary>
    [Fact]
    public void OffOnAFalloutActorChangesNothing()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "aces");
            Assert.Equal(GpuTonemapMode.GammaAces, BethesdaViewerDisplayTransformPolicy.Resolve(BethesdaGame.Fallout3,
                BethesdaViewerScenePurpose.NpcAppearance).Mode);

            Environment.SetEnvironmentVariable(TonemapVariable, "off");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Fallout3,
                BethesdaViewerScenePurpose.NpcAppearance);
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve(BethesdaGame.Fallout3,
                BethesdaViewerScenePurpose.NpcAppearance);

            Assert.Equal(canonical, resolved);
            Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }
}
