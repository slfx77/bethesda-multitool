using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     FO4-MATERIALS: HLSL cannot run headless in the default suite, so these pins state where the read Fallout 4 light
///     pass sits. Fallout4LightingWarpTests (RUN_GPU_TESTS=1) runs fo4_lighting.hlsli itself against the verifier's
///     model, and RenderingShaderCompilationTests (RUN_SHADER_COMPILE_TESTS=1) compiles every reference.frag.hlsl variant
///     with the include.
/// </summary>
public sealed class Fallout4LightingShaderSourceContractTests
{
    /// <summary>
    ///     The uber shader routes a bit-23 draw through the include: the engine's BC5 decode with no bump scale and no
    ///     bitangent flip (C25), the read light for the sun (C27) and the composite's environment (C28). Near miss: the
    ///     FNV sun-specular and the fo76utils environment blocks would also run for it.
    /// </summary>
    [Fact]
    public void UberShaderDrawsTheReadLightPassUnderBit23()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("#include \"fo4_lighting.hlsli\"", reference, StringComparison.Ordinal);
        Assert.Contains("(MaterialTextureFlags(packedState) & 8388608u) != 0u", reference, StringComparison.Ordinal);
        var uber = SourceContract.Extract(reference, "float4 main(PSInput input) : SV_Target",
            "ReferenceCaptureOutput main(PSInput input)");

        SourceContract.AssertOrder(uber,
            "bool fallout4Lighting = IsFallout4Lighting(input.vTextureState.z);",
            "if (flipTangentBasis && !fallout4Lighting)",
            "mapN = Fo4DecodeNormal(fallout4Rg, !flipTangentBasis);",
            "if (!originalSkyrimSkin && !modelSpaceNormal && !fallout4Lighting)",
            "if (flipTangentBasis && !fallout4Lighting)",
            "fallout4SmoothSpec = SampleMaterialTexture(",
            "bool fallout4Lit = fallout4Lighting && !fullBright && uSunColorLighting.w >= 0.5;",
            "normal, input.vWorldPos, input.Position.xy, fallout4Lit ? 0.0 : sunShadow,",
            "Fo4DirectionalLight(normal, uSunDirIntensity.xyz, fallout4View, uSunColorLighting.rgb * sunShadow,",
            "lit = fallout4Albedo * (shade + fallout4Acc) + fallout4Spec;",
            "if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 && input.vSpecular.w > 0.0",
            "if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&",
            "Fo4EnvironmentWeight(fallout4Mask, fallout4S, input.vEnvMap.y)",
            "Fo4EnvironmentLod(fallout4S, length(uCameraPosFogPower.xyz - input.vWorldPos))");
    }

    /// <summary>
    ///     R19: an actor's SkinTint surface (bits 22 and 23 together) takes its body color before the light pass. Near
    ///     miss: bit 22 alone, which marks an original Skyrim Facegen head.
    /// </summary>
    [Fact]
    public void UberShaderColorsASkinTintSurfaceBeforeTheLight()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("(MaterialTextureFlags(packedState) & 12582912u) == 12582912u", reference, StringComparison.Ordinal);
        var uber = SourceContract.Extract(reference, "float4 main(PSInput input) : SV_Target",
            "ReferenceCaptureOutput main(PSInput input)");

        SourceContract.AssertOrder(uber,
            "if (originalSkyrimSkin)",
            "else if (IsFallout4SkinTint(input.vTextureState.z))",
            "sample.rgb = Fo4SkinTint(sample.rgb, input.vEffectFalloff);",
            "float3 fallout4Albedo = sample.rgb * vertexRgb;");
    }

    /// <summary>
    ///     The opt-in modern specialization never draws a Fallout 4 lighting surface (its policy fails closed on bit 23:
    ///     design review FM-13), so it carries no Fallout 4 light.
    /// </summary>
    [Fact]
    public void ModernSpecializationCarriesNoFallout4Light()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var modern = SourceContract.Extract(reference, "float4 main(ModernStandardPSInput input) : SV_Target",
            "#elif REFERENCE_STARFIELD_DIFFUSE_LIT");

        Assert.DoesNotContain("Fo4", modern, StringComparison.Ordinal);
        Assert.DoesNotContain("fallout4", modern, StringComparison.Ordinal);
    }

    /// <summary>The include keeps the disassembler's printed literals (C25, C27, C28).</summary>
    [Fact]
    public void IncludeKeepsThePrintedLiterals()
    {
        var include = SourceContract.ReadShaderSource("fo4_lighting.hlsli");

        foreach (var literal in new[]
                 {
                     "sigma2 / (sigma2 + 0.57)", "0.45 * (sigma2 / (sigma2 + 0.09))", "0.159155", "3.141593",
                     "min(G * F * D * 0.25, 15.0)", "(1.0 - f5) * 0.2 + f5", "exp2(s * 10.0 + 1.0)", "0.01)",
                     "viewDepth * 0.001953", "6.0 * (1.0 - saturate(s))", "frontFace ? z : -z",
                     "sqrt(saturate(saturate(s) - 0.3))"
                 })
        {
            Assert.Contains(literal, include, StringComparison.Ordinal);
        }
    }
}
