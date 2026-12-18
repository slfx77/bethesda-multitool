// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Mathematics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     NPC-FACE-2 test (b) on a device: a reused capture target takes the display transform as each capture scene sets
///     it. A class of its own, as GpuTonemapPipelineIntegrationTests is, so the device test runs in the sequential
///     group with the other GPU tests.
/// </summary>
[Trait("Category", TestCategories.Gpu)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BethesdaViewerDisplayTransformGpuTests
{
    /// <summary>
    ///     One capture target reused for four captures takes the transform as NpcNativeCapture12.SetCaptureScene sets
    ///     it: the plain clamp, for every scene (owner ruling of December 17, 2026). The half-float scene target stores
    ///     the clear 0.6 as 0.60010, which the clamp shows as 153 (153.02), so each color channel may differ by one
    ///     unit, the tolerance GpuTonemapPipelineIntegrationTests.AssertClamp allows. Near miss: the removed GammaAces
    ///     showed it as 180. Not 0.5: under the clamp that is 127.5, on the rounding boundary itself.
    ///     The expectation is the canonical transform, so the test is skipped when a FALLOUT_VIEWER_TONEMAP, _BLOOM,
    ///     _TES4_BLOOM_PASSES or _EXPOSURE override (read by Resolve) would change it.
    /// </summary>
    [Fact]
    public void CaptureTargetTakesEachCaptureScenesDisplayTransform()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var clamp = GpuTonemapSettings.ClampDefaults;
        var shown = (int)MathF.Round((float)(Half)0.6f * 255f);
        Assert.Equal(153, shown);
        Assert.SkipWhen(GpuTonemapSettings.ApplyOverrides(clamp) != clamp,
            "A FALLOUT_VIEWER_ display override is set; the expectation is the canonical transform.");
        Assert.NotEqual("0", Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR"));
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var target = new GpuOffscreenSceneTarget12(gpu, 8, 8);
        try
        {
            for (var capture = 0; capture < 4; capture++)
            {
                SetCaptureSceneTransform(target);
                Assert.Equal(clamp, target.TonemapSettings);

                recorder.BeginFrame();
                target.Bind(recorder.CommandList, new Color4(0.6f, 0.6f, 0.6f, 1f));
                target.RecordReadback(recorder);
                recorder.EndFrame();
                recorder.WaitForGpuIdle();
                var pixels = target.ReadbackToBytes();

                Assert.Equal(8 * 8 * 4, pixels.Length);
                for (var offset = 0; offset < pixels.Length; offset += 4)
                {
                    Assert.InRange((int)pixels[offset], shown - 1, shown + 1);
                    Assert.InRange((int)pixels[offset + 1], shown - 1, shown + 1);
                    Assert.InRange((int)pixels[offset + 2], shown - 1, shown + 1);
                    Assert.Equal(255, (int)pixels[offset + 3]);
                }
            }
        }
        finally
        {
            recorder.AbortFrame();
            recorder.WaitForGpuIdle();
        }
    }

    /// <summary>
    ///     The statement NpcNativeCapture12.SetCaptureScene runs after installing each scene. That class is Windows GUI
    ///     code the net10.0 test project does not compile, so the statement is repeated here;
    ///     BethesdaViewerDisplayTransformSourceContractTests pins this helper and SetCaptureScene to the same text.
    /// </summary>
    /// <param name="target">The reused capture target.</param>
    private static void SetCaptureSceneTransform(GpuOffscreenSceneTarget12 target)
    {
        target.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve();
    }
}
