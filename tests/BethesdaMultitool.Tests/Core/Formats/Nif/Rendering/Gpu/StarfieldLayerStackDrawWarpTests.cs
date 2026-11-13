using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Test 24 (SF-LAYERS Part B, opt-in): the executed <c>SfEvaluateStack</c> of <c>starfield_layer_stack_draw.hlsli</c>
///     over records written by <see cref="StarfieldLayerStackRecordTable.WriteRecord" /> against the CPU statement
///     (<see cref="StarfieldBlenderParameterMap" />'s tint and color-space mirrors, Part A's
///     <see cref="StarfieldLayerMergeRules" />), and the four conversion helpers against tests 39, 40 and 42's CPU
///     values. The sampling wrapper needs a pixel shader's derivatives and is pinned as text (test 34).
/// </summary>
/// <remarks>
///     Tolerances are Part A's (1e-5 color, 2e-5 normals) and 2e-6 for the conversions: Direct3D allows an approximate
///     divide and reciprocal square root, and pow is exp2(log2) on the GPU. Control: the winner's record with layers 1
///     and 2 swapped, run on WARP, differs from the CPU winner by more than 0.05, so a probe that ignored the record or
///     read the layers in another order fails.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldLayerStackDrawWarpTests
{
    private const float ColorTolerance = 1e-5f;
    private const float NormalTolerance = 2e-5f;
    private const float ConversionTolerance = 2e-6f;

    /// <summary>The Lerp tint with alpha 0 (CE2's default Color (1, 1, 1, 0)): the texel unchanged.</summary>
    private static readonly uint NeutralTint = StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(1f, 1f, 1f, 0f));

    /// <summary>
    ///     The evaluation, the record layout as the shader reads it, and the conversions equal the CPU on the vectors of
    ///     tests 4 to 15 and 39, 40, 42.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void SfEvaluateStack_EqualsTheCpuOnTheVectors()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var cases = Cases();
        var srgbPairs = Enumerable.Range(0, 256)
            .Select(b => (Stored: b / 255f, Linear: StarfieldBlenderParameterMap.SrgbToLinear(b / 255f)))
            .ToArray();
        uint[] colorWords = [0xFF808080u, 0xFFBF4080u, 0xFF000000u, 0xFFFFFFFFu, 0x80371F0Bu];
        uint[] normalWords = [0x0000CE32u, 0x00008081u, 0x00007F00u, 0u];

        var words = StarfieldLayerStackDrawWarpProbe.Run(
            cases.Select(item => item.Probe).ToArray(), srgbPairs, colorWords, normalWords);

        for (var i = 0; i < cases.Length; i++)
        {
            var expected = cases[i].Expected;
            for (var output = 0; output < StarfieldLayerStackDrawWarpProbe.CaseOutputWords; output++)
            {
                var word = words[i * StarfieldLayerStackDrawWarpProbe.CaseOutputWords + output];
                var actual = BitConverter.UInt32BitsToSingle(word);
                var tolerance = output < 3 ? ColorTolerance : NormalTolerance;
                Assert.True(
                    MathF.Abs(actual - expected[output]) <= tolerance,
                    $"case {cases[i].Name} output {output}: GPU {actual:R} CPU {expected[output]:R}");
            }
        }

        var winner = Array.FindIndex(cases, item => item.Name == "swap-winner");
        var control = Array.FindIndex(cases, item => item.Name == "swap-control");
        Assert.Contains(
            Enumerable.Range(0, StarfieldLayerStackDrawWarpProbe.CaseOutputWords),
            output => MathF.Abs(
                BitConverter.UInt32BitsToSingle(words[control * StarfieldLayerStackDrawWarpProbe.CaseOutputWords + output]) -
                cases[winner].Expected[output]) > 0.05f);

        var next = cases.Length * StarfieldLayerStackDrawWarpProbe.CaseOutputWords;
        foreach (var (stored, linear) in srgbPairs)
        {
            AssertClose(StarfieldBlenderParameterMap.SrgbToLinear(stored), words[next++], $"SfSrgbToLinear({stored:R})");
            AssertClose(StarfieldBlenderParameterMap.LinearToSrgb(linear), words[next++], $"SfLinearToSrgb({linear:R})");
        }

        foreach (var word in colorWords)
        {
            var bytes = StarfieldBlenderParameterMap.UnpackRgba8(word);
            AssertClose(StarfieldBlenderParameterMap.SrgbToLinear(bytes.X), words[next++], $"SfConstantColor({word:X8}).x");
            AssertClose(StarfieldBlenderParameterMap.SrgbToLinear(bytes.Y), words[next++], $"SfConstantColor({word:X8}).y");
            AssertClose(StarfieldBlenderParameterMap.SrgbToLinear(bytes.Z), words[next++], $"SfConstantColor({word:X8}).z");
        }

        foreach (var word in normalWords)
        {
            var normal = ConstantNormal(word);
            AssertClose(normal.X, words[next++], $"SfConstantNormal({word:X8}).x");
            AssertClose(normal.Y, words[next++], $"SfConstantNormal({word:X8}).y");
        }

        // Anchors from tests 39, 40 and 42 (the CPU values the GPU just matched).
        Assert.Equal(0.2158605f, StarfieldBlenderParameterMap.SrgbToLinear(128f / 255f), 6);
        Assert.Equal(new Vector2(50f / 127f, -50f / 127f), ConstantNormal(0x0000CE32u));
        Assert.Equal(new Vector2(-1f, -1f), ConstantNormal(0x00008081u));
        Assert.Equal(0.5f, cases[Array.FindIndex(cases, item => item.Name == "linear-mix")].Expected[0], 6);
    }

    /// <summary>
    ///     SF-LAYERS part-b2 test 11: the executed <c>SfStackCoordinate</c> equals
    ///     <see cref="StarfieldBlenderParameterMap.LayerCoordinate" /> bit for bit on test 5's cases, transform (2, 4,
    ///     0.125, -0.5): channel Two over uv (0.25, 0.75) and over (0.9, 0.1) both give (0.125, 3.5), the first set gives
    ///     (0.625, 2.5). A fourth case, uv x 0x3C24A9CF through scale 7 and offset -0.3, rounds the product before the
    ///     add (0xBE6B28EA; a fused multiply-add gives 0xBE6B28E9). Near misses: a helper that ignored the bit (the
    ///     false case's bits equal the true case's) and one that kept uv on Two (the second true case differs from the
    ///     first). The fourth case pins the unfused rounding the helper's <c>precise</c> asks for; whether it also
    ///     catches a helper WITHOUT <c>precise</c> is not measured (review D3): that holds only if FXC contracts the
    ///     expression into <c>mad</c> and WARP rounds that <c>mad</c> once, and D3D allows either rounding.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void SfStackCoordinate_EqualsTheCpu()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var transform = new Vector4(2f, 4f, 0.125f, -0.5f);
        StarfieldLayerStackCoordinateProbeCase[] cases =
        [
            new(new Vector2(0.25f, 0.75f), transform, true),
            new(new Vector2(0.25f, 0.75f), transform, false),
            new(new Vector2(0.9f, 0.1f), transform, true),
            new(new Vector2(BitConverter.UInt32BitsToSingle(0x3C24A9CFu), 0.75f), new Vector4(7f, 4f, -0.3f, -0.5f),
                false)
        ];

        var words = StarfieldLayerStackCoordinateWarpProbe.Run(cases);

        Assert.Equal(cases.Length * StarfieldLayerStackCoordinateWarpProbe.CaseOutputWords, words.Length);
        for (var i = 0; i < cases.Length; i++)
        {
            var expected = StarfieldBlenderParameterMap.LayerCoordinate(
                cases[i].Uv, cases[i].Transform, cases[i].SamplesSecondUv);
            Assert.Equal(BitConverter.SingleToUInt32Bits(expected.X), words[i * 2]);
            Assert.Equal(BitConverter.SingleToUInt32Bits(expected.Y), words[i * 2 + 1]);
        }

        // The literals, written independently of LayerCoordinate (float32 per operation).
        Assert.Equal(
            new uint[]
            {
                0x3E000000u, 0x40600000u, 0x3F200000u, 0x40200000u, 0x3E000000u, 0x40600000u, 0xBE6B28EAu, 0x40200000u
            },
            words);
        Assert.NotEqual(words[0], words[2]);
        Assert.NotEqual(0xBE6B28E9u, words[6]);
    }

    private static void AssertClose(float expected, uint actualWord, string what)
    {
        var actual = BitConverter.UInt32BitsToSingle(actualWord);
        Assert.True(MathF.Abs(actual - expected) <= ConversionTolerance, $"{what}: GPU {actual:R} CPU {expected:R}");
    }

    /// <summary>The CPU reading of a constant normal: each signed byte / 127, clamped to -1 (B9, B16).</summary>
    private static Vector2 ConstantNormal(uint snorm2)
    {
        return new Vector2(
            MathF.Max((sbyte)(byte)snorm2 / 127f, -1f),
            MathF.Max((sbyte)(byte)(snorm2 >> 8) / 127f, -1f));
    }

    private static ProbeCase[] Cases()
    {
        var gray02 = new Vector4(0.2f, 0.2f, 0.2f, 1f);
        var gray08 = new Vector4(0.8f, 0.8f, 0.8f, 1f);
        var flatSample = new Vector4(0.5f, 0.5f, 1f, 1f);
        var baseSample = new Vector4(0.6f, 0.4f, 1f, 1f);
        var layerSample = new Vector4(0.3f, 0.7f, 1f, 1f);
        var vertex = new Vector4(0.4f, 0.6f, 0.2f, 0.9f);
        var none = GpuNormalDecodeMode.None;

        var swapLayers = new[]
        {
            Layer(NeutralTint, lerp: true),
            Layer(StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(1f, 0.2f, 0.2f, 1f)), lerp: false),
            Layer(StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(0.2f, 0.2f, 1f, 0.8f)), lerp: true)
        };
        var swapBlenders = new[] { Linear(0.3f, 59), Linear(0.6f, 59) };
        Vector4[] swapColors = [gray02, new(0.9f, 0.1f, 0.1f, 1f), new(0.1f, 0.9f, 0.1f, 1f)];
        Vector4[] swapNormals = [baseSample, layerSample, flatSample];

        return
        [
            // Test 4: Height mapped to Linear, intensity 0.5, mask 1: 0.2 and 0.8 merge to 0.5.
            Case("height-linear", [Layer(NeutralTint, true), Layer(NeutralTint, true)],
                [StarfieldBlenderParameterMap.MapBlender(Blender(StarfieldLayerBlendMode.Height, intensity: 0.5f))],
                [gray02, gray08], [baseSample, layerSample], [1f], Vector4.Zero, [none, none]),

            // Test 5: an all-unauthored blender takes the root values (channels 63: the reoriented normal blend).
            Case("root-values", [Layer(NeutralTint, true), Layer(NeutralTint, true)],
                [StarfieldBlenderParameterMap.RootDescriptor], [gray02, gray08], [baseSample, layerSample], [1f],
                Vector4.Zero, [none, none]),

            // Test 6: Linear 0.7 with an absent (white) mask: 0.62.
            Case("absent-mask", [Layer(NeutralTint, true), Layer(NeutralTint, true)], [Linear(0.7f, 59)],
                [gray02, gray08], [baseSample, layerSample], [1f], Vector4.Zero, [none, none]),

            // Test 7: the gap descriptor (Additive, vertex-color flag, channels 0x3B) weighted by the vertex red.
            Case("gap", [Layer(NeutralTint, true), Layer(NeutralTint, true)], [StarfieldBlenderParameterMap.GapDescriptor],
                [gray02, new Vector4(0.3f, 0.5f, 0.1f, 1f)], [baseSample, layerSample], [1f], vertex, [none, none]),

            // Test 8: three layers, descriptor 1 the gap descriptor.
            Case("three-layers", [Layer(NeutralTint, true), Layer(NeutralTint, true), Layer(NeutralTint, true)],
                [Linear(0.6f, 59), StarfieldBlenderParameterMap.GapDescriptor],
                [gray02, gray08, new Vector4(0.5f, 0.1f, 0.9f, 1f)], [baseSample, layerSample, flatSample], [0.5f, 1f],
                vertex, [none, none, none]),

            // Test 10 and B9: normal intensities 0.5 and 1 over BC5 UNORM (mode 1) and BC5 SNORM (mode 2) samples.
            Case("normal-intensity",
                [Layer(NeutralTint, true, intensity: 0.5f), Layer(NeutralTint, true, intensity: 1f)],
                [Linear(0.8f, StarfieldLayerMergeRules.NormalChannel)], [gray02, gray08],
                [new Vector4(0.7f, 0.25f, 0f, 1f), new Vector4(0.3f, -0.5f, 0f, 1f)], [1f], Vector4.Zero,
                [GpuNormalDecodeMode.Bc5ReconstructZ, GpuNormalDecodeMode.Bc5SignedReconstructZ]),

            // Test 11: the CPU tint rule's bytes as the shader reads them, Lerp on layer 1 and Multiply on the base.
            Case("constant-tint",
                [
                    Layer(StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(0.5f, 0.5f, 0.5f, 1f)), false),
                    Layer(StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(0.5f, 0.23408f, 0.04045f, 0.5f)), true)
                ],
                [Linear(0.5f, 59)], [new Vector4(0.2140411f, 0.6f, 0.9f, 1f), gray08], [baseSample, layerSample], [1f],
                Vector4.Zero, [none, none]),

            // Test 12: layer 1's tint is the vertex color, decoded by C11 (byte 128 and others), Multiply.
            Case("vertex-tint", [Layer(NeutralTint, true), Layer(0u, false, fromVertex: true)], [Linear(0.9f, 59)],
                [gray02, gray08], [baseSample, layerSample], [1f], new Vector4(128f / 255f, 64f / 255f, 200f / 255f, 0.75f),
                [none, none]),

            // B16: layer 1's color is the black constant (linear 0), its normal the SNORM constant (50, -50) / 127, the
            // mask the replacement's red byte 128 / 255; PositionContrast on the vertex green.
            Case("constants",
                [
                    Layer(NeutralTint, true),
                    Layer(NeutralTint, true, colorConstant: 0xFF000000u, normalConstant: 0x0000CE32u)
                ],
                [
                    new StarfieldMergeBlenderInput(
                        StarfieldMergeOperator.PositionContrast, 1u, 128f / 255f, 0.9f, 63u, 0.5f, 0.5f, 1)
                ],
                [gray02, Vector4.Zero], [baseSample, new Vector4(50f / 127f, -50f / 127f, 0f, 0f)], [128f / 255f],
                vertex, [none, none]),

            // Four layers through Linear, PositionContrast and Additive with partial masks.
            Case("four-layers",
                [Layer(NeutralTint, true), Layer(NeutralTint, true), Layer(NeutralTint, true), Layer(NeutralTint, true)],
                [
                    Linear(0.5f, 59),
                    new StarfieldMergeBlenderInput(StarfieldMergeOperator.PositionContrast, 0u, 1f, 0.8f, 59u, 0.4f, 0.6f, 0),
                    new StarfieldMergeBlenderInput(StarfieldMergeOperator.Additive, 1u, 1f, 0.5f, 59u, 0f, 0f, 2)
                ],
                [gray02, gray08, new Vector4(0.5f, 0.1f, 0.9f, 1f), new Vector4(0.05f, 0.3f, 0.6f, 1f)],
                [baseSample, layerSample, flatSample, new Vector4(0.45f, 0.55f, 1f, 1f)], [0.3f, 0.7f, 0.9f], vertex,
                [none, none, none, none]),

            // Test 42: a 50% Linear mix of black and white in linear light is 0.5 (0.735 once re-encoded).
            Case("linear-mix", [Layer(NeutralTint, true), Layer(NeutralTint, true)], [Linear(0.5f, 59)],
                [new Vector4(0f, 0f, 0f, 1f), new Vector4(1f, 1f, 1f, 1f)], [flatSample, flatSample], [1f], Vector4.Zero,
                [none, none]),

            // The control pair: the same inputs with layers 1 and 2's records swapped.
            Case("swap-winner", swapLayers, swapBlenders, swapColors, swapNormals, [1f, 1f], vertex, [none, none, none]),
            Case("swap-control", [swapLayers[0], swapLayers[2], swapLayers[1]], swapBlenders, swapColors, swapNormals,
                [1f, 1f], vertex, [none, none, none])
        ];
    }

    /// <summary>
    ///     One case: the record <see cref="StarfieldLayerStackRecordTable.WriteRecord" /> writes for the draw (every
    ///     slot a path unless a constant is given; the indices do not matter to the evaluation) and the CPU's six values.
    /// </summary>
    private static ProbeCase Case(
        string name,
        StarfieldDrawLayer[] layers,
        StarfieldMergeBlenderInput[] inputs,
        Vector4[] colors,
        Vector4[] normals,
        float[] masks,
        Vector4 vertexColor,
        GpuNormalDecodeMode[] decode)
    {
        var n = layers.Length;
        var blenders = inputs
            .Select(input => new StarfieldDrawBlender(input, default, null, new Vector4(1f, 1f, 0f, 0f), false))
            .ToArray();
        var draw = new StarfieldLayerStackDraw(n, layers, blenders, []);
        var zeros = new uint[n - 1];
        var record = StarfieldLayerStackRecordTable.WriteRecord(
            draw, 1, 2, true, zeros, zeros, zeros, decode[0], decode.AsSpan(1), false, new bool[n - 1], new bool[n - 1]);

        var paddedColors = new Vector4[5];
        var paddedNormals = new Vector4[5];
        var paddedMasks = new float[4];
        colors.CopyTo(paddedColors, 0);
        normals.CopyTo(paddedNormals, 0);
        masks.CopyTo(paddedMasks, 0);
        return new ProbeCase(
            name,
            new StarfieldLayerStackDrawProbeCase(record, paddedColors, paddedNormals, paddedMasks, vertexColor),
            Expected(draw, colors, normals, masks, vertexColor, decode));
    }

    /// <summary>
    ///     The CPU statement of <c>SfEvaluateStack</c>: B10's tint (the bytes / 255, or C11 of the vertex color) through
    ///     <see cref="StarfieldBlenderParameterMap.ApplyTint" />, B9's normal decode times B11's intensity, Part A's merge
    ///     with each mask value, and B12's z.
    /// </summary>
    private static float[] Expected(
        StarfieldLayerStackDraw draw,
        Vector4[] colors,
        Vector4[] normals,
        float[] masks,
        Vector4 vertexColor,
        GpuNormalDecodeMode[] decode)
    {
        var n = draw.DrawnCount;
        var layers = new StarfieldMergeLayerInput[n];
        for (var i = 0; i < n; i++)
        {
            var layer = draw.Layers[i];
            var tint = layer.TintFromVertex
                ? new Vector4(
                    StarfieldLayerMergeRules.DecodeVertexTint(vertexColor.X),
                    StarfieldLayerMergeRules.DecodeVertexTint(vertexColor.Y),
                    StarfieldLayerMergeRules.DecodeVertexTint(vertexColor.Z),
                    vertexColor.W)
                : StarfieldBlenderParameterMap.UnpackRgba8(layer.TintRgba8);
            var color = StarfieldBlenderParameterMap.ApplyTint(
                new Vector3(colors[i].X, colors[i].Y, colors[i].Z), tint, layer.TintLerp);
            // B9: a constant or a BC5 SNORM sample is its xy as is; every other sample is xy x 2 - 1 (z dropped).
            var decoded = new Vector2(normals[i].X, normals[i].Y);
            if (!layer.NormalConstant.HasValue && decode[i] != GpuNormalDecodeMode.Bc5SignedReconstructZ)
            {
                decoded = new Vector2(UnormToSnorm(normals[i].X), UnormToSnorm(normals[i].Y));
            }

            var scaled = new Vector2(decoded.X * layer.NormalIntensity, decoded.Y * layer.NormalIntensity);
            layers[i] = new StarfieldMergeLayerInput(color, scaled, 0f, 0f, 0f);
        }

        var blenders = new StarfieldMergeBlenderInput?[n - 1];
        for (var j = 0; j < n - 1; j++)
        {
            blenders[j] = draw.Blenders[j].Input with { Mask = masks[j] };
        }

        var merged = StarfieldLayerMergeRules.Merge(layers, blenders, n, vertexColor);
        return
        [
            merged.Color.X, merged.Color.Y, merged.Color.Z, merged.Normal.X, merged.Normal.Y,
            StarfieldLayerMergeRules.ReconstructNormalZ(merged.Normal)
        ];
    }

    private static float UnormToSnorm(float value)
    {
        var doubled = value * 2f;
        return doubled - 1f;
    }

    private static StarfieldDrawLayer Layer(
        uint tintRgba8,
        bool lerp,
        bool fromVertex = false,
        float intensity = 1f,
        uint? colorConstant = null,
        uint? normalConstant = null)
    {
        return new StarfieldDrawLayer(
            colorConstant.HasValue ? default : new StarfieldMaterialSlot(@"textures\test\color.dds", null),
            normalConstant.HasValue ? default : new StarfieldMaterialSlot(@"textures\test\normal.dds", null),
            lerp,
            fromVertex,
            tintRgba8,
            intensity,
            new Vector4(1f, 1f, 0f, 0f),
            false,
            colorConstant,
            normalConstant);
    }

    private static StarfieldMergeBlenderInput Linear(float intensity, uint channels)
    {
        return new StarfieldMergeBlenderInput(StarfieldMergeOperator.Linear, 0u, 1f, intensity, channels, 0.5f, 1f, 0);
    }

    private static StarfieldStackBlender Blender(StarfieldLayerBlendMode mode, float intensity)
    {
        var floats = new float?[StarfieldLayerStack.BlenderFloatCount];
        floats[4] = intensity;
        var bools = new bool?[StarfieldLayerStack.BlenderBoolCount];
        bools[0] = true;
        bools[1] = true;
        bools[3] = false;
        return new StarfieldStackBlender(0, 200, mode, floats, bools, default, null, StarfieldMaterialUvStream.Identity);
    }

    private sealed record ProbeCase(string Name, StarfieldLayerStackDrawProbeCase Probe, float[] Expected);
}
