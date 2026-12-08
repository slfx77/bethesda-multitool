using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     DESIGN-2 tests (k) and H4: the reference shader's FO3/FNV hair route (TextureState.w -7 and -8). The math
///     itself is checked against FalloutHairShadingReference on WARP (FalloutHairShadingWarpTests); these pins keep
///     the parts that a math probe cannot see: the per-draw gate, the AnisoMap slot and sampler, and no Blinn pow(.
/// </summary>
public sealed class FalloutHairShaderSourceContractTests
{
    private const string BlockStart = "    if (input.vTextureState.w == -8.0";
    private const string BlockEnd = "    // FNV sun specular";

    [Fact]
    public void SpecularBlock_SamplesTexIndicesWThroughTheNamedHelperWithNoMaskInItsGateAndNoPow()
    {
        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var block = SourceContract.Extract(source, BlockStart, BlockEnd);
        var gate = block[..block.IndexOf('{', StringComparison.Ordinal)];

        // SM3003 samples AnisoMap unconditionally (texld at SM3003.pso:90, 92, 104, 111) and masks only at the end
        // (247-248): no per-pixel specMask test may guard the implicit-derivative samples.
        Assert.DoesNotContain("specMask", gate, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "input.vTextureState.w == -8.0 && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 && " +
            "input.vRenderState.w <= 0.5", gate);
        Assert.Equal(2, SourceContract.CountOccurrences(block, "SampleFalloutHairAniso(input.vTexIndices.w,"));
        Assert.DoesNotContain("pow(", block, StringComparison.Ordinal);
        Assert.DoesNotContain(".Sample(", block, StringComparison.Ordinal);

        // Inside the per-draw gate no branch precedes the two lookups, so a pixel whose tangent basis or mask fails
        // never leaves its quad without derivatives; the basis and the mask are tested only after both samples.
        var body = block[(gate.Length + 1)..];
        var firstBranch = body.IndexOf("if (", StringComparison.Ordinal);
        var lastSample = body.LastIndexOf("SampleFalloutHairAniso(", StringComparison.Ordinal);
        Assert.True(lastSample >= 0 && firstBranch > lastSample,
            "The AnisoMap lookups must come before the first branch inside the -8 gate.");
        SourceContract.AssertOrder(body,
            "bool hairBasisUsable = hairTLenSq > 1e-6 && hairBLenSq > 1e-6;",
            "rsqrt(max(hairTLenSq, 1e-6))",
            "rsqrt(max(hairBLenSq, 1e-6))",
            "SampleFalloutHairAniso(input.vTexIndices.w,",
            "if (hairBasisUsable && specMask > 0.0)",
            "lit += hairLobes * sunShadow * input.vSpecularLodFade * specMask * input.vVertexColor.g;",
            "lit = min(lit, 1.0);");
        // The ceiling runs only where the term is added, as in the sun specular block (no clamp of a masked pixel).
        Assert.Equal(1, SourceContract.CountOccurrences(block, "lit = min(lit, 1.0);"));
        Assert.True(body.IndexOf("lit = min(lit, 1.0);", StringComparison.Ordinal) >
                    body.IndexOf("if (hairBasisUsable && specMask > 0.0)", StringComparison.Ordinal));
    }

    /// <summary>The literals of the block equal the C# mirror's cited constants (SM3003.pso:5-7, 73-78, 112).</summary>
    [Fact]
    public void SpecularBlock_UsesTheListingConstantsOfTheReference()
    {
        var block = SourceContract.Extract(SourceContract.ReadShaderSource("reference.frag.hlsl"), BlockStart,
            BlockEnd);

        Assert.Contains("normalize(falloutHairMapN * 0.5 + float3(0.0, 0.0, 1.0))", block, StringComparison.Ordinal);
        Assert.Contains("normalize(hairSoftT + float3(-0.05, 0.0, 0.0))", block, StringComparison.Ordinal);
        Assert.Contains("(hairTint * hairShifted + 0.7 * hairSoftened)", block, StringComparison.Ordinal);
        Assert.Equal(0.5f, FalloutHairShadingReference.SoftenScale);
        Assert.Equal(0f, FalloutHairShadingReference.SoftenBias.X);
        Assert.Equal(0f, FalloutHairShadingReference.SoftenBias.Y);
        Assert.Equal(1f, FalloutHairShadingReference.SoftenBias.Z);
        Assert.Equal(-0.05f, FalloutHairShadingReference.ShiftX);
        Assert.Equal(0.7f, FalloutHairShadingReference.SecondLobeWeight);
    }

    /// <summary>The AnisoMap helper returns the alpha through the clamp sampler (s6; DESIGN-2 OPEN 2).</summary>
    [Fact]
    public void AnisoHelper_ReturnsTheClampedAlpha()
    {
        var helper = SourceContract.Extract(SourceContract.ReadShaderSource("reference.frag.hlsl"),
            "float SampleFalloutHairAniso(uint slot, float2 uv)", "float CalculateMaterialTextureLod(");

        Assert.Contains("textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv).a;", helper,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The block sits after the FO4 lighting assignment and before the FNV sun specular comment, so the
    ///     directSunSpecular slice (ClassicSpecularLodTests) and the FO4 order keep their text.
    /// </summary>
    [Fact]
    public void SpecularBlock_SitsBetweenTheFallout4LightingAndTheSunSpecular()
    {
        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");

        SourceContract.AssertOrder(source,
            "float3 falloutHairMapN = float3(0.0, 0.0, 1.0);",
            "falloutHairMapN = normalize(mapN);",
            "lit = fallout4Albedo * (shade + fallout4Acc) + fallout4Spec;",
            BlockStart.Trim(),
            BlockEnd.Trim());
        Assert.Equal(1, SourceContract.CountOccurrences(source, BlockStart.Trim()));
    }

    /// <summary>
    ///     The tag selects both programs; the generic effect tint skips them; the tint is lerp(1, 2 * HCLR, VC.g) and
    ///     replaces the vertex RGB, since only COLOR0.g is declared (SM3002.pso:12, SM3003.pso:14).
    /// </summary>
    [Fact]
    public void TagAndTint_FollowTheListing()
    {
        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");

        SourceContract.AssertOrder(source,
            "bool classicFalloutHair = input.vTextureState.w == -7.0 || input.vTextureState.w == -8.0;",
            "else if (!originalSkyrimHair && !classicFalloutHair)",
            "sample.rgb *= input.vEffectTint.rgb;",
            "float3 hairTint = 1.0;",
            "if (classicFalloutHair)",
            "hairTint = lerp(1.0, input.vEffectTint.rgb, input.vVertexColor.g);",
            "vertexRgb = hairTint;",
            "bool fnvActiveAdtBase = UsesFnvActiveAdtBaseLighting(input.vTextureState.z);");
        Assert.Equal(-7f, FalloutHairMaterialPolicy.TextureState);
        Assert.Equal(-8f, FalloutHairMaterialPolicy.SpecularTextureState);
    }
}
