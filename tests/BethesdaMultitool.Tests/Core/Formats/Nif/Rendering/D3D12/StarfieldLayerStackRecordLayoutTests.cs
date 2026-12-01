using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using RecordGpu = BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.StarfieldLayerStackRecordGpu;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The Starfield layer-stack record (SF-LAYERS Part B, N2) against the HLSL that reads it (N4) and the root slot it
///     is bound to (item 21): tests 16, 17, 34 and 44. The layout is measured on the C# struct; the HLSL side is a
///     source contract, acceptable only because HLSL cannot run in the default suite and <c>SfSampleStack</c> needs a
///     pixel shader's derivatives (the WARP probe of test 24 runs the pure evaluation; StarfieldLayerStackDrawWarpTests).
/// </summary>
public sealed class StarfieldLayerStackRecordLayoutTests
{
    private const string IncludeName = "starfield_layer_stack_draw.hlsli";

    /// <summary>
    ///     Test 16: 448 bytes; u32 count and three u32 of padding, five 48-byte layers from 16, four 48-byte blenders
    ///     from 256, every field at N2's offset, by <c>Marshal</c> and by the managed layout
    ///     <c>MemoryMarshal.Write</c> uploads. Near miss (asserted): a 44-byte layer stride puts layer 1 at 60 and the
    ///     blenders at 236.
    /// </summary>
    [Fact]
    public void Record_Is448BytesWithTheDeclaredOffsets()
    {
        Assert.Equal(448, Marshal.SizeOf<RecordGpu>());
        Assert.Equal(448, Unsafe.SizeOf<RecordGpu>());
        Assert.Equal(48, Marshal.SizeOf<StarfieldLayerStackLayerGpu>());
        Assert.Equal(48, Marshal.SizeOf<StarfieldLayerStackBlenderGpu>());
        Assert.Equal(448, RecordGpu.RecordBytes);
        Assert.Equal(48, RecordGpu.EntryBytes);

        AssertOffsets<RecordGpu>(
            ("Count", 0), ("Pad0", 4), ("Pad1", 8), ("Pad2", 12),
            ("Layer0", 16), ("Layer1", 64), ("Layer2", 112), ("Layer3", 160), ("Layer4", 208),
            ("Blender0", 256), ("Blender1", 304), ("Blender2", 352), ("Blender3", 400));
        AssertOffsets<StarfieldLayerStackLayerGpu>(
            ("ColorIndex", 0), ("NormalIndex", 4), ("Flags", 8), ("NormalIntensity", 12), ("Tint", 16),
            ("UvTransform", 32));
        AssertOffsets<StarfieldLayerStackBlenderGpu>(
            ("Op", 0), ("Flags", 4), ("MaskIndex", 8), ("Intensity", 12), ("Channels", 16), ("Position", 20),
            ("Contrast", 24), ("Word", 28), ("MaskUvTransform", 32));
        Assert.NotEqual(60, (int)Marshal.OffsetOf<RecordGpu>("Layer1"));
        Assert.NotEqual(236, (int)Marshal.OffsetOf<RecordGpu>("Blender0"));

        // The managed layout is what the frame uploads: every layer's and blender's last float lands where N2 says.
        var record = new RecordGpu { Count = 0x11111111u };
        for (var i = 0; i < RecordGpu.MaxLayers; i++)
        {
            ref var layer = ref RecordGpu.Layer(ref record, i);
            layer.ColorIndex = 0xC0u + (uint)i;
            layer.UvTransform = new Vector4(0f, 0f, 0f, 10f + i);
        }

        for (var j = 0; j < RecordGpu.MaxBlenders; j++)
        {
            ref var blender = ref RecordGpu.Blender(ref record, j);
            blender.Op = 0xB0u + (uint)j;
            blender.MaskUvTransform = new Vector4(0f, 0f, 0f, 20f + j);
        }

        var bytes = new byte[RecordGpu.RecordBytes];
        MemoryMarshal.Write(bytes.AsSpan(), in record);
        Assert.Equal(0x11111111u, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
        for (var i = 0; i < RecordGpu.MaxLayers; i++)
        {
            Assert.Equal(0xC0u + (uint)i, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16 + i * 48)));
            Assert.Equal(10f + i, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(16 + i * 48 + 44)));
        }

        for (var j = 0; j < RecordGpu.MaxBlenders; j++)
        {
            Assert.Equal(0xB0u + (uint)j, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(256 + j * 48)));
            Assert.Equal(20f + j, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(256 + j * 48 + 44)));
        }
    }

    /// <summary>
    ///     Test 17 (source contract): the HLSL structs declare the C# fields in the same order with the same types
    ///     (uint, float, float4; the five layers and four blenders as arrays of SF_LAYER_STACK_LAYERS = 5 and
    ///     SF_LAYER_STACK_BLENDERS = 4); the buffer is <c>register(t11, space0)</c>; the root signature appends slot 13 as
    ///     a pixel root SRV at <c>new RootDescriptor1(11, 0)</c> after slot 12, renumbering nothing.
    /// </summary>
    [Fact]
    public void Hlsl_DeclaresTheRecordInFieldOrderAtSlotThirteen()
    {
        var source = SourceContract.ReadShaderSource(IncludeName);
        Assert.Equal(HlslFieldsOf<StarfieldLayerStackLayerGpu>(), StructBody(source, "SfStackLayerGpu"));
        Assert.Equal(HlslFieldsOf<StarfieldLayerStackBlenderGpu>(), StructBody(source, "SfStackBlenderGpu"));
        Assert.Equal(
            new[]
            {
                "uint count;", "uint pad0;", "uint pad1;", "uint pad2;",
                "SfStackLayerGpu layers[SF_LAYER_STACK_LAYERS];", "SfStackBlenderGpu blenders[SF_LAYER_STACK_BLENDERS];"
            },
            StructBody(source, "SfStackRecordGpu"));
        var recordFields = OrderedFields<RecordGpu>();
        Assert.Equal(new[] { "Count", "Pad0", "Pad1", "Pad2" }, recordFields.Take(4).Select(field => field.Name));
        Assert.Equal(
            Enumerable.Range(0, RecordGpu.MaxLayers).Select(i => "Layer" + i),
            recordFields.Skip(4).Take(RecordGpu.MaxLayers).Select(field => field.Name));
        Assert.Equal(
            Enumerable.Range(0, RecordGpu.MaxBlenders).Select(j => "Blender" + j),
            recordFields.Skip(4 + RecordGpu.MaxLayers).Select(field => field.Name));
        var partA = SourceContract.ReadShaderSource("starfield_layer_stack.hlsli");
        Assert.Contains($"#define SF_LAYER_STACK_LAYERS {RecordGpu.MaxLayers}", partA, StringComparison.Ordinal);
        Assert.Contains($"#define SF_LAYER_STACK_BLENDERS {RecordGpu.MaxBlenders}", partA, StringComparison.Ordinal);
        Assert.Contains("#include \"starfield_layer_stack.hlsli\"", source, StringComparison.Ordinal);
        Assert.Contains(
            "StructuredBuffer<SfStackRecordGpu> uStarfieldLayerStacks : register(t11, space0);", source,
            StringComparison.Ordinal);

        Assert.Equal(12, GpuRootSignature12.Slots.PointLightTilesSrv);
        Assert.Equal(13, GpuRootSignature12.Slots.StarfieldLayerStacksSrv);
        var rootSignature = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12",
            "GpuRootSignature12.cs");
        var parameter = SourceContract.Extract(
            rootSignature, "var starfieldLayerStacks = new RootParameter1(", ");");
        Assert.Contains("RootParameterType.ShaderResourceView", parameter, StringComparison.Ordinal);
        Assert.Contains("new RootDescriptor1(11, 0)", parameter, StringComparison.Ordinal);
        Assert.Contains("ShaderVisibility.Pixel", parameter, StringComparison.Ordinal);
        Assert.Contains("terrainCellGrid, pointLightTiles, starfieldLayerStacks", rootSignature, StringComparison.Ordinal);
        Assert.Contains("public const int StarfieldLayerStacksSrv = 13;", rootSignature, StringComparison.Ordinal);
        Assert.Contains("of which this signature now uses 26.", rootSignature, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(rootSignature, "new RootDescriptor1(11, 0)"));
    }

    /// <summary>
    ///     Test 34 (source contract): <c>SfSampleStack</c> loops over every layer from <c>0u</c> (layer 0 included) at
    ///     the record's own transform, samples color and normal through the two helpers with the layer's clamp bit, each
    ///     helper using <c>sClampUV</c> under clamp and its wrap sampler otherwise, samples each mask at its blender's
    ///     transform, takes the constant branches (flags bits 7 and 8, word bit 3), decodes only under flags bit 9 and
    ///     word bit 4, and re-encodes the returned albedo. Near misses (asserted on mutated copies, each of which the same
    ///     contract rejects): the loop from <c>1u</c>, a layer sample at the bare <c>uv</c>, a clamp branch that uses
    ///     <c>sDiffuse</c>, the color or mask decode applied unconditionally, the re-encode missing.
    /// </summary>
    [Fact]
    public void SampleStack_UsesEachLayersRecordTransformAndClampSampler()
    {
        var source = SourceContract.ReadShaderSource(IncludeName);
        AssertSampleStackContract(source);

        var mutations = new (string Name, string From, string To)[]
        {
            ("loop from 1u", "for (uint i = 0u; i < count; ++i)", "for (uint i = 1u; i < count; ++i)"),
            ("bare uv", "SfSampleLayerColor(r.layers[i].colorIndex, layerUv, clamp)",
                "SfSampleLayerColor(r.layers[i].colorIndex, uv, clamp)"),
            ("color decode unconditional",
                "(r.layers[i].flags & 512u) != 0u ? SfSrgbToLinear(colorSample.rgb) : colorSample.rgb",
                "SfSrgbToLinear(colorSample.rgb)"),
            ("mask decode unconditional", "(r.blenders[j].word & 16u) != 0u ? SfSrgbToLinear(maskRed.xxx).x : maskRed",
                "SfSrgbToLinear(maskRed.xxx).x"),
            ("re-encode missing", "result.albedo = SfLinearToSrgb(result.albedo);", "result.albedo = result.albedo;"),
            // part-b2 test 12: a call that ignores the channel-Two bit.
            ("layer channel Two ignored",
                "SfStackCoordinate(uv, r.layers[i].uvTransform, (r.layers[i].flags & 1024u) != 0u)",
                "SfStackCoordinate(uv, r.layers[i].uvTransform, false)"),
            ("mask channel Two ignored",
                "SfStackCoordinate(uv, r.blenders[j].maskUvTransform, (r.blenders[j].word & 32u) != 0u)",
                "SfStackCoordinate(uv, r.blenders[j].maskUvTransform, false)")
        };
        foreach (var (name, from, to) in mutations)
        {
            Assert.Equal(1, SourceContract.CountOccurrences(source, from));
            var mutated = source.Replace(from, to, StringComparison.Ordinal);
            Assert.NotEqual(source, mutated);
            var rejected = Record.Exception(() => AssertSampleStackContract(mutated));
            Assert.True(rejected is not null, $"The contract accepted the near miss: {name}.");
        }

        // The color helper's clamp branch using the wrap sampler (the first sClampUV in the file is the color helper's).
        var clampIndex = source.IndexOf(".Sample(sClampUV, uv)", StringComparison.Ordinal);
        Assert.True(clampIndex >= 0);
        Assert.True(clampIndex < source.IndexOf("float4 SfSampleLayerNormal(", StringComparison.Ordinal));
        var wrongSampler = string.Concat(
            source.AsSpan(0, clampIndex), ".Sample(sDiffuse, uv)", source.AsSpan(clampIndex + ".Sample(sClampUV, uv)".Length));
        Assert.ThrowsAny<Exception>(() => AssertSampleStackContract(wrongSampler));
    }

    /// <summary>
    ///     Test 44: the record stays 448 bytes and the C# flag constants and the HLSL agree: layer bits 0, 1, 2, 4..5,
    ///     6, 7, 8, 9 and blender word bits 0..1, 2, 3, 4 hold N2's values, layer bit 10 and blender bit 5 the channel-Two
    ///     switches (part-b2 test 12), and every place the include tests one tests that constant (the HLSL text is built
    ///     from the C# value). Near miss (asserted): the mask-constant branch
    ///     reads the texel's byte 0, never "white", so a nonwhite constant (0xFFBF4080) reaches the shader as 128 / 255:
    ///     the record carries the word under bit 3, and the include holds no <c>masks[j] = 1.0</c>.
    /// </summary>
    [Fact]
    public void Flags_AgreeBetweenTheRecordAndTheShader()
    {
        Assert.Equal(448, Marshal.SizeOf<RecordGpu>());
        Assert.Equal(1u << 0, RecordGpu.LayerTintLerp);
        Assert.Equal(1u << 1, RecordGpu.LayerTintFromVertex);
        Assert.Equal(1u << 2, RecordGpu.LayerClamp);
        Assert.Equal(4, RecordGpu.LayerNormalDecodeShift);
        Assert.Equal(0x30u, RecordGpu.LayerNormalDecodeMask);
        Assert.Equal(1u << 6, RecordGpu.LayerHasNormal);
        Assert.Equal(1u << 7, RecordGpu.LayerColorConstant);
        Assert.Equal(1u << 8, RecordGpu.LayerNormalConstant);
        Assert.Equal(1u << 9, RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(1u << 10, RecordGpu.LayerSamplesSecondUv);
        Assert.Equal(3u, RecordGpu.BlenderVertexChannelMask);
        Assert.Equal(1u << 2, RecordGpu.BlenderClamp);
        Assert.Equal(1u << 3, RecordGpu.BlenderMaskConstant);
        Assert.Equal(1u << 4, RecordGpu.BlenderMaskStoredSrgb);
        Assert.Equal(1u << 5, RecordGpu.BlenderSamplesSecondUv);

        var source = SourceContract.ReadShaderSource(IncludeName);
        var decode = SourceContract.Extract(source, "float2 SfDecodeLayerNormal(", "SfStackResult SfEvaluateStack(");
        SourceContract.AssertOrder(decode,
            $"if ((flags & {RecordGpu.LayerNormalConstant}u) != 0u)",
            "return n.xy;",
            $"if ((flags & {RecordGpu.LayerHasNormal}u) == 0u)",
            "return float2(0.0, 0.0);",
            $"if (((flags >> {RecordGpu.LayerNormalDecodeShift}u) & 3u) == {(uint)GpuNormalDecodeMode.Bc5SignedReconstructZ}u)",
            "return n.xy;",
            "precise float2 signedNormal = n.xy * 2.0 - 1.0;");
        var evaluate = SourceContract.Extract(
            source, "SfStackResult SfEvaluateStack(", "#ifndef SF_LAYER_STACK_DRAW_EVALUATE_ONLY");
        SourceContract.AssertOrder(evaluate,
            $"if ((layer.flags & {RecordGpu.LayerTintFromVertex}u) != 0u)",
            "tint = float4(SfDecodeVertexTint(vc.x), SfDecodeVertexTint(vc.y), SfDecodeVertexTint(vc.z), vc.w);",
            $"layers[l].color = SfApplyLayerTint(colors[l].rgb, tint, (layer.flags & {RecordGpu.LayerTintLerp}u) != 0u);",
            "SfDecodeLayerNormal(layer.flags, normals[l]) * layer.normalIntensity;",
            "blenders[b].mask = masks[b];",
            $"blenders[b].vertexChannel = r.blenders[b].word & {RecordGpu.BlenderVertexChannelMask}u;",
            "SfMergeLayers(layers, blenders, r.count, vc, float4(1.0, 1.0, 1.0, 1.0));",
            "result.normal = float3(merged.normal, SfReconstructNormalZ(merged.normal));");
        AssertSampleStackContract(source);
        Assert.DoesNotContain("masks[j] = 1.0", source, StringComparison.Ordinal);

        var draw = new StarfieldLayerStackDraw(
            2,
            [Layer(), Layer()],
            [
                new StarfieldDrawBlender(
                    StarfieldBlenderParameterMap.RootDescriptor with { Mask = 128f / 255f },
                    new StarfieldMaterialSlot(null, 0xFFBF4080u),
                    0xFFBF4080u,
                    new Vector4(1f, 1f, 0f, 0f),
                    false)
            ],
            []);
        var record = StarfieldLayerStackRecordTable.WriteRecord(
            draw, 1, 2, true, [3u], [4u], [5u], GpuNormalDecodeMode.None, [GpuNormalDecodeMode.None], false, [false],
            [true]);
        Assert.Equal(0xFFBF4080u, record.Blender0.MaskIndex);
        Assert.Equal(RecordGpu.BlenderMaskConstant, record.Blender0.Word & RecordGpu.BlenderMaskConstant);
        Assert.Equal(0u, record.Blender0.Word & RecordGpu.BlenderMaskStoredSrgb);
        Assert.Equal(0x80u, record.Blender0.MaskIndex & 255u);
        Assert.NotEqual(0xFFFFFFFFu, record.Blender0.MaskIndex);
    }

    private static StarfieldDrawLayer Layer()
    {
        return new StarfieldDrawLayer(
            new StarfieldMaterialSlot(@"textures\test\color.dds", null),
            new StarfieldMaterialSlot(@"textures\test\normal.dds", null),
            true,
            false,
            0x00FFFFFFu,
            1f,
            new Vector4(1f, 1f, 0f, 0f),
            false,
            null,
            null);
    }

    /// <summary>Every pin of test 34 over one copy of the include (the real file or a mutated one).</summary>
    private static void AssertSampleStackContract(string source)
    {
        var color = SourceContract.Extract(source, "float4 SfSampleLayerColor(uint slot, float2 uv, bool clamp)",
            "float4 SfSampleLayerNormal(");
        SourceContract.AssertOrder(color,
            "if (clamp)",
            "return textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv);",
            "return textures[NonUniformResourceIndex(slot)].Sample(sDiffuse, uv);");
        Assert.DoesNotContain("sNormalMap", color, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(color, "sClampUV"));

        var normal = SourceContract.Extract(source, "float4 SfSampleLayerNormal(uint slot, float2 uv, bool clamp)",
            "SfStackResult SfSampleStack(");
        SourceContract.AssertOrder(normal,
            "if (clamp)",
            "return textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv);",
            "return textures[NonUniformResourceIndex(slot)].Sample(sNormalMap, uv);");
        Assert.DoesNotContain("sDiffuse", normal, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(normal, "sClampUV"));

        var body = SourceContract.Extract(source, "SfStackResult SfSampleStack(uint index, float2 uv, float4 vc)", "#endif");
        SourceContract.AssertOrder(body,
            "SfStackRecordGpu r = uStarfieldLayerStacks[index];",
            "for (uint i = 0u; i < count; ++i)",
            "float2 layerUv = SfStackCoordinate(uv, r.layers[i].uvTransform, " +
            $"(r.layers[i].flags & {RecordGpu.LayerSamplesSecondUv}u) != 0u);",
            $"bool clamp = (r.layers[i].flags & {RecordGpu.LayerClamp}u) != 0u;",
            $"if ((r.layers[i].flags & {RecordGpu.LayerColorConstant}u) != 0u)",
            "colors[i] = float4(SfConstantColor(r.layers[i].colorIndex), 1.0);",
            "float4 colorSample = SfSampleLayerColor(r.layers[i].colorIndex, layerUv, clamp);",
            $"float3 linearColor = (r.layers[i].flags & {RecordGpu.LayerColorStoredSrgb}u) != 0u ? " +
            "SfSrgbToLinear(colorSample.rgb) : colorSample.rgb;",
            $"if ((r.layers[i].flags & {RecordGpu.LayerNormalConstant}u) != 0u)",
            "normals[i] = float4(SfConstantNormal(r.layers[i].normalIndex), 0.0, 0.0);",
            $"else if ((r.layers[i].flags & {RecordGpu.LayerHasNormal}u) != 0u)",
            "normals[i] = SfSampleLayerNormal(r.layers[i].normalIndex, layerUv, clamp);",
            "for (uint j = 0u; j + 1u < count; ++j)",
            $"if ((r.blenders[j].word & {RecordGpu.BlenderMaskConstant}u) != 0u)",
            "masks[j] = (float)(r.blenders[j].maskIndex & 255u) / 255.0;",
            "float2 maskUv = SfStackCoordinate(uv, r.blenders[j].maskUvTransform, " +
            $"(r.blenders[j].word & {RecordGpu.BlenderSamplesSecondUv}u) != 0u);",
            "float maskRed = SfSampleLayerColor(r.blenders[j].maskIndex, maskUv, " +
            $"(r.blenders[j].word & {RecordGpu.BlenderClamp}u) != 0u).r;",
            $"masks[j] = (r.blenders[j].word & {RecordGpu.BlenderMaskStoredSrgb}u) != 0u ? " +
            "SfSrgbToLinear(maskRed.xxx).x : maskRed;",
            "SfStackResult result = SfEvaluateStack(r, colors, normals, masks, vc);",
            "result.albedo = SfLinearToSrgb(result.albedo);",
            "return result;");
        Assert.Equal(2, SourceContract.CountOccurrences(body, "SfSrgbToLinear("));
        Assert.Equal(1, SourceContract.CountOccurrences(body, "SfLinearToSrgb("));
        Assert.Equal(2, SourceContract.CountOccurrences(body, "SfSampleLayerColor("));
        Assert.Equal(1, SourceContract.CountOccurrences(body, "SfSampleLayerNormal("));
        Assert.DoesNotContain(".Sample(", body, StringComparison.Ordinal);
    }

    private static void AssertOffsets<T>(params (string Field, int Offset)[] expected) where T : struct
    {
        var fields = OrderedFields<T>();
        Assert.Equal(expected.Select(item => item.Field), fields.Select(field => field.Name));
        foreach (var (field, offset) in expected)
        {
            Assert.Equal(offset, (int)Marshal.OffsetOf<T>(field));
        }
    }

    private static FieldInfo[] OrderedFields<T>()
    {
        return typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .OrderBy(field => (long)Marshal.OffsetOf<T>(field.Name))
            .ToArray();
    }

    /// <summary>The HLSL declaration each C# field must have: its HLSL type and its name in lower camel case.</summary>
    private static string[] HlslFieldsOf<T>()
    {
        return OrderedFields<T>()
            .Select(field => $"{HlslType(field.FieldType)} {char.ToLowerInvariant(field.Name[0])}{field.Name[1..]};")
            .ToArray();
    }

    private static string HlslType(Type type)
    {
        if (type == typeof(uint))
        {
            return "uint";
        }

        if (type == typeof(float))
        {
            return "float";
        }

        Assert.Equal(typeof(Vector4), type);
        return "float4";
    }

    private static string[] StructBody(string source, string name)
    {
        var match = Regex.Match(source, @"struct " + name + @"\s*\{(?<body>[^}]*)\};");
        Assert.True(match.Success, $"struct {name} is not declared.");
        return match.Groups["body"].Value
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();
    }
}
