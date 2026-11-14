using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     HLSL and the Windows-only world renderer cannot run headless, so these pins hold the fog code's decode and
///     plumbing to the constants <see cref="ClassicFogRule" /> declares (FNV-SKYFX): the shader decodes with the same
///     masks, the soft-particle neutral reads the blend equation alone, and the world renderer, the mesh cache and both
///     persistent-payload conversions carry the NoLighting identity. RenderingShaderCompilationTests covers compilation.
/// </summary>
public sealed class ClassicFogRuleSourceContractTests
{
    [Fact]
    public void ApplyFog_DecodesWithTheRuleConstants()
    {
        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var applyFog = SourceContract.Extract(shader,
            "float3 ApplyFog(float3 color, float3 worldPos, float blendOperation)",
            "#include \"shadow_sampling.hlsli\"");

        SourceContract.AssertOrder(applyFog,
            "uint code = (uint)round(blendOperation);",
            Invariant($"uint equation = code & {ClassicFogRule.EquationMask}u;"),
            "if (equation == 2u)",
            "color = saturate(color);",
            "if (uFogColorFogEnabled.w < 0.5)",
            Invariant($"uint family = (code >> {ClassicFogRule.FamilyShift}) & {ClassicFogRule.FamilyMask}u;"),
            "if (family == 0u)",
            Invariant($"if ((code & {ClassicFogRule.ToggleOne}u) != 0u)"),
            "return color * (1.0 - amount);",
            Invariant($"if ((code & {ClassicFogRule.ToggleSourceColor}u) != 0u)"),
            Invariant($"saturate({ClassicFogRule.NoLightingMultiplicativeScale:0.0} * amount)"),
            "return lerp(color, fogRgb, amount);");
        // Near miss: HEAD's range tests read the code as the equation alone, so code 21 (additive, NoLighting, ONE)
        // would land in the multiplicative branch.
        Assert.DoesNotContain("blendOperation >= 1.5", applyFog, StringComparison.Ordinal);
    }

    [Fact]
    public void SoftParticleNeutral_ReadsTheBlendEquationOnly()
    {
        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");

        Assert.Contains(
            Invariant($"uint FogBlendEquation(float code) {{ return ((uint)round(code)) & {ClassicFogRule.EquationMask}u; }}"),
            shader, StringComparison.Ordinal);
        Assert.Contains("if (FogBlendEquation(input.vEnvMap.w) == 2u)", shader, StringComparison.Ordinal);
        Assert.Contains("outputRgb = ApplyFog(lit, input.vWorldPos, input.vEnvMap.w);", shader,
            StringComparison.Ordinal);
        // Near miss: the old test treats code 21 (equation 1) as multiplicative and fades it toward white.
        Assert.DoesNotContain("input.vEnvMap.w >= 1.5", shader, StringComparison.Ordinal);
    }

    [Fact]
    public void WorldRenderer_EncodesThePerGameFogCodeAndTheCachesCarryTheIdentity()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");
        var resolve = SourceContract.Extract(renderer,
            "private Vector4 ResolveEnvMapState(CachedSubmesh12 submesh)",
            "private FnvActiveAdtBaseEligibility ResolveFnvActiveAdtBaseEligibility(");
        SourceContract.AssertOrderIgnoringWhitespace(resolve,
            "state.W = ClassicFogRule.EncodeShaderCode(",
            "submesh.BlendOperation,",
            "ClassicFogRule.ResolveFamily(",
            "_renderCache?.Game ?? BethesdaGame.Unknown,",
            "submesh.IsNoLightingShader),",
            "submesh.AlphaBlend,",
            "submesh.DstBlendMode);",
            "return state;");

        var cache = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceMeshCache12.cs");
        Assert.Contains("IsNoLightingShader = sub.IsNoLightingShader,", cache, StringComparison.Ordinal);

        var decoder = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceMeshDecoder12.cs");
        // Both persistent-payload conversions carry the identity, regardless of later optional fields.
        var toPayload = SourceContract.Extract(decoder,
            "public static ReferenceDecodedMeshPayload12 ToPersistentPayload(",
            "public static DecodedNifMesh12 FromPersistentPayload(");
        var fromPayload = SourceContract.Extract(decoder,
            "public static DecodedNifMesh12 FromPersistentPayload(",
            "public static long EstimateDecodedMeshBytes(");
        Assert.Equal(1, SourceContract.CountOccurrences(toPayload, "IsNoLightingShader: sub.IsNoLightingShader,"));
        Assert.Equal(1, SourceContract.CountOccurrences(fromPayload, "IsNoLightingShader: sub.IsNoLightingShader,"));

        // Near miss: the model viewer keeps the generic code (open item O-F4), so only the world renderer encodes.
        var cached = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "CachedSubmesh12.cs");
        Assert.Contains("(float)BlendOperation)", cached, StringComparison.Ordinal);
        Assert.DoesNotContain("ClassicFogRule.EncodeShaderCode(", cached, StringComparison.Ordinal);
    }

    private static string Invariant(FormattableString value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
