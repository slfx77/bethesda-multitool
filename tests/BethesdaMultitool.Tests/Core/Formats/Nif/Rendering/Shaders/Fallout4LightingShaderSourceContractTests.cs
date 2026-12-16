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
        Assert.Contains("#include \"fo76_lighting.hlsli\"", reference, StringComparison.Ordinal);
        Assert.Contains("#include \"fo4_lighting.hlsli\"", SourceContract.ReadShaderSource("fo76_lighting.hlsli"),
            StringComparison.Ordinal);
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
            "bool skyrimHighlight = originalSkyrimSkin || input.vSpecular.w < -3.0;",
            "if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&",
            "(input.vSpecular.w > 0.0 || skyrimHighlight) && input.vRenderState.w <= 0.5 && specMask > 0.0)",
            "if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&",
            "Fo4EnvironmentWeight(fallout4Mask, fallout4S, input.vEnvMap.y)",
            "Fo4EnvironmentDirection(fallout4View, normal)",
            "Fo4EnvironmentLod(fallout4S, length(uCameraPosFogPower.xyz - input.vWorldPos))");
    }

    /// <summary>
    ///     R19: an actor's skin (bit 22 without bit 20) takes its body color before the light pass. Near miss: bits 20
    ///     and 22 together, which mark an original Skyrim Facegen head.
    /// </summary>
    [Fact]
    public void UberShaderColorsASkinTintSurfaceBeforeTheLight()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("(MaterialTextureFlags(packedState) & 5242880u) == 4194304u", reference, StringComparison.Ordinal);
        var uber = SourceContract.Extract(reference, "float4 main(PSInput input) : SV_Target",
            "ReferenceCaptureOutput main(PSInput input)");

        SourceContract.AssertOrder(uber,
            "if (originalSkyrimSkin)",
            "else if (IsFallout4SkinTint(input.vTextureState.z))",
            "sample.rgb = Fo4SkinTint(sample.rgb, input.vEffectFalloff);",
            "float3 fallout4Albedo = sample.rgb * vertexRgb;");
    }

    /// <summary>
    ///     R20: a Fallout 4 hair draw reads the strand direction, cuts its negative view axes as the game's 8-bit target
    ///     does, and takes the hair light in place of the surface light. Fallout 76 hair keeps the surface light and adds
    ///     the strand light to it, before the ordinary highlight that gives way by the mask.
    /// </summary>
    [Fact]
    public void UberShaderLightsHairAlongTheStrands()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("return effectTint.w < -0.5;", reference, StringComparison.Ordinal);
        var uber = SourceContract.Extract(reference, "float4 main(PSInput input) : SV_Target",
            "ReferenceCaptureOutput main(PSInput input)");

        SourceContract.AssertOrder(uber,
            "hairSource = sample.r;",
            "SampleLevel(sPalette, gradUv, 0).rgb;",
            "bool hairLit = HasHairLight(input.vEffectTint) && !fullBright && uSunColorLighting.w >= 0.5;",
            "hairViewX = max(dot(hairStrand, cameraRight), 0.0);",
            "if (fallout4Lit && hairLit)",
            "Fo4HairDiffuse(LightToLinear(hairSource.xxx).x, hairLight, hairTL, hairTV)",
            "else if (fallout4Lit)",
            "Fo4DirectionalLight(normal,",
            "if (hairLit && !fallout4Lighting && hairMask > 0.0)",
            "Fo76HairDiffuse(",
            "specMask *= 1.0 - hairMask;",
            "float specTerm = pow(saturate(dot(normal, H)), exponent);");
    }

    /// <summary>
    ///     Fallout 76: hair has a fixed reflectance, the reflectance leaves the color before the light, occlusion dims every
    ///     light, and the shine is added after the hair's own light, which takes the sun's highlight away by its mask.
    /// </summary>
    [Fact]
    public void UberShaderLightsFallout76SurfacesByTheirReflectance()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("return specular.w < -1.5 && specular.w > -3.0;", reference, StringComparison.Ordinal);
        var uber = SourceContract.Extract(reference, "float4 main(PSInput input) : SV_Target",
            "ReferenceCaptureOutput main(PSInput input)");

        SourceContract.AssertOrder(uber,
            "bool fallout76Surface = HasFallout76Surface(input.vSpecular) && !fallout4Lighting &&",
            "float3 reflectance = kFo76HairReflectance;",
            "sample.rgb *= LightToEncoded(1.0 - reflectance);",
            "shade = AtmosphereLight(",
            "shade *= LightToEncoded(gFo76Surface.Occlusion.xxx);",
            "float3 baseLit = sample.rgb * shade;",
            "specMask *= 1.0 - hairMask;",
            "float3 shine = gFo76PlacedHighlight +",
            "lit = LightToEncoded(LightToLinear(lit) + shine);");
        Assert.Contains("gFo76PlacedHighlight += ", SourceContract.ReadShaderSource("scene_lighting.hlsli"),
            StringComparison.Ordinal);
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
