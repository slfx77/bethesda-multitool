using System.Numerics;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     One coordinate the probe places: the mesh UV0 as the shader receives it, a layer or mask transform as the record
///     holds it (h(scale.x), h(scale.y), h(offset.x), h(offset.y)) and the element's channel-Two bit.
/// </summary>
/// <param name="Uv">The raw mesh UV0.</param>
/// <param name="Transform">The record's transform (scale in xy, offset in zw).</param>
/// <param name="SamplesSecondUv">The layer flags bit 10 or blender word bit 5 (the element samples UV channel Two).</param>
internal sealed record StarfieldLayerStackCoordinateProbeCase(Vector2 Uv, Vector4 Transform, bool SamplesSecondUv);

/// <summary>
///     The cs_5_1 probe of <c>SfStackCoordinate</c> in <c>starfield_layer_stack_draw.hlsli</c>'s evaluation half
///     (SF-LAYERS part-b2, test 11): it defines <c>SF_LAYER_STACK_DRAW_EVALUATE_ONLY</c>, includes the production file
///     and writes the coordinate the helper returns for each uploaded case. The dispatch is Part A's
///     <see cref="StarfieldLayerStackWarpProbe" /> (one WARP device, one uploaded buffer, one UAV).
/// </summary>
/// <remarks>
///     Input words: [0] the case count, then per case seven words: uv x and y, the transform's four floats, and the
///     channel-Two bit (0 or 1). Output words: two per case (the placed x and y as float32 bits). Every input is
///     uploaded, never written into the source, so WARP executes the arithmetic (Part A's review finding S2).
/// </remarks>
internal static class StarfieldLayerStackCoordinateWarpProbe
{
    /// <summary>The input words of one case.</summary>
    internal const int CaseWords = 7;

    /// <summary>The output words of one case.</summary>
    internal const int CaseOutputWords = 2;

    private const int HeaderWords = 1;
    private const int GroupSize = 64;

    /// <summary>The probe's source: the production include under the evaluate-only guard.</summary>
    internal const string Source = """
        #define SF_LAYER_STACK_DRAW_EVALUATE_ONLY 1
        #include "starfield_layer_stack_draw.hlsli"

        StructuredBuffer<uint> Input : register(t0);
        RWStructuredBuffer<uint> Output : register(u0);

        [numthreads(64, 1, 1)]
        void main(uint3 id : SV_DispatchThreadID)
        {
            uint caseCount = Input[0];
            uint index = id.x;
            if (index < caseCount)
            {
                uint o = 1u + index * 7u;
                float2 meshUv = float2(asfloat(Input[o]), asfloat(Input[o + 1u]));
                float4 recordTransform = float4(
                    asfloat(Input[o + 2u]), asfloat(Input[o + 3u]), asfloat(Input[o + 4u]), asfloat(Input[o + 5u]));
                float2 coordinate = SfStackCoordinate(meshUv, recordTransform, Input[o + 6u] != 0u);
                Output[index * 2u] = asuint(coordinate.x);
                Output[index * 2u + 1u] = asuint(coordinate.y);
            }
        }
        """;

    /// <summary>Uploads the cases, dispatches once on WARP and returns every output word.</summary>
    internal static uint[] Run(IReadOnlyList<StarfieldLayerStackCoordinateProbeCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);
        if (cases.Count == 0)
        {
            throw new ArgumentException("The probe needs at least one case.", nameof(cases));
        }

        var inputs = Pack(cases);
        using var probe = new StarfieldLayerStackWarpProbe(
            Source, inputs, cases.Count * CaseOutputWords, (cases.Count + GroupSize - 1) / GroupSize);
        return probe.Capture();
    }

    /// <summary>The input words, in the layout the remarks give.</summary>
    internal static uint[] Pack(IReadOnlyList<StarfieldLayerStackCoordinateProbeCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);
        var words = new uint[HeaderWords + cases.Count * CaseWords];
        words[0] = (uint)cases.Count;
        for (var i = 0; i < cases.Count; i++)
        {
            var probeCase = cases[i];
            var o = HeaderWords + i * CaseWords;
            words[o] = BitConverter.SingleToUInt32Bits(probeCase.Uv.X);
            words[o + 1] = BitConverter.SingleToUInt32Bits(probeCase.Uv.Y);
            words[o + 2] = BitConverter.SingleToUInt32Bits(probeCase.Transform.X);
            words[o + 3] = BitConverter.SingleToUInt32Bits(probeCase.Transform.Y);
            words[o + 4] = BitConverter.SingleToUInt32Bits(probeCase.Transform.Z);
            words[o + 5] = BitConverter.SingleToUInt32Bits(probeCase.Transform.W);
            words[o + 6] = probeCase.SamplesSecondUv ? 1u : 0u;
        }

        return words;
    }
}
