using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     The HLSL statement of Starfield's layer merge (<c>starfield_layer_stack.hlsli</c>, SF-LAYERS) against its CPU
///     statement <see cref="StarfieldLayerMergeRules" />: a compile probe (ShaderCompile), an executed WARP probe (Gpu)
///     and a minimal source pin of the read constants.
/// </summary>
/// <remarks>
///     The WARP probe uploads every case (layers, blenders, count, vertex color, detail, tint inputs) through a
///     structured buffer and indexes it by thread, so the compiler cannot fold a merge to constants and WARP executes
///     the merge arithmetic, divisions and reciprocal square roots included (review finding S2).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldLayerStackShaderTests
{
    private const string IncludeName = "starfield_layer_stack.hlsli";

    // Input buffer layout: [0] case count, [1] tint count, then per case 81 words (five layers of eight: r, g, b, nx,
    // ny, roughness, metalness, occlusion; four blenders of eight: op, flags, mask, intensity, channels, position,
    // contrast, vertex channel; count; vertex color xyzw; detail xyzw), then one float word per tint input.
    private const int HeaderWords = 2;
    private const int CaseWords = 81;
    private const int GroupSize = 64;

    // Per-output absolute tolerances (review finding D8). Direct3D allows division 2.5 ULP and an approximate
    // reciprocal square root, and the merge divides (PositionContrast, the reoriented blend) and normalizes twice per
    // reoriented blend over up to four layers; the vectors keep every PositionContrast window at or above 0.15, so the
    // division error stays far below these. The slot-swap control differs by more than 0.05 (vectors_stage.txt).
    private const float ScalarTolerance = 1e-5f;
    private const float NormalTolerance = 2e-5f;
    private const float TintTolerance = 2e-6f;

    private static readonly StarfieldMergeLayerInput L0 =
        new(new Vector3(0.2f, 0.55f, 0.9f), new Vector2(0.1f, -0.2f), 0.8f, 0.2f, 0.9f);

    private static readonly StarfieldMergeLayerInput L1 =
        new(new Vector3(0.8f, 0.3f, 0.05f), new Vector2(0.4f, 0.3f), 0.3f, 0.9f, 0.1f);

    private static readonly StarfieldMergeLayerInput L2 =
        new(new Vector3(0.25f, 0.45f, 0.95f), new Vector2(0.2f, -0.6f), 0.7f, 0.05f, 0.95f);

    private static readonly StarfieldMergeLayerInput L3 =
        new(new Vector3(0.6f, 0.1f, 0.4f), new Vector2(-0.3f, 0.1f), 0.2f, 0.5f, 0.6f);

    private static readonly StarfieldMergeLayerInput L4 =
        new(new Vector3(0.05f, 0.9f, 0.3f), new Vector2(0f, 0.5f), 0.9f, 0.7f, 0.3f);

    /// <summary>The include compiles in a pixel probe and a compute probe (cs_5_1 is what the WARP test runs).</summary>
    [Fact]
    [Trait("Category", TestCategories.ShaderCompile)]
    public void Include_CompilesInAProbePixelShaderAndAComputeShader()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var pixel = GpuShaderCompiler12.CompileSource(PixelProbeSource, "starfield-layer-stack.frag.hlsl", "main", "ps_5_1");
        var compute = GpuShaderCompiler12.CompileSource(
            ComputeProbeSource, "starfield-layer-stack.comp.hlsl", "main", "cs_5_1");

        Assert.NotEmpty(pixel);
        Assert.NotEmpty(compute);
    }

    /// <summary>
    ///     SF-LAYERS Part B (test 25): the reference pixel shader of the Starfield diffuse-lit family compiles with the
    ///     stack draw include (<c>starfield_layer_stack_draw.hlsli</c>), one production permutation of each of the four
    ///     variants (opaque, cutout, double-sided, double-sided cutout). It is the first compile of the include's
    ///     sampling half: gradient samples inside the record loops bounded by <c>[unroll(5)]</c> and
    ///     <c>[unroll(4)]</c>, the t11 record buffer beside the bindless arrays, and the include's names beside the
    ///     reference shader's own. Near miss: a pixel shader that compiles without the include proves nothing, so the
    ///     include is asserted first.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.ShaderCompile)]
    public void ReferenceStarfieldFamily_CompilesWithTheStackDrawInclude()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();
        Assert.Contains(
            "#include \"starfield_layer_stack_draw.hlsli\"",
            GpuShaderCompiler12.ReadSource("reference.frag.hlsl"),
            StringComparison.Ordinal);

        var variants = ShaderPermutations.Reference
            .Where(permutation =>
                permutation.File == "reference.frag.hlsl" &&
                permutation.Profile == "ps_5_1" &&
                permutation.Macros.Any(macro =>
                    macro.Name == "REFERENCE_STARFIELD_DIFFUSE_LIT" && macro.Definition == "1"))
            .ToArray();
        Assert.Equal(4, variants.Length);
        foreach (var variant in variants)
        {
            var bytecode = GpuShaderCompiler12.Compile(
                variant.File, variant.EntryPoint, variant.Profile, variant.Macros);
            Assert.False(bytecode.IsEmpty, variant.Purpose);
        }
    }

    /// <summary>
    ///     SF-LAYERS Part B (item 23): D3D12 links the vertex and pixel stages by the registers in their compiled
    ///     signatures, and a mismatch fails only at <c>CreateGraphicsPipelineState</c>, where the factory catches it
    ///     and the whole Starfield family silently falls back to the shared shader. So each Starfield pixel variant is
    ///     paired with the vertex variant of both vertex shaders that shares its cutout macro, and every TEXCOORD the
    ///     pixel shader reads must sit in the same register with the same component mask in the vertex output, the
    ///     new TEXCOORD14 (the stack index) included. Near misses: a vertex shader that declares the stack index before
    ///     the material color (the two registers swap), or omits it (no match).
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.ShaderCompile)]
    public void ReferenceStarfieldFamily_VertexOutputsLinkToThePixelInputsByRegister()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();
        var pixels = StarfieldReferencePermutations("reference.frag.hlsl", "ps_5_1");
        Assert.Equal(4, pixels.Length);
        var pairs = 0;
        foreach (var vertexFile in new[] { "reference_instanced.vert.hlsl", "reference.vert.hlsl" })
        {
            var vertices = StarfieldReferencePermutations(vertexFile, "vs_5_1");
            Assert.Equal(2, vertices.Length);
            foreach (var pixel in pixels)
            {
                var vertex = vertices.Single(candidate =>
                    HasMacro(candidate, StarfieldCutoutMacro) == HasMacro(pixel, StarfieldCutoutMacro));
                var outputs = ReadSignature(CompilePermutation(vertex).Span, output: true);
                var inputs = ReadSignature(CompilePermutation(pixel).Span, output: false);
                Assert.Single(inputs, element =>
                    string.Equals(element.Name, "TEXCOORD", StringComparison.OrdinalIgnoreCase) && element.Index == 14);
                foreach (var input in inputs.Where(element => element.SystemValue == 0))
                {
                    var pair = $"{vertex.Purpose} -> {pixel.Purpose}: {input.Name}{input.Index}";
                    var match = outputs.SingleOrDefault(element =>
                                    string.Equals(element.Name, input.Name, StringComparison.OrdinalIgnoreCase) &&
                                    element.Index == input.Index)
                                ?? throw new InvalidOperationException(pair + " is not a vertex output");
                    Assert.True(match.Register == input.Register,
                        $"{pair}: vertex register {match.Register}, pixel register {input.Register}");
                    Assert.True(match.Mask == input.Mask, $"{pair}: vertex mask {match.Mask}, pixel mask {input.Mask}");
                }

                pairs++;
            }
        }

        Assert.Equal(8, pairs);
    }

    private const string StarfieldFamilyMacro = "REFERENCE_STARFIELD_DIFFUSE_LIT";
    private const string StarfieldCutoutMacro = "REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER";

    private static ShaderPermutation[] StarfieldReferencePermutations(string file, string profile)
    {
        return ShaderPermutations.Reference
            .Where(permutation =>
                permutation.File == file && permutation.Profile == profile &&
                HasMacro(permutation, StarfieldFamilyMacro))
            .ToArray();
    }

    private static bool HasMacro(ShaderPermutation permutation, string name)
    {
        return permutation.Macros.Any(macro => macro.Name == name && macro.Definition == "1");
    }

    private static ReadOnlyMemory<byte> CompilePermutation(ShaderPermutation permutation)
    {
        return GpuShaderCompiler12.Compile(
            permutation.File, permutation.EntryPoint, permutation.Profile, permutation.Macros);
    }

    // The DXBC container: "DXBC", a 16-byte checksum, version, total size, chunk count at 28, chunk offsets from 32;
    // each chunk is a four-character tag, its size and its data. A signature chunk's data holds the element count,
    // the offset of the first element (both relative to the data), then one element per stride: OSGN / ISGN 24 bytes
    // (name offset, semantic index, system value, component type, register, mask byte, used-mask byte, two pad
    // bytes), OSG5 the same after a stream word (28), OSG1 / ISG1 the same after a stream word and before a minimum
    // precision word (32).
    private static List<SignatureElement> ReadSignature(ReadOnlySpan<byte> dxbc, bool output)
    {
        Assert.True(dxbc.Length >= 32 && dxbc[..4].SequenceEqual("DXBC"u8), "not a DXBC container");
        var chunkCount = BinaryPrimitives.ReadInt32LittleEndian(dxbc[28..]);
        for (var c = 0; c < chunkCount; c++)
        {
            var chunk = BinaryPrimitives.ReadInt32LittleEndian(dxbc[(32 + c * 4)..]);
            var tag = Encoding.ASCII.GetString(dxbc.Slice(chunk, 4));
            var (hasStream, stride) = (output, tag) switch
            {
                (true, "OSGN") or (false, "ISGN") => (false, 24),
                (true, "OSG5") => (true, 28),
                (true, "OSG1") or (false, "ISG1") => (true, 32),
                _ => (false, 0)
            };
            if (stride == 0)
            {
                continue;
            }

            var data = dxbc[(chunk + 8)..];
            var count = BinaryPrimitives.ReadInt32LittleEndian(data);
            var first = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
            var elements = new List<SignatureElement>(count);
            for (var i = 0; i < count; i++)
            {
                var element = data[(first + i * stride + (hasStream ? 4 : 0))..];
                var name = data[BinaryPrimitives.ReadInt32LittleEndian(element)..];
                elements.Add(new SignatureElement(
                    Encoding.ASCII.GetString(name[..name.IndexOf((byte)0)]),
                    BinaryPrimitives.ReadInt32LittleEndian(element[4..]),
                    BinaryPrimitives.ReadInt32LittleEndian(element[8..]),
                    BinaryPrimitives.ReadInt32LittleEndian(element[16..]),
                    element[20]));
            }

            return elements;
        }

        throw new InvalidOperationException(
            $"The DXBC container holds no {(output ? "output" : "input")} signature chunk.");
    }

    private sealed record SignatureElement(string Name, int Index, int SystemValue, int Register, int Mask);

    /// <summary>
    ///     The executed include equals the CPU rules on the merge vectors and on all 256 tint bytes, within the stated
    ///     tolerances. The inputs are read from an uploaded buffer (no literal in the shader), so the merge runs on WARP.
    ///     Control: the slot-swapped stack (the near miss of the slot-order test) run on WARP is far from the CPU winner,
    ///     so a probe that swapped the slot order, or that ignored its inputs, would fail.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void Include_EqualsTheCpuRulesOnTheVectors()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var cases = Cases();
        var tints = TintInputs();
        var groups = (Math.Max(cases.Count, tints.Length) + GroupSize - 1) / GroupSize;
        uint[] words;
        using (var probe = new StarfieldLayerStackWarpProbe(
                   ComputeProbeSource, PackInputs(cases, tints), cases.Count * 8 + tints.Length, groups))
        {
            words = probe.Capture();
        }

        for (var i = 0; i < cases.Count; i++)
        {
            var expected = Flatten(StarfieldLayerMergeRules.Merge(
                cases[i].Layers, cases[i].Blenders, cases[i].Count, cases[i].VertexColor, cases[i].Detail,
                StarfieldLayerMergeRules.OpaqueLayerCap));
            for (var output = 0; output < 8; output++)
            {
                var actual = BitConverter.UInt32BitsToSingle(words[i * 8 + output]);
                var tolerance = output is 3 or 4 ? NormalTolerance : ScalarTolerance;
                Assert.True(
                    MathF.Abs(actual - expected[output]) <= tolerance,
                    $"case {cases[i].Name} output {output}: GPU {actual:R} CPU {expected[output]:R}");
            }
        }

        var winner = Flatten(StarfieldLayerMergeRules.Merge(
            cases[0].Layers, cases[0].Blenders, cases[0].Count, cases[0].VertexColor, cases[0].Detail,
            StarfieldLayerMergeRules.OpaqueLayerCap));
        var swappedOnGpu = Enumerable.Range(0, 8).Select(o => BitConverter.UInt32BitsToSingle(words[8 + o])).ToArray();
        Assert.Contains(Enumerable.Range(0, 8), o => MathF.Abs(swappedOnGpu[o] - winner[o]) > 0.05f);

        var tintBase = cases.Count * 8;
        for (var b = 0; b < tints.Length; b++)
        {
            var expected = StarfieldLayerMergeRules.DecodeVertexTint(tints[b]);
            var actual = BitConverter.UInt32BitsToSingle(words[tintBase + b]);
            Assert.True(MathF.Abs(actual - expected) <= TintTolerance, $"tint byte {b}: GPU {actual:R} CPU {expected:R}");
        }
    }

    /// <summary>
    ///     A minimal source pin, acceptable only because HLSL cannot run in the default suite (the WARP test above is
    ///     the behavioral one): the include holds the listing's exact float32 constants (C6 window bounds, the six C11
    ///     coefficients as bit patterns, not the rounded decimals; review finding D1) and the C3 count rule.
    /// </summary>
    [Fact]
    public void Include_HoldsTheReadConstantsAndTheCountRule()
    {
        var source = SourceContract.ReadShaderSource(IncludeName);

        foreach (var constant in new[]
                 {
                     "asfloat(0x3F7FBE77u)", "asfloat(0x3A83126Fu)", "asfloat(0x3DA0AFC8u)", "asfloat(0xBE93EEBDu)",
                     "asfloat(0x3F27E468u)", "asfloat(0x3F054C1Eu)", "asfloat(0x3D080968u)", "asfloat(0x3A62EED3u)",
                     "asfloat(0x47C34FFFu)"
                 })
        {
            Assert.Contains(constant, source, StringComparison.Ordinal);
        }

        Assert.Contains("uint n = min(count & 15u, (uint)SF_LAYER_STACK_LAYERS);", source, StringComparison.Ordinal);
        Assert.Contains("#define SF_LAYER_STACK_LAYERS 5", source, StringComparison.Ordinal);
        Assert.Contains("SfApplyBlender(r, layers[i], blenders[i - 1u], vc, detail);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0784603", source, StringComparison.Ordinal);
    }

    private const string PixelProbeSource = """
        #include "starfield_layer_stack.hlsli"

        cbuffer ProbeInputs : register(b0)
        {
            float4 uLayer[5];
            float4 uBlender[4];
            uint4 uBlenderBits[4];
            float4 uVertexColor;
            uint4 uCount;
        };

        float4 main(float4 position : SV_Position) : SV_Target
        {
            SfLayerInput layers[SF_LAYER_STACK_LAYERS];
            SfBlenderInput blenders[SF_LAYER_STACK_BLENDERS];
            [unroll]
            for (uint i = 0u; i < 5u; ++i)
            {
                layers[i].color = uLayer[i].rgb;
                layers[i].normal = uLayer[i].ga;
                layers[i].roughness = uLayer[i].a;
                layers[i].metalness = uLayer[i].r;
                layers[i].occlusion = uLayer[i].b;
            }

            [unroll]
            for (uint j = 0u; j < 4u; ++j)
            {
                blenders[j].op = uBlenderBits[j].x;
                blenders[j].flags = uBlenderBits[j].y;
                blenders[j].mask = uBlender[j].x;
                blenders[j].intensity = uBlender[j].y;
                blenders[j].channels = uBlenderBits[j].z;
                blenders[j].position = uBlender[j].z;
                blenders[j].contrast = uBlender[j].w;
                blenders[j].vertexChannel = uBlenderBits[j].w;
            }

            SfMergeResult r = SfMergeLayers(layers, blenders, uCount.x, uVertexColor, float4(1.0, 1.0, 1.0, 1.0));
            float z = SfReconstructNormalZ(r.normal);
            return float4(r.color * SfDecodeVertexTint(uVertexColor.x),
                r.normal.x + r.normal.y + z + r.roughness + r.metalness + r.occlusion);
        }
        """;

    private static List<ProbeCase> Cases()
    {
        var vertexColor = new Vector4(0.1f, 0.25f, 0.7f, 0.9f);
        var detail = new Vector4(0.5f, 0.25f, 0.75f, 1f);
        var linear06 = Blender(StarfieldMergeOperator.Linear, 0.6f, 59);
        var contrast07 = Blender(StarfieldMergeOperator.PositionContrast, 0.7f, 59);
        return
        [
            // 0: the slot-order winner (layer 1 PositionContrast, layer 2 Linear); 1: the swapped control.
            new("slot-order", [L0, L1, L2], [contrast07, linear06], 3, Vector4.Zero, Vector4.One),
            new("slot-swapped", [L0, L1, L2], [linear06, contrast07], 3, Vector4.Zero, Vector4.One),
            new("character-combine", [L0, L1], [Blender(StarfieldMergeOperator.CharacterCombine, 0.5f, 63)], 2,
                Vector4.Zero, Vector4.One),
            new("skin", [L0, L1], [Blender(StarfieldMergeOperator.Skin, 0.5f, 63)], 2, Vector4.Zero, Vector4.One),
            new("additive", [L0, L1], [Blender(StarfieldMergeOperator.Additive, 1f, 63, intensity: 1.3f)], 2,
                Vector4.Zero, Vector4.One),
            new("linear-reoriented", [L0, L1], [Blender(StarfieldMergeOperator.Linear, 1f, 63, intensity: 1.3f)], 2,
                Vector4.Zero, Vector4.One),
            new("cap", [L0, L1, L2, L3, L4],
                [
                    Blender(StarfieldMergeOperator.Linear, 0.5f, 59), Blender(StarfieldMergeOperator.Linear, 0.4f, 59),
                    Blender(StarfieldMergeOperator.Linear, 0.3f, 59), Blender(StarfieldMergeOperator.Linear, 0.2f, 59)
                ], 7, Vector4.Zero, Vector4.One),
            new("vertex-green", [L0, L1],
                [Blender(StarfieldMergeOperator.PositionContrast, 0.9f, 59, 1u, p: 0.5f, c: 0.5f, vertexChannel: 1)], 2,
                vertexColor, Vector4.One),
            new("detail-vertex", [L0, L1], [Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 3u, vertexChannel: 2)], 2,
                vertexColor, detail),
            new("detail-mask", [L0, L1], [Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 2u)], 2, vertexColor,
                detail),
            new("contrast-reoriented", [L0, L1],
                [Blender(StarfieldMergeOperator.PositionContrast, 0.3f, 63, 1u, p: 0.7f, c: 0.3f, vertexChannel: 2)], 2,
                new Vector4(0.1f, 0.25f, 0.8f, 0.9f), Vector4.One),
            new("mode-6", [L0, L1], [Blender(StarfieldMergeOperator.Multiply, 0.5f, 63)], 2, Vector4.Zero, Vector4.One),
            new("mode-7", [L0, L1], [Blender(StarfieldMergeOperator.Overlay, 0.5f, 63)], 2, Vector4.Zero, Vector4.One),
            new("mode-8", [L0, L1], [Blender(StarfieldMergeOperator.LinearLight, 0.5f, 63)], 2, Vector4.Zero,
                Vector4.One),
            new("gating-normal", [L0, L1], [Blender(StarfieldMergeOperator.Linear, 0.5f, 6)], 2, Vector4.Zero,
                Vector4.One),
            new("skipped", [L0, L1], [null], 2, Vector4.Zero, Vector4.One),
            new("count-16", [L0, L1, L2], [linear06, contrast07], 16, Vector4.Zero, Vector4.One)
        ];
    }

    private static float[] TintInputs()
    {
        var inputs = new float[256];
        for (var b = 0; b < inputs.Length; b++)
        {
            inputs[b] = b / 255f;
        }

        return inputs;
    }

    private const string ComputeProbeSource = """
        #include "starfield_layer_stack.hlsli"

        StructuredBuffer<uint> Input : register(t0);
        RWStructuredBuffer<uint> Output : register(u0);

        float ReadFloat(uint index)
        {
            return asfloat(Input[index]);
        }

        [numthreads(64, 1, 1)]
        void main(uint3 id : SV_DispatchThreadID)
        {
            uint caseCount = Input[0];
            uint tintCount = Input[1];
            uint index = id.x;
            if (index < caseCount)
            {
                uint b = 2u + index * 81u;
                SfLayerInput layers[SF_LAYER_STACK_LAYERS];
                [unroll]
                for (uint l = 0u; l < 5u; ++l)
                {
                    uint o = b + l * 8u;
                    layers[l].color = float3(ReadFloat(o), ReadFloat(o + 1u), ReadFloat(o + 2u));
                    layers[l].normal = float2(ReadFloat(o + 3u), ReadFloat(o + 4u));
                    layers[l].roughness = ReadFloat(o + 5u);
                    layers[l].metalness = ReadFloat(o + 6u);
                    layers[l].occlusion = ReadFloat(o + 7u);
                }

                SfBlenderInput blenders[SF_LAYER_STACK_BLENDERS];
                [unroll]
                for (uint j = 0u; j < 4u; ++j)
                {
                    uint o = b + 40u + j * 8u;
                    blenders[j].op = Input[o];
                    blenders[j].flags = Input[o + 1u];
                    blenders[j].mask = ReadFloat(o + 2u);
                    blenders[j].intensity = ReadFloat(o + 3u);
                    blenders[j].channels = Input[o + 4u];
                    blenders[j].position = ReadFloat(o + 5u);
                    blenders[j].contrast = ReadFloat(o + 6u);
                    blenders[j].vertexChannel = Input[o + 7u];
                }

                uint t = b + 72u;
                float4 vc = float4(ReadFloat(t + 1u), ReadFloat(t + 2u), ReadFloat(t + 3u), ReadFloat(t + 4u));
                float4 detail = float4(ReadFloat(t + 5u), ReadFloat(t + 6u), ReadFloat(t + 7u), ReadFloat(t + 8u));
                SfMergeResult r = SfMergeLayers(layers, blenders, Input[t], vc, detail);
                uint w = index * 8u;
                Output[w] = asuint(r.color.x);
                Output[w + 1u] = asuint(r.color.y);
                Output[w + 2u] = asuint(r.color.z);
                Output[w + 3u] = asuint(r.normal.x);
                Output[w + 4u] = asuint(r.normal.y);
                Output[w + 5u] = asuint(r.roughness);
                Output[w + 6u] = asuint(r.metalness);
                Output[w + 7u] = asuint(r.occlusion);
            }

            if (index < tintCount)
            {
                Output[caseCount * 8u + index] = asuint(SfDecodeVertexTint(ReadFloat(2u + caseCount * 81u + index)));
            }
        }
        """;

    private static uint[] PackInputs(IReadOnlyList<ProbeCase> cases, float[] tints)
    {
        var words = new uint[HeaderWords + cases.Count * CaseWords + tints.Length];
        words[0] = (uint)cases.Count;
        words[1] = (uint)tints.Length;
        for (var i = 0; i < cases.Count; i++)
        {
            var probeCase = cases[i];
            var b = HeaderWords + i * CaseWords;
            for (var layer = 0; layer < 5; layer++)
            {
                var value = layer < probeCase.Layers.Length ? probeCase.Layers[layer] : default;
                var o = b + layer * 8;
                words[o] = Word(value.Color.X);
                words[o + 1] = Word(value.Color.Y);
                words[o + 2] = Word(value.Color.Z);
                words[o + 3] = Word(value.Normal.X);
                words[o + 4] = Word(value.Normal.Y);
                words[o + 5] = Word(value.Roughness);
                words[o + 6] = Word(value.Metalness);
                words[o + 7] = Word(value.Occlusion);
            }

            for (var slot = 0; slot < 4; slot++)
            {
                var present = slot < probeCase.Blenders.Length ? probeCase.Blenders[slot] : null;
                var blender = present ?? new StarfieldMergeBlenderInput(StarfieldMergeOperator.None, 0, 0, 0, 0, 0, 0, 0);
                var o = b + 40 + slot * 8;
                words[o] = (uint)blender.Operator;
                words[o + 1] = blender.Flags;
                words[o + 2] = Word(blender.Mask);
                words[o + 3] = Word(blender.Intensity);
                words[o + 4] = blender.Channels;
                words[o + 5] = Word(blender.Position);
                words[o + 6] = Word(blender.Contrast);
                words[o + 7] = (uint)(blender.VertexChannel & 3);
            }

            var t = b + 72;
            words[t] = (uint)probeCase.Count;
            words[t + 1] = Word(probeCase.VertexColor.X);
            words[t + 2] = Word(probeCase.VertexColor.Y);
            words[t + 3] = Word(probeCase.VertexColor.Z);
            words[t + 4] = Word(probeCase.VertexColor.W);
            words[t + 5] = Word(probeCase.Detail.X);
            words[t + 6] = Word(probeCase.Detail.Y);
            words[t + 7] = Word(probeCase.Detail.Z);
            words[t + 8] = Word(probeCase.Detail.W);
        }

        var tintBase = HeaderWords + cases.Count * CaseWords;
        for (var i = 0; i < tints.Length; i++)
        {
            words[tintBase + i] = Word(tints[i]);
        }

        return words;
    }

    private static uint Word(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    private static float[] Flatten(StarfieldMergeResult result)
    {
        return
        [
            result.Color.X, result.Color.Y, result.Color.Z, result.Normal.X, result.Normal.Y, result.Roughness,
            result.Metalness, result.Occlusion
        ];
    }

    private static StarfieldMergeBlenderInput Blender(
        StarfieldMergeOperator op,
        float mask,
        uint channels,
        uint flags = 0,
        float intensity = 1f,
        float p = 0.5f,
        float c = 1f,
        int vertexChannel = 0)
    {
        return new StarfieldMergeBlenderInput(op, flags, mask, intensity, channels, p, c, vertexChannel);
    }

    private sealed record ProbeCase(
        string Name,
        StarfieldMergeLayerInput[] Layers,
        StarfieldMergeBlenderInput?[] Blenders,
        int Count,
        Vector4 VertexColor,
        Vector4 Detail);
}
