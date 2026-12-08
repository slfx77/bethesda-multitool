// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Mathematics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     NPC-FACE-2 test (b) on a device: a reused capture target takes each actor scene's display transform. A class of
///     its own, as GpuTonemapPipelineIntegrationTests is, so the device test runs in the sequential group with the
///     other GPU tests.
/// </summary>
[Trait("Category", TestCategories.Gpu)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BethesdaViewerDisplayTransformGpuTests
{
    /// <summary>
    ///     One capture target reused for a Fallout 3, an Oblivion, a New Vegas and a Skyrim actor takes each scene's
    ///     transform as NpcNativeCapture12.SetCaptureScene sets it. The Fallout 3 and New Vegas captures end with the
    ///     plain clamp, the Oblivion and Skyrim captures with GammaAcesDefaults; the Oblivion capture after the
    ///     Fallout 3 one is GammaAces again (catches setting it once). The half-float scene target stores the clear 0.6
    ///     as 0.60010, which reads 153 under the clamp (153.02) and 180 under GammaAces (pow(ACES(0.6001^2.2), 1/2.2)
    ///     = 0.70765, 180.45, only 0.05 from the rounding boundary), so each color channel may differ by one unit, the
    ///     tolerance GpuTonemapPipelineIntegrationTests.AssertClamp allows; 153 and 180 stay far apart. Not 0.5: under
    ///     the clamp that is 127.5, on the boundary itself.
    ///     The expectations are the canonical transforms, so the test is skipped when a FALLOUT_VIEWER_TONEMAP, _BLOOM,
    ///     _TES4_BLOOM_PASSES or _EXPOSURE override (read by Resolve) would change either of them.
    /// </summary>
    [Fact]
    public void CaptureTargetTakesEachActorScenesDisplayTransform()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var clamp = GpuTonemapSettings.GammaAcesDefaults with { Mode = GpuTonemapMode.LegacyClamp };
        (BethesdaGame Game, GpuTonemapSettings Settings, int Shown)[] captures =
        [
            (BethesdaGame.Fallout3, clamp, 153),
            (BethesdaGame.Oblivion, GpuTonemapSettings.GammaAcesDefaults, 180),
            (BethesdaGame.FalloutNewVegas, clamp, 153),
            (BethesdaGame.Skyrim, GpuTonemapSettings.GammaAcesDefaults, 180)
        ];
        Assert.SkipWhen(
            captures.Any(capture => GpuTonemapSettings.ApplyOverrides(capture.Settings) != capture.Settings),
            "A FALLOUT_VIEWER_ display override is set; the expectations are the canonical transforms.");
        Assert.NotEqual("0", Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR"));
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var target = new GpuOffscreenSceneTarget12(gpu, 8, 8);
        try
        {
            foreach (var (game, settings, shown) in captures)
            {
                var scene = new BethesdaViewerScene("display-transform", BethesdaViewerScenePurpose.NpcAppearance,
                    game: game);
                SetCaptureSceneTransform(target, scene);
                Assert.Equal(settings, target.TonemapSettings);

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
    /// <param name="scene">The scene being installed.</param>
    private static void SetCaptureSceneTransform(GpuOffscreenSceneTarget12 target, BethesdaViewerScene scene)
    {
        target.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve(scene.Game, scene.Purpose);
    }
}
