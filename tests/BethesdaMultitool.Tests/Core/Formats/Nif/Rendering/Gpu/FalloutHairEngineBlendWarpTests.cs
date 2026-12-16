using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     HAIRLINE: the reference shader's own alpha text runs on WARP for FO3/FNV hair texels. The probe extracts the hair
///     tag, the hair tint, the coverage alpha, the test alpha, the alpha-test and coverage block and the output alpha
///     from reference.frag.hlsl and runs them as one compute dispatch per variant (StarfieldLayerStackWarpProbe), with
///     or without ALPHA_TO_COVERAGE. The variant and the per-draw state come from production: the classifier's route
///     for the shape, the decoded payload's cached state (ReferenceMeshCache12.BuildAlphaState, which keeps the test of
///     a depth-writing blend) and the viewer's restore of the test for a coverage draw (<see cref="ViewerDraw" />), so a
///     coverage route for the hair programs fails here. Compute shaders have neither discard nor derivatives: a discard
///     raises the probe's flag, and fwidth reads the case's alpha change per pixel. The harness then applies the PSO's
///     fixed function: SRC_ALPHA / INV_SRC_ALPHA for the blend (its arithmetic is pinned by ReferencePipelineGpuFixture)
///     and the covered share of the samples for coverage. A discarded texel writes neither color nor depth, so the
///     depth-writing blend of tested hair leaves no depth under an alpha-0 texel; untested eyebrows draw with the sorted
///     blend PSOs, which write none (FalloutHairAlphaPolicyTests pins both, ReferencePipelineGpuTests the recipe).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutHairEngineBlendWarpTests
{
    private const int CaseWords = 23;
    private const int OutputWords = 5;

    // A brown hair texel over light skin, the hairline of Veronica and Agatha; the specular term stands for the SM3003
    // AnisoMap lobe, which the shader adds to the lit color.
    private static readonly Vector4 HairTexel = new(0.20f, 0.12f, 0.06f, 0f);
    private static readonly Vector3 Skin = new(0.85f, 0.70f, 0.60f);
    private static readonly Vector3 HairSpecular = new(0.30f, 0.27f, 0.22f);

    // Retail vertex colors: red near 0.08 and green 1 (the hair tint weight); red is never a multiplier.
    private static readonly Vector4 HairVertexColor = new(0.08f, 1f, 1f, 1f);

    // The doubled HCLR of the Agatha case: the hair tint is lerp(1, 2 * HCLR, VC.g), about 1.22.
    private static readonly Vector3 AgathaTint = new(1.22f);

    // The cached state of a plain blend (ReferenceMeshCache12.BuildAlphaState): no test, material alpha 1, blended.
    private static readonly Vector4 PlainBlendState = new(0f, -1f, 1f, 1f);

    /// <summary>
    ///     Engine route, retail hair 0x12ED (blend 6/7, GREATER 0), on the variant and state the viewer gives the hair
    ///     program: an alpha-0 texel is discarded and leaves the skin exactly as it was, also as SM3003 with the 1.22
    ///     tint and a specular term (Agatha); 2/255 is drawn but nearly invisible; 128/255 is about half. Retail eyebrows
    ///     0x10ED (no test) keep their alpha-0 texels at zero weight, which also leaves the skin exactly as it was.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void EngineBlend_LeavesAlphaZeroHairlineTexelsOffTheFace()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var hair = ViewerDraw(HairShape(alphaTest: true));
        var eyebrow = ViewerDraw(HairShape(alphaTest: false));
        Assert.Equal(new Vector4(0f, 4f, 1f, 1f), hair.State);
        Assert.Equal(PlainBlendState, eyebrow.State);

        AlphaProbe[] cases =
        [
            HairCase(0f, hair.State) with { TextureStateW = -7f, EffectTint = Vector3.One, Specular = Vector3.Zero },
            HairCase(0f, hair.State),
            HairCase(2f / 255f, hair.State),
            HairCase(128f / 255f, hair.State)
        ];
        // The variant the viewer picks for the shape: a coverage route would half-cover cases 0 and 1 and fail below.
        var words = Run(cases, hair.AlphaToCoverage);

        // Alpha 0 under GREATER 0: discarded, so the skin keeps every bit, whatever the tint and specular.
        for (var index = 0; index < 2; index++)
        {
            Assert.True(Discarded(words, index), $"case {index} must be discarded");
            Assert.Equal(cases[index].Backing, Rgb(words, index));
        }

        // 2/255 passes and blends at its own weight.
        Assert.False(Discarded(words, 2));
        Assert.Equal(2f / 255f, OutAlpha(words, 2), 6);
        AssertNear(Blend(cases[2], 2f / 255f), Rgb(words, 2), 1e-5f, "2/255");
        Assert.InRange(MaxDifference(Rgb(words, 2), cases[2].Backing), 1e-4f, 0.01f);

        // 128/255 is about half the lit hair over half the skin.
        Assert.False(Discarded(words, 3));
        Assert.Equal(128f / 255f, OutAlpha(words, 3), 6);
        AssertNear(Blend(cases[3], 128f / 255f), Rgb(words, 3), 1e-5f, "128/255");
        AssertNear((Lit(cases[3]) + cases[3].Backing) * 0.5f, Rgb(words, 3), 0.01f, "half");

        // The eyebrow: no test, so alpha 0 survives at zero weight and the skin keeps every bit.
        AlphaProbe[] eyebrowCases = [HairCase(0f, eyebrow.State)];
        var eyebrowWords = Run(eyebrowCases, eyebrow.AlphaToCoverage);
        Assert.False(Discarded(eyebrowWords, 0));
        Assert.Equal(0f, OutAlpha(eyebrowWords, 0));
        Assert.Equal(eyebrowCases[0].Backing, Rgb(eyebrowWords, 0));
    }

    /// <summary>
    ///     Near miss: the same alpha-0 hair texel on the route the viewer gives the same hair without its hair program,
    ///     the coverage route every FO3/FNV hair took before (the texel keeps the SM3003 tag it drew with then). The
    ///     ramp saturate((0 - 0) / max(fwidth, 1e-4) + 0.5) is 0.5 whatever the derivative, so half the samples take
    ///     the hair color and the skin turns brown. Grass keeps the coverage variant unchanged: below the threshold it
    ///     is cut, near it the ramp sharpens the edge, above it it covers fully.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void CoverageVariant_HalfCoversTheHairline_AndStillCutsGrass()
    {
        GpuTestGuard.SkipUnlessEnabled();
        // Coverage, with the authored comparison (threshold 0, GREATER) restored onto the plain blend's state.
        var before = ViewerDraw(HairShape(alphaTest: true, hairProgram: false));
        Assert.True(before.AlphaToCoverage);
        Assert.Equal(new Vector4(0f, 4f, 1f, 1f), before.State);
        var grassState = new Vector4(128f / 255f, 4f, 1f, 0f);
        AlphaProbe[] cases =
        [
            HairCase(0f, before.State) with { AlphaWidth = 0f },
            HairCase(0f, before.State) with { AlphaWidth = 0.05f },
            GrassCase(0.10f, grassState),
            GrassCase(0.52f, grassState),
            GrassCase(0.95f, grassState)
        ];
        var words = Run(cases, before.AlphaToCoverage);

        for (var index = 0; index < 2; index++)
        {
            Assert.False(Discarded(words, index));
            Assert.Equal(0.5f, OutAlpha(words, index));
            AssertNear(Vector3.Lerp(cases[index].Backing, Lit(cases[index]), 0.5f), Rgb(words, index), 1e-5f,
                $"half coverage {index}");
            Assert.True(MaxDifference(Rgb(words, index), cases[index].Backing) > 0.1f,
                "The coverage route must visibly change the skin under an alpha-0 hair texel.");
        }

        Assert.True(Discarded(words, 2), "Grass below its threshold is cut.");
        Assert.Equal(cases[2].Backing, Rgb(words, 2));

        var edge = GrassCoverage(cases[3]);
        Assert.InRange(edge, 0.5f, 0.99f);
        Assert.False(Discarded(words, 3));
        Assert.Equal(edge, OutAlpha(words, 3), 4);
        AssertNear(Vector3.Lerp(cases[3].Backing, Lit(cases[3]), edge), Rgb(words, 3), 1e-4f, "grass edge");

        Assert.False(Discarded(words, 4));
        Assert.Equal(1f, OutAlpha(words, 4));
        AssertNear(Lit(cases[4]), Rgb(words, 4), 1e-5f, "grass covered");
    }

    /// <summary>
    ///     The shader variant and per-draw alpha state the viewer submits for a shape: the classifier's route (the
    ///     viewer's native alpha mode), the decoded payload's cached state (ReferenceMeshCache12.BuildAlphaState, repeated
    ///     by FalloutHairTestData.CachedAlphaState: the test kept for a depth-writing blend, which a tested hair program
    ///     is) and BethesdaViewerStaticRenderer12.Draw's restore of the authored test for a coverage draw.
    /// </summary>
    private static (bool AlphaToCoverage, Vector4 State) ViewerDraw(RenderableSubmesh shape)
    {
        var coverage = NifAlphaClassifier.Classify(shape, null).RenderMode == NifAlphaRenderMode.AlphaToCoverage;
        var decoded = ReferenceSubmeshDecoder12.Decode(shape,
            new ReferenceSubmeshDecodeOptions12(shape.DiffuseTexturePath, shape.NormalMapTexturePath));
        Assert.Equal(NifAlphaRenderMode.Blend, decoded.AlphaRenderMode);
        Assert.Equal(decoded.FalloutHair is not null && decoded.AlphaTest, decoded.DepthWritingBlend);
        var state = FalloutHairTestData.CachedAlphaState(decoded);
        if (coverage && decoded.AlphaTest)
        {
            state.X = decoded.AlphaTestThreshold;
            state.Y = decoded.AlphaTestFunction;
        }

        return (coverage, state);
    }

    /// <summary>The synthetic FO3/FNV hair shape with retail hair alpha: blend 6/7 and, when asked, GREATER 0.</summary>
    /// <param name="alphaTest">Whether the shape authors the test (hair 0x12ED) or not (eyebrows 0x10ED).</param>
    /// <param name="hairProgram">Whether the shape keeps its resolved hair program.</param>
    private static RenderableSubmesh HairShape(bool alphaTest, bool hairProgram = true)
    {
        var shape = FalloutHairTestData.Eyebrow();
        Assert.NotNull(shape.FalloutHair);
        shape.HasAlphaBlend = true;
        shape.SrcBlendMode = 6;
        shape.DstBlendMode = 7;
        shape.HasAlphaTest = alphaTest;
        shape.AlphaTestThreshold = 0;
        shape.AlphaTestFunction = 4;
        if (!hairProgram)
        {
            shape.FalloutHair = null;
        }

        return shape;
    }

    /// <summary>The probe's HLSL: the production pieces, in production order, between the harness's lines.</summary>
    private static string Shader(bool alphaToCoverage)
    {
        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var passAlphaTest = SourceContract.Extract(source,
            "bool PassAlphaTest(float alpha, float threshold, float functionId)",
            "// vTextureState.z is an exact integer bitfield");
        var tag = SourceContract.Extract(source, "    bool classicFalloutHair =", "    if (starfieldConstantLerp)");
        var tint = SourceContract.Extract(source, "    float3 hairTint = 1.0;", "    bool fnvActiveAdtBase =");
        var coverageAlpha = SourceContract.Extract(source, "    float vertexCoverageAlpha = (treeAnimation",
            "    // Alpha-test branch");
        var testAlpha = SourceContract.Extract(source, "    float testAlpha = treeAnimation",
            "#if ALPHA_TO_COVERAGE\n    // Grass-cutout A2C variant");
        var test = SourceContract.Extract(source, "#if ALPHA_TO_COVERAGE\n    // Grass-cutout A2C variant",
            "    float3 normal = normalize(input.vWorldNormal);");
        var outAlpha = SourceContract.Extract(source, "    float outAlpha = fnvActiveAdtBase",
            "    // The recovered ADT fog is one final RGB blend");
        // Only a Skyrim effect fades out in front of a surface or takes its opacity from a strip, never hair or grass.
        outAlpha = outAlpha.Replace(
            SourceContract.Extract(outAlpha, "    float opacityFeather =", "#if ALPHA_TO_COVERAGE"), "",
            StringComparison.Ordinal);
        Assert.Equal(3, SourceContract.CountOccurrences(test, "discard;"));
        Assert.Equal(1, SourceContract.CountOccurrences(test, "fwidth(a2cAlpha)"));
        Assert.Contains("#else\n    if (!PassAlphaTest(testAlpha, input.vAlphaState.x, input.vAlphaState.y)) discard;\n#endif",
            test, StringComparison.Ordinal);
        test = test.Replace("discard;", "discarded = true;", StringComparison.Ordinal)
            .Replace("fwidth(a2cAlpha)", "ProbeFwidth(a2cAlpha)", StringComparison.Ordinal);
        return $$"""
            #define ALPHA_TO_COVERAGE {{(alphaToCoverage ? 1 : 0)}}
            StructuredBuffer<uint> Inputs : register(t0);
            RWStructuredBuffer<uint> Outputs : register(u0);
            struct Surface {
                float4 vVertexColor;
                float4 vEffectTint;
                float4 vTextureState;
                float4 vAlphaState;
                uint4 vTexIndices;
            };
            static uint caseOffset;
            float ReadFloat(uint index) { return asfloat(Inputs[caseOffset + index]); }
            float3 ReadFloat3(uint index) {
                return float3(ReadFloat(index), ReadFloat(index + 1u), ReadFloat(index + 2u));
            }
            float4 ReadFloat4(uint index) { return float4(ReadFloat3(index), ReadFloat(index + 3u)); }
            // The alpha change across one pixel, read from the case: compute shaders have no derivatives.
            float ProbeFwidth(float value) { return ReadFloat(22u); }
            // Mip 0, so the coverage compensation factor (1 + lod * 0.25) is 1.
            float CalculateMaterialTextureLod(uint slot, float2 uv, float packedState) { return 0.0; }
            bool HasStarfieldOpacityMap(float packedState) { return false; }
            float4 SampleMaterialTexture(uint slot, float2 uv, float packedState) { return float4(0.0, 0.0, 0.0, 0.0); }
            {{passAlphaTest}}
            [numthreads(1, 1, 1)]
            void main(uint3 id : SV_DispatchThreadID) {
                caseOffset = id.x * {{CaseWords}}u;
                Surface input = (Surface)0;
                float4 sample = ReadFloat4(0u);
                input.vVertexColor = ReadFloat4(4u);
                input.vEffectTint = float4(ReadFloat3(8u), 1.0);
                input.vTextureState = float4(0.0, 0.0, 0.0, ReadFloat(11u));
                input.vAlphaState = ReadFloat4(12u);
                input.vTexIndices = uint4(0u, 1u, 2u, 3u);
                float3 specular = ReadFloat3(16u);
                float3 backing = ReadFloat3(19u);
                float2 materialUv = float2(0.25, 0.75);
                bool discarded = false;
                bool fnvActiveAdtBase = false;
                bool falloutStandard = false;
                bool treeAnimation = false;
                bool bendableSplineWind = false;
                bool starfieldMaterialLerp = false;
                float3 vertexRgb = input.vVertexColor.rgb;
            {{tag}}
            {{tint}}
            {{coverageAlpha}}
            {{testAlpha}}
            {{test}}
            {{outAlpha}}
                // The lit color: the texel times its tint, plus the specular term.
                float3 lit = sample.rgb * vertexRgb + specular;
                float3 composited = backing;
                if (!discarded)
                {
            #if ALPHA_TO_COVERAGE
                    // The resolve: the covered share of the samples takes the lit color.
                    composited = lerp(backing, lit, outAlpha);
            #else
                    // SRC_ALPHA / INV_SRC_ALPHA.
                    composited = lit * outAlpha + backing * (1.0 - outAlpha);
            #endif
                }
                uint o = id.x * {{OutputWords}}u;
                Outputs[o] = asuint(discarded ? 1.0 : 0.0);
                Outputs[o + 1u] = asuint(outAlpha);
                Outputs[o + 2u] = asuint(composited.x);
                Outputs[o + 3u] = asuint(composited.y);
                Outputs[o + 4u] = asuint(composited.z);
            }
            """;
    }

    private static uint[] Run(AlphaProbe[] cases, bool alphaToCoverage)
    {
        var input = new uint[cases.Length * CaseWords];
        for (var index = 0; index < cases.Length; index++)
        {
            cases[index].Pack(input.AsSpan(index * CaseWords, CaseWords));
        }

        using var probe = new StarfieldLayerStackWarpProbe(Shader(alphaToCoverage), input, cases.Length * OutputWords,
            cases.Length);
        return probe.Capture();
    }

    /// <summary>A SM3003 hair texel of the given alpha with the 1.22 tint and the specular term, over skin.</summary>
    private static AlphaProbe HairCase(float alpha, Vector4 alphaState) => new()
    {
        Sample = HairTexel with { W = alpha },
        VertexColor = HairVertexColor,
        EffectTint = AgathaTint,
        TextureStateW = FalloutHairMaterialPolicy.SpecularTextureState,
        AlphaState = alphaState,
        Specular = HairSpecular,
        Backing = Skin,
        AlphaWidth = 0.05f
    };

    /// <summary>An untagged grass card texel over ground, cut at 128/255 with GREATER.</summary>
    private static AlphaProbe GrassCase(float alpha, Vector4 alphaState) => new()
    {
        Sample = new Vector4(0.30f, 0.45f, 0.15f, alpha),
        VertexColor = Vector4.One,
        EffectTint = Vector3.One,
        // The production no-tag sentinel; a non-negative w is a gradient row (reference.frag.hlsl).
        TextureStateW = -1f,
        AlphaState = alphaState,
        Specular = Vector3.Zero,
        Backing = new Vector3(0.40f, 0.35f, 0.30f),
        AlphaWidth = 0.05f
    };

    /// <summary>The lit color the harness composites: the tinted texel plus the specular term.</summary>
    private static Vector3 Lit(AlphaProbe probe)
    {
        var rgb = new Vector3(probe.Sample.X, probe.Sample.Y, probe.Sample.Z);
        var tint = probe.TextureStateW is -7f or -8f
            ? Vector3.Lerp(Vector3.One, probe.EffectTint, probe.VertexColor.Y)
            : new Vector3(probe.VertexColor.X, probe.VertexColor.Y, probe.VertexColor.Z);
        return rgb * tint + probe.Specular;
    }

    private static Vector3 Blend(AlphaProbe probe, float alpha) => Lit(probe) * alpha + probe.Backing * (1f - alpha);

    private static float GrassCoverage(AlphaProbe probe)
    {
        var alpha = probe.Sample.W;
        return Math.Clamp((alpha - probe.AlphaState.X) / MathF.Max(probe.AlphaWidth, 1e-4f) + 0.5f, 0f, 1f);
    }

    private static float Word(uint[] words, int index, int component) =>
        BitConverter.UInt32BitsToSingle(words[index * OutputWords + component]);

    private static bool Discarded(uint[] words, int index) => Word(words, index, 0) != 0f;

    private static float OutAlpha(uint[] words, int index) => Word(words, index, 1);

    private static Vector3 Rgb(uint[] words, int index) =>
        new(Word(words, index, 2), Word(words, index, 3), Word(words, index, 4));

    private static float MaxDifference(Vector3 a, Vector3 b)
    {
        var difference = Vector3.Abs(a - b);
        return MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z));
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance, string label)
    {
        Assert.True(MaxDifference(expected, actual) <= tolerance, $"{label}: expected {expected}, WARP {actual}.");
    }

    /// <summary>One probe texel; the field order is the input layout the HLSL reads (23 words).</summary>
    private sealed record AlphaProbe
    {
        public Vector4 Sample { get; init; }
        public Vector4 VertexColor { get; init; }
        public Vector3 EffectTint { get; init; }
        public float TextureStateW { get; init; }
        public Vector4 AlphaState { get; init; }
        public Vector3 Specular { get; init; }
        public Vector3 Backing { get; init; }
        public float AlphaWidth { get; init; }

        public void Pack(Span<uint> words)
        {
            var at = 0;
            Put(words, ref at, Sample.X, Sample.Y, Sample.Z, Sample.W);
            Put(words, ref at, VertexColor.X, VertexColor.Y, VertexColor.Z, VertexColor.W);
            Put(words, ref at, EffectTint.X, EffectTint.Y, EffectTint.Z);
            Put(words, ref at, TextureStateW);
            Put(words, ref at, AlphaState.X, AlphaState.Y, AlphaState.Z, AlphaState.W);
            Put(words, ref at, Specular.X, Specular.Y, Specular.Z);
            Put(words, ref at, Backing.X, Backing.Y, Backing.Z);
            Put(words, ref at, AlphaWidth);
            Assert.Equal(CaseWords, at);
        }

        private static void Put(Span<uint> words, ref int at, params ReadOnlySpan<float> values)
        {
            foreach (var value in values)
            {
                words[at++] = BitConverter.SingleToUInt32Bits(value);
            }
        }
    }
}
