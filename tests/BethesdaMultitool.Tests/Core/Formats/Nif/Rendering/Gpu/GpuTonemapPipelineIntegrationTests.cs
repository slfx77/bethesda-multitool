using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Mathematics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Exercises the actual HDR pipeline family, target reuse and abandoned history on a native device.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTonemapPipelineIntegrationTests(ITestOutputHelper output)
{
    /// <summary>Compares every submitted frame with a control that never records the intervening abandoned frames.</summary>
    /// <param name="width">Target width, including odd reduction dimensions.</param>
    /// <param name="height">Target height, including odd reduction dimensions.</param>
    [Theory]
    [InlineData(17, 13)]
    [InlineData(64, 32)]
    public void DisplayFamiliesPreservePixelsAndHistoryAcrossAbandonedFrames(int width, int height)
    {
        GpuTestGuard.SkipUnlessEnabled();
        Assert.NotEqual("0", Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR"));
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var control = new GpuOffscreenSceneTarget12(gpu, width, height);
        using var subject = new GpuOffscreenSceneTarget12(gpu, width, height);
        var presets = CreatePresets();
        var frame = 0;
        try
        {
            foreach (var preset in presets)
            {
                // Twelve frames wrap the SRV ring and exercise both history ping-pong directions.
                for (var index = 0; index < 12; index++)
                {
                    var settings = preset with
                    {
                        AdaptFactor = 0.25f,
                        AdaptFactorFast = 0.5f,
                        HistoryKey = index < 6 ? 10UL : 11UL
                    };
                    var color = index % 2 == 0
                        ? new Color4(0.125f, 0.5f, 2f, 1f)
                        : new Color4(0.75f, 0.0625f, 0.25f, 1f);
                    var expected = Capture(recorder, control, settings, color);
                    var priorReset = subject.TonemapHistoryReset;
                    var priorReason = subject.TonemapHistoryResetReason;

                    subject.TonemapSettings = presets[(frame + 3) % presets.Length] with { HistoryKey = 99 };
                    recorder.BeginFrame();
                    subject.Bind(recorder.CommandList, new Color4(4f, 3f, 2f, 1f));
                    subject.RecordReadback(recorder);
                    Assert.True(recorder.AbortFrame());
                    Assert.Equal(priorReset, subject.TonemapHistoryReset);
                    Assert.Equal(priorReason, subject.TonemapHistoryResetReason);

                    var actual = Capture(recorder, subject, settings, color);
                    Assert.Equal(expected, actual);
                    Assert.Equal(control.TonemapHistoryReset, subject.TonemapHistoryReset);
                    Assert.Equal(control.TonemapHistoryResetReason, subject.TonemapHistoryResetReason);
                    Assert.Equal(width * height * 4, actual.Length);
                    Assert.Contains(actual, value => value != 0);
                    if (settings.Mode == GpuTonemapMode.LegacyClamp)
                    {
                        AssertClamp(actual, color);
                    }
                    output.WriteLine($"HDR {width}x{height} frame={frame} mode={settings.Mode} " +
                                     $"topology={settings.ClassicBloomTopology} samples={subject.SampleCount} " +
                                     $"sha256={Convert.ToHexString(SHA256.HashData(actual))}");
                    frame++;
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
    ///     FO4-NIGHT on a native device: the first frame has no history, so ADAPT snaps to the decoded luma of the
    ///     uniform clear (C7); the second steps prev + (cur - prev) x 0.25 (C16). Each pixel is within 1 of
    ///     <see cref="Fallout4ImageSpaceReference" />'s encoded output. The exposure bounds are opened (0 to 100) so the
    ///     output depends on the adapted luminance. Near miss: the plain clamp on the same clear differs by more than 2
    ///     on at least one channel.
    /// </summary>
    /// <param name="width">Target width, including odd reduction dimensions.</param>
    /// <param name="height">Target height, including odd reduction dimensions.</param>
    [Theory]
    [InlineData(17, 13)]
    [InlineData(64, 32)]
    public void Fallout4Frame_MatchesTheCpuReference(int width, int height)
    {
        GpuTestGuard.SkipUnlessEnabled();
        Assert.NotEqual("0", Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR"));
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var target = new GpuOffscreenSceneTarget12(gpu, width, height);
        var settings = GpuTonemapSettings.Fallout4EngineDefaults with
        {
            AutoExposureMin = 0f,
            AutoExposureMax = 100f,
            AdaptFactor = 0.25f,
            HistoryKey = 21UL
        };
        var first = new Color4(0.125f, 0.5f, 2f, 1f);
        var second = new Color4(0.75f, 0.0625f, 0.25f, 1f);
        try
        {
            var snapped = UniformLuminance(first);
            var firstPixels = Capture(recorder, target, settings, first);
            AssertUniform(firstPixels, ExpectedBgr(first, snapped, settings), 1);

            var stepped = Fallout4ImageSpaceReference.StepAdaptedLuminance(snapped, UniformLuminance(second), 0.25f);
            var secondExpected = ExpectedBgr(second, stepped, settings);
            var secondPixels = Capture(recorder, target, settings, second);
            AssertUniform(secondPixels, secondExpected, 1);
            output.WriteLine($"FO4 {width}x{height} snapped={snapped:R} stepped={stepped:R} " +
                             $"expected={string.Join(",", secondExpected)}");

            var clamp = Capture(recorder, target, GpuTonemapSettings.ClampDefaults with { HistoryKey = 22UL },
                second);
            var largest = 0;
            for (var index = 0; index < clamp.Length; index++)
            {
                if (index % 4 == 3) continue;
                largest = Math.Max(largest, Math.Abs(clamp[index] - secondExpected[index % 4]));
            }

            Assert.True(largest > 2, $"The plain clamp must not match the Fallout 4 stage (largest difference {largest}).");
        }
        finally
        {
            recorder.AbortFrame();
            recorder.WaitForGpuIdle();
        }
    }

    /// <summary>The decoded luma of a uniform gamma clear, as the first reduction level computes it.</summary>
    private static float UniformLuminance(Color4 color)
    {
        var texels = new Vector3[16];
        Array.Fill(texels, new Vector3(color.R, color.G, color.B));
        return Fallout4ImageSpaceReference.ReduceLuminance16(texels);
    }

    /// <summary>The composite's expected BGR bytes for a uniform clear at the given adapted luminance.</summary>
    private static int[] ExpectedBgr(Color4 color, float adapted, GpuTonemapSettings settings)
    {
        var linear = new Vector3(MathF.Pow(color.R, 2.2f), MathF.Pow(color.G, 2.2f), MathF.Pow(color.B, 2.2f))
                     * settings.Exposure;
        var encoded = Fallout4ImageSpaceReference.EncodeForDisplay(
            Fallout4ImageSpaceReference.ApplyTonemapCinematic(linear, adapted, settings));
        return
        [
            (int)MathF.Round(encoded.Z * 255f),
            (int)MathF.Round(encoded.Y * 255f),
            (int)MathF.Round(encoded.X * 255f)
        ];
    }

    /// <summary>Checks every texel's BGR bytes against one expected triple within the given tolerance.</summary>
    private static void AssertUniform(byte[] pixels, int[] expectedBgr, int tolerance)
    {
        for (var index = 0; index < pixels.Length; index++)
        {
            if (index % 4 == 3) continue;
            var expected = expectedBgr[index % 4];
            Assert.InRange((int)pixels[index], expected - tolerance, expected + tolerance);
        }
    }

    /// <summary>Returns the existing display presets, including both classic bloom topologies and modern reduction paths.</summary>
    /// <returns>Presets in a fixed order that alternates the retained reduction target families.</returns>
    private static GpuTonemapSettings[] CreatePresets() =>
    [
        GpuTonemapSettings.ClampDefaults,
        GpuTonemapSettings.EngineExteriorDefaults,
        GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with { Mode = GpuTonemapMode.EngineSkyrim },
        GpuTonemapSettings.EngineTes4Defaults,
        // Where GammaAces stood until the owner ruling of December 17, 2026: a second preset that reduces nothing
        // (a bloom flag on the clamp schedules no classic work).
        GpuTonemapSettings.ClampDefaults with { BloomEnabled = true },
        GpuTonemapSettings.EngineInteriorDefaults with { Mode = GpuTonemapMode.ClassicSdrBloom },
        GpuTonemapSettings.EngineExteriorDefaults with { Mode = GpuTonemapMode.CinematicFo3Fnv },
        GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4),
        GpuTonemapSettings.Fallout4EngineDefaults
    ];

    /// <summary>Records, submits and drains one frame before reading the tightly packed display pixels.</summary>
    /// <param name="recorder">Caller-owned recorder on the device's creating thread.</param>
    /// <param name="target">Retained target whose history and descriptors survive between frames.</param>
    /// <param name="settings">Display operator and explicit per-frame adaptation inputs.</param>
    /// <param name="color">Linear HDR clear color used as deterministic scene input.</param>
    /// <returns>The completed frame's BGRA pixels.</returns>
    private static byte[] Capture(GpuCommandRecorder12 recorder, GpuOffscreenSceneTarget12 target,
        GpuTonemapSettings settings, Color4 color)
    {
        target.TonemapSettings = settings;
        recorder.BeginFrame();
        target.Bind(recorder.CommandList, color);
        target.RecordReadback(recorder);
        recorder.EndFrame();
        recorder.WaitForGpuIdle();
        return target.ReadbackToBytes();
    }

    /// <summary>Checks every legacy output texel against linear clamp-to-UNORM, allowing one quantization unit.</summary>
    /// <param name="pixels">Tightly packed BGRA readback.</param>
    /// <param name="color">Original linear HDR color.</param>
    private static void AssertClamp(byte[] pixels, Color4 color)
    {
        ReadOnlySpan<float> expected = [color.B, color.G, color.R, 1f];
        for (var index = 0; index < pixels.Length; index++)
        {
            var quantized = (int)MathF.Round(Math.Clamp(expected[index % 4], 0f, 1f) * 255f);
            Assert.InRange((int)pixels[index], Math.Max(0, quantized - 1), Math.Min(255, quantized + 1));
        }
    }
}
