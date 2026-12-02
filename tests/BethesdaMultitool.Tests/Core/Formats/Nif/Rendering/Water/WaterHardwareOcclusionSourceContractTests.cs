using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Source contracts for water's hardware occlusion: the depth-sample PSOs keep the reversed-Z
///     GreaterEqual depth test against the host's READ-ONLY DSV while the scene depth is
///     simultaneously the shader's SRV, and the WATER_HARDWARE_OCCLUSION shader variants drop the
///     pixel-rate occlusion clip (whose binary keep/kill aliased water edges at MSAA'd mesh
///     silhouettes). Regression here re-introduces bright fringes around meshes in front of water.
///     <para>
///         Dropping that clip left one half of the bug: the shader still resolved MSAA depth to the
///         nearest sample across the whole pixel, so a silhouette pixel shaded from the OCCLUDER's
///         depth. The clip and the shading lanes now read different resolves, and these assertions
///         pin which is which — see <c>LoadSceneDepth</c> in <c>water_common.hlsli</c>.
///     </para>
/// </summary>
public sealed class WaterHardwareOcclusionSourceContractTests
{
    [Fact]
    public void EveryWaterShaderGuardsItsOcclusionClipBehindTheHardwareOcclusionMacro()
    {
        // Exactly one occlusion clip per per-game water file (the shared depth block in the four
        // variant mains), each compiled out of the hardware-occlusion variants. It tests the
        // UNFILTERED nearest depth sample — the occluder — which is precisely what LoadSceneDepth's
        // shading resolve now excludes: "is anything in front of me?" and "what am I over?" are
        // different questions, and answering the second with the first is what fringed every mesh
        // standing in water.
        foreach (var file in (string[])
                 [
                     "water_fnv.frag.hlsl",
                     "water_oblivion.frag.hlsl",
                     "water_fo4.frag.hlsl",
                     "water_morrowind.frag.hlsl",
                     "water_starfield.frag.hlsl"
                 ])
        {
            var shader = SourceContract.ReadShaderSource(file);
            const string clip =
                "clip(LinearizeDepth(occluderNdc, near, far) - waterDist + asfloat(uDepthParams.w));";
            Assert.Equal(1, CountOccurrences(shader, clip));
            // The shading column must NOT be the clip's input any more.
            Assert.Equal(0, CountOccurrences(shader, "clip(column + asfloat(uDepthParams.w));"));
            Assert.Equal(1, CountOccurrences(shader, "#if !WATER_HARDWARE_OCCLUSION"));
            SourceContract.AssertOrder(shader, "#if !WATER_HARDWARE_OCCLUSION", clip, "#endif");
        }

        // The WATER001 program takes its occluder gap as a parameter (FnvWater003LocalFallback
        // receives depthT/corrD already resolved, so the gap is purely occlusion + validity there).
        var water001 = SourceContract.ReadShaderSource("water_fnv001.frag.hlsl");
        Assert.Equal(1, CountOccurrences(water001, "clip(occluderGap + asfloat(uDepthParams.w));"));
        Assert.Equal(1, CountOccurrences(water001, "#if !WATER_HARDWARE_OCCLUSION"));
        Assert.Contains(
            "float occluderGap = LinearizeDepth(occluderNdc, near, far) - waterDistance;",
            water001,
            StringComparison.Ordinal);

        // The non-finite fail-closed guard is NOT occlusion and must stay unconditional.
        var fallback = SourceContract.Extract(
            water001, "float4 FnvWater003LocalFallback(", "float noiseFade =");
        SourceContract.AssertOrder(
            fallback,
            "clip(-1.0);",
            "#if !WATER_HARDWARE_OCCLUSION",
            "clip(occluderGap + asfloat(uDepthParams.w));",
            "#endif");
    }

    /// <summary>Preserves reversed-Z hardware occlusion and each depth-sample shader permutation.</summary>
    [Fact]
    public void DepthSamplePsosKeepTheHardwareDepthStateAndUseHardwareOcclusionShaders()
    {
        var renderer = ReadFactory();

        // The old depth-disabled template must not come back: every water PSO shares the
        // reversed-Z GreaterEqual / write-mask-zero state and the D32 DSV format.
        Assert.DoesNotContain("DepthEnable = false", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("psoDesc.DepthStencilFormat = Format.Unknown;", renderer,
            StringComparison.Ordinal);

        // Every depth-sample pixel shader is a WATER_HARDWARE_OCCLUSION compile: the shared four,
        // FO76's distinct dual-source optics path, FNV WATER001, and the modern (FO4
        // architectural) clone of the depth-sample template.
        Assert.Equal(9, CountOccurrences(renderer,
            "new ShaderMacro(\"WATER_HARDWARE_OCCLUSION\", \"1\")"));
        SourceContract.AssertOrder(
            renderer,
            "var psDepthSampleBytecode = CompileEmbeddedShader(",
            "psoDesc.PixelShader = psDepthSampleBytecode;",
            "var depthSampleTemplate = CopyDescription(psoDesc);",
            "var depthSample = pipelineResources.CreateGraphics(10, psoDesc);",
            "psoDesc.PixelShader = psFnvWater001Bytecode;",
            "var fnvWater001DepthSample = pipelineResources.CreateGraphics(11, psoDesc);");
        Assert.Contains("pixelDepthDescription.PixelShader = modernPixelDepthSampleBytecode;",
            renderer, StringComparison.Ordinal);
    }

    [Fact]
    public void HostsBindTheReadOnlyDsvWhileWaterSamplesDepth()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        // R1 C1: the live water gate reads LiveFrameInputs.
        var liveBranch = SourceContract.Extract(frame, "if (waterUsesDepth)", "visibleWater = inputs.ShowWater");
        Assert.Contains("cmd.OMSetRenderTargets(sceneRtv, surface.ReadOnlyDepthStencilView);",
            liveBranch, StringComparison.Ordinal);

        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        var captureBranch = SourceContract.Extract(capture, "if (captureWaterUsesDepth)",
            "_water!.Render(viewProj, cylinder, captureRenderOrigin)");
        Assert.Contains("target.BindColorReadOnlyDepth(cmd);", captureBranch,
            StringComparison.Ordinal);

        // The 2D map's top-down overlay (sweep item R2): its collaborator binds the read-only DSV, then moves the
        // depth to the sampled state, and the pass hands the depth over before the water draw.
        var topDownDepth = SourceContract.ReadAppSource("TopDownWaterDepth.cs");
        var waterPass = SourceContract.Extract(topDownDepth,
            "public bool TryBeginWaterPass(", "public void EndWaterPass(");
        SourceContract.AssertOrder(waterPass,
            "target.BindColorReadOnlyDepth(cmd);",
            "cmd.ResourceBarrierTransition(target.DepthResource, ResourceStates.DepthWrite, SampledDepthState);");
        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");
        SourceContract.AssertOrder(topDown,
            "_topDownWaterDepth.TryBeginWaterPass(cmd, target)",
            "_water.SetOrthographicSceneDepth(waterDepthIndex,",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);",
            "_topDownWaterDepth.EndWaterPass(cmd, target);");
    }

    /// <summary>Reads the portable production factory that constructs every water pipeline variant.</summary>
    private static string ReadFactory()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "WaterPipelineFactory12.cs");
    }

    private static int CountOccurrences(string source, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = source.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}