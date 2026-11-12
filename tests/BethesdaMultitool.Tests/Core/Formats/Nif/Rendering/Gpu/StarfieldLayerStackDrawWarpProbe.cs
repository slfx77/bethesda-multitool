using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     One evaluation the draw probe runs: a stack record exactly as <c>StarfieldLayerStackRecordTable.WriteRecord</c>
///     wrote it, and the per-layer inputs <c>SfSampleStack</c> would pass <c>SfEvaluateStack</c> (linear colors, normal
///     samples or constant normals, mask values, the vertex color).
/// </summary>
/// <param name="Record">The record (its 112 words are uploaded in the C# layout).</param>
/// <param name="Colors">Five linear colors (layers past the count are read but not merged).</param>
/// <param name="Normals">Five normal inputs.</param>
/// <param name="Masks">Four mask values.</param>
/// <param name="VertexColor">The vertex color as the shader receives it.</param>
internal sealed record StarfieldLayerStackDrawProbeCase(
    StarfieldLayerStackRecordGpu Record,
    Vector4[] Colors,
    Vector4[] Normals,
    float[] Masks,
    Vector4 VertexColor);

/// <summary>
///     The cs_5_1 probe of <c>starfield_layer_stack_draw.hlsli</c>'s evaluation half (SF-LAYERS Part B, test 24): it
///     defines <c>SF_LAYER_STACK_DRAW_EVALUATE_ONLY</c>, includes the production file, rebuilds each record from the
///     uploaded words in the HLSL struct's field order and writes what <c>SfEvaluateStack</c>, <c>SfSrgbToLinear</c>,
///     <c>SfLinearToSrgb</c>, <c>SfConstantColor</c> and <c>SfConstantNormal</c> return. The dispatch is Part A's
///     <see cref="StarfieldLayerStackWarpProbe" /> (one WARP device, one uploaded buffer, one UAV).
/// </summary>
/// <remarks>
///     <para>
///         Input words: [0] case count, [1] sRGB pair count, [2] constant color count, [3] constant normal count; then
///         per case 160 words (the 112-word record, five colors and five normals of four floats, four masks, the vertex
///         color); then per sRGB pair two floats (a stored value for <c>SfSrgbToLinear</c>, a linear value for
///         <c>SfLinearToSrgb</c>); then the color words; then the normal words.
///     </para>
///     <para>
///         Output words: six per case (albedo xyz, normal xyz), two per sRGB pair, three per color word, two per normal
///         word, in that order. Every input is uploaded, never written into the source, so WARP executes the arithmetic
///         (Part A's review finding S2).
///     </para>
/// </remarks>
internal static class StarfieldLayerStackDrawWarpProbe
{
    /// <summary>The words of one record (448 bytes).</summary>
    internal const int RecordWords = StarfieldLayerStackRecordGpu.RecordBytes / 4;

    /// <summary>The input words of one case.</summary>
    internal const int CaseWords = RecordWords + 20 + 20 + 4 + 4;

    /// <summary>The output words of one case.</summary>
    internal const int CaseOutputWords = 6;

    private const int HeaderWords = 4;
    private const int GroupSize = 64;

    /// <summary>The probe's source: the production include under the evaluate-only guard.</summary>
    internal const string Source = """
        #define SF_LAYER_STACK_DRAW_EVALUATE_ONLY 1
        #include "starfield_layer_stack_draw.hlsli"

        StructuredBuffer<uint> Input : register(t0);
        RWStructuredBuffer<uint> Output : register(u0);

        float ReadFloat(uint index)
        {
            return asfloat(Input[index]);
        }

        float4 ReadFloat4(uint index)
        {
            return float4(ReadFloat(index), ReadFloat(index + 1u), ReadFloat(index + 2u), ReadFloat(index + 3u));
        }

        // The HLSL struct's field order over the C# record's words: a layout that disagreed reads the wrong fields.
        SfStackRecordGpu ReadRecord(uint o)
        {
            SfStackRecordGpu r;
            r.count = Input[o];
            r.pad0 = Input[o + 1u];
            r.pad1 = Input[o + 2u];
            r.pad2 = Input[o + 3u];
            [unroll]
            for (uint l = 0u; l < 5u; ++l)
            {
                uint p = o + 4u + l * 12u;
                r.layers[l].colorIndex = Input[p];
                r.layers[l].normalIndex = Input[p + 1u];
                r.layers[l].flags = Input[p + 2u];
                r.layers[l].normalIntensity = ReadFloat(p + 3u);
                r.layers[l].tint = ReadFloat4(p + 4u);
                r.layers[l].uvTransform = ReadFloat4(p + 8u);
            }

            [unroll]
            for (uint b = 0u; b < 4u; ++b)
            {
                uint q = o + 64u + b * 12u;
                r.blenders[b].op = Input[q];
                r.blenders[b].flags = Input[q + 1u];
                r.blenders[b].maskIndex = Input[q + 2u];
                r.blenders[b].intensity = ReadFloat(q + 3u);
                r.blenders[b].channels = Input[q + 4u];
                r.blenders[b].position = ReadFloat(q + 5u);
                r.blenders[b].contrast = ReadFloat(q + 6u);
                r.blenders[b].word = Input[q + 7u];
                r.blenders[b].maskUvTransform = ReadFloat4(q + 8u);
            }

            return r;
        }

        [numthreads(64, 1, 1)]
        void main(uint3 id : SV_DispatchThreadID)
        {
            uint caseCount = Input[0];
            uint srgbCount = Input[1];
            uint colorCount = Input[2];
            uint normalCount = Input[3];
            uint index = id.x;
            if (index < caseCount)
            {
                uint o = 4u + index * 160u;
                SfStackRecordGpu r = ReadRecord(o);
                float4 colors[5];
                float4 normals[5];
                float masks[4];
                [unroll]
                for (uint l = 0u; l < 5u; ++l)
                {
                    colors[l] = ReadFloat4(o + 112u + l * 4u);
                    normals[l] = ReadFloat4(o + 132u + l * 4u);
                }

                [unroll]
                for (uint m = 0u; m < 4u; ++m)
                {
                    masks[m] = ReadFloat(o + 152u + m);
                }

                SfStackResult result = SfEvaluateStack(r, colors, normals, masks, ReadFloat4(o + 156u));
                uint w = index * 6u;
                Output[w] = asuint(result.albedo.x);
                Output[w + 1u] = asuint(result.albedo.y);
                Output[w + 2u] = asuint(result.albedo.z);
                Output[w + 3u] = asuint(result.normal.x);
                Output[w + 4u] = asuint(result.normal.y);
                Output[w + 5u] = asuint(result.normal.z);
            }

            uint srgbInput = 4u + caseCount * 160u;
            uint srgbOutput = caseCount * 6u;
            if (index < srgbCount)
            {
                Output[srgbOutput + index * 2u] = asuint(SfSrgbToLinear(ReadFloat(srgbInput + index * 2u).xxx).x);
                Output[srgbOutput + index * 2u + 1u] =
                    asuint(SfLinearToSrgb(ReadFloat(srgbInput + index * 2u + 1u).xxx).x);
            }

            uint colorInput = srgbInput + srgbCount * 2u;
            uint colorOutput = srgbOutput + srgbCount * 2u;
            if (index < colorCount)
            {
                float3 color = SfConstantColor(Input[colorInput + index]);
                Output[colorOutput + index * 3u] = asuint(color.x);
                Output[colorOutput + index * 3u + 1u] = asuint(color.y);
                Output[colorOutput + index * 3u + 2u] = asuint(color.z);
            }

            uint normalInput = colorInput + colorCount;
            uint normalOutput = colorOutput + colorCount * 3u;
            if (index < normalCount)
            {
                float2 normal = SfConstantNormal(Input[normalInput + index]);
                Output[normalOutput + index * 2u] = asuint(normal.x);
                Output[normalOutput + index * 2u + 1u] = asuint(normal.y);
            }
        }
        """;

    /// <summary>Uploads the inputs, dispatches once on WARP and returns every output word.</summary>
    internal static uint[] Run(
        IReadOnlyList<StarfieldLayerStackDrawProbeCase> cases,
        IReadOnlyList<(float Stored, float Linear)> srgbPairs,
        IReadOnlyList<uint> colorWords,
        IReadOnlyList<uint> normalWords)
    {
        var inputs = Pack(cases, srgbPairs, colorWords, normalWords);
        var outputs = cases.Count * CaseOutputWords + srgbPairs.Count * 2 + colorWords.Count * 3 + normalWords.Count * 2;
        var threads = Math.Max(Math.Max(cases.Count, srgbPairs.Count), Math.Max(colorWords.Count, normalWords.Count));
        using var probe = new StarfieldLayerStackWarpProbe(Source, inputs, outputs, (threads + GroupSize - 1) / GroupSize);
        return probe.Capture();
    }

    /// <summary>The input words, in the layout the remarks give.</summary>
    internal static uint[] Pack(
        IReadOnlyList<StarfieldLayerStackDrawProbeCase> cases,
        IReadOnlyList<(float Stored, float Linear)> srgbPairs,
        IReadOnlyList<uint> colorWords,
        IReadOnlyList<uint> normalWords)
    {
        var words = new uint[HeaderWords + cases.Count * CaseWords + srgbPairs.Count * 2 + colorWords.Count +
                             normalWords.Count];
        words[0] = (uint)cases.Count;
        words[1] = (uint)srgbPairs.Count;
        words[2] = (uint)colorWords.Count;
        words[3] = (uint)normalWords.Count;
        for (var i = 0; i < cases.Count; i++)
        {
            var probeCase = cases[i];
            var o = HeaderWords + i * CaseWords;
            var record = probeCase.Record;
            MemoryMarshal.Cast<StarfieldLayerStackRecordGpu, uint>(MemoryMarshal.CreateReadOnlySpan(ref record, 1))
                .CopyTo(words.AsSpan(o, RecordWords));
            for (var layer = 0; layer < 5; layer++)
            {
                WriteVector(words, o + RecordWords + layer * 4, probeCase.Colors[layer]);
                WriteVector(words, o + RecordWords + 20 + layer * 4, probeCase.Normals[layer]);
            }

            for (var mask = 0; mask < 4; mask++)
            {
                words[o + RecordWords + 40 + mask] = BitConverter.SingleToUInt32Bits(probeCase.Masks[mask]);
            }

            WriteVector(words, o + RecordWords + 44, probeCase.VertexColor);
        }

        var next = HeaderWords + cases.Count * CaseWords;
        foreach (var (stored, linear) in srgbPairs)
        {
            words[next++] = BitConverter.SingleToUInt32Bits(stored);
            words[next++] = BitConverter.SingleToUInt32Bits(linear);
        }

        foreach (var word in colorWords)
        {
            words[next++] = word;
        }

        foreach (var word in normalWords)
        {
            words[next++] = word;
        }

        return words;
    }

    private static void WriteVector(uint[] words, int offset, Vector4 value)
    {
        words[offset] = BitConverter.SingleToUInt32Bits(value.X);
        words[offset + 1] = BitConverter.SingleToUInt32Bits(value.Y);
        words[offset + 2] = BitConverter.SingleToUInt32Bits(value.Z);
        words[offset + 3] = BitConverter.SingleToUInt32Bits(value.W);
    }
}
