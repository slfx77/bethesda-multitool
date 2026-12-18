// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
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

    private static readonly Vector4 NavyBytes = new(26f / 255f, 26f / 255f, 46f / 255f, 1f);

    /// <summary>
    ///     With "engine", the canonical transform is still ClampDefaults (catches a Canonical that applies the
    ///     overrides), and the navy stays (26, 26, 46) / 255: the backdrop is unchanged under an override. The resolved
    ///     transform is the engine operator (catches a Resolve that skips the overrides), which differs from the
    ///     canonical, so the stated backdrop declines.
    /// </summary>
    [Fact]
    public void EngineKeepsTheBackdropAndDeclinesTheStatedBackdrop()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "engine");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical;
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve();

            Assert.Equal(GpuTonemapSettings.ClampDefaults, canonical);
            Assert.Equal(NavyBytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
                BethesdaViewerScenePurpose.NpcAppearance, ViewerBackdrop.Navy));
            Assert.Equal(GpuTonemapMode.EngineFo3Fnv, resolved.Mode);
            Assert.False(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }

    /// <summary>
    ///     "aces" names no operator since GammaAces was removed (owner ruling of December 17, 2026): the parse reads
    ///     nothing, the resolved transform is the canonical clamp and the stated backdrop is admitted. Near miss: a
    ///     parse that still maps "aces" to a mode would change the resolved transform.
    /// </summary>
    [Fact]
    public void AcesIsNoLongerAnOverride()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "aces");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical;
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve();

            Assert.Null(GpuTonemapSettings.ParseTonemapModeOverride("aces"));
            Assert.Equal(canonical, resolved);
            Assert.Equal(GpuTonemapMode.LegacyClamp, resolved.Mode);
            Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }

    /// <summary>
    ///     With "off", the resolved transform is the canonical clamp: nothing changed, so the stated backdrop is
    ///     admitted. Resolve is computed on each call: the same process first resolves under "engine" and then under
    ///     "off" (catches a value cached at the first call).
    /// </summary>
    [Fact]
    public void OffChangesNothing()
    {
        var previous = Environment.GetEnvironmentVariable(TonemapVariable);
        try
        {
            Environment.SetEnvironmentVariable(TonemapVariable, "engine");
            Assert.Equal(GpuTonemapMode.EngineFo3Fnv, BethesdaViewerDisplayTransformPolicy.Resolve().Mode);

            Environment.SetEnvironmentVariable(TonemapVariable, "off");
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical;
            var resolved = BethesdaViewerDisplayTransformPolicy.Resolve();

            Assert.Equal(canonical, resolved);
            Assert.True(BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(resolved, canonical, true));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TonemapVariable, previous);
        }
    }
}
