using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     DESIGN-2 test (o): the reference shader's own FO3/FNV hair text runs on WARP and is compared with
///     FalloutHairShadingReference within 1e-4, so an HLSL regression the C# mirror cannot see (swapped lobes, the tint
///     on the wrong lobe, a missing VC.g or NormalMap.a, a wrong shift sign) fails here. The probe extracts the hair tag,
///     the TES4/FO3 layer lerp, the tint lines and the -8 block from reference.frag.hlsl and runs them as one compute
///     dispatch (StarfieldLayerStackWarpProbe: one uploaded buffer, one UAV, no textures), with SampleFalloutHairAniso
///     replaced by the same analytic AnisoMap the C# reference's sampler delegate reads.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutHairShadingWarpTests
{
    private const int CaseWords = 42;
    private const int OutputWords = 6;
    private const float Tolerance = 1e-4f;
    private const float BumpRadius = 0.025f;

    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void ReferenceShaderHairMath_MatchesTheCpuReference()
    {
        GpuTestGuard.SkipUnlessEnabled();

        var cases = Cases();
        var words = Run(cases);

        for (var index = 0; index < cases.Length; index++)
        {
            var probe = cases[index];
            var albedo = new Vector3(Word(words, index, 0), Word(words, index, 1), Word(words, index, 2));
            var specular = new Vector3(Word(words, index, 3), Word(words, index, 4), Word(words, index, 5));
            AssertNear(ExpectedAlbedo(probe), albedo, $"case {index} albedo");
            AssertNear(ExpectedSpecular(probe, FalloutHairShadingReference.ShiftX), specular,
                $"case {index} specular");
        }

        // Near miss: in the case whose AnisoMap is 1 only near the shifted normal's coordinate, the reference with the
        // -0.05 shift moved to 0 is farther from the WARP output than the tolerance.
        var bumpIndex = Array.FindIndex(cases, static probe => probe.BumpAtShiftedLobe);
        var bumpSpecular = new Vector3(Word(words, bumpIndex, 3), Word(words, bumpIndex, 4), Word(words, bumpIndex, 5));
        Assert.True(Vector3.Distance(ExpectedSpecular(cases[bumpIndex], 0f), bumpSpecular) > Tolerance,
            "Moving the shift to 0 must change the bump case.");
        Assert.True(bumpSpecular.X > 0.1f, $"The bump case must light the tinted lobe, got {bumpSpecular}.");
    }

    /// <summary>The probe's HLSL: the production pieces, in production order, between the harness's lines.</summary>
    private static string Shader()
    {
        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var layerFlag = SourceContract.Extract(source, "bool HasOblivionHairLayer(float packedState)",
            "bool HasMaterialSpecularMap(");
        var layer = SourceContract.Extract(source, "    if (HasOblivionHairLayer(input.vTextureState.z))",
            "    // FO4/FO76 grayscale-to-palette");
        var tags = SourceContract.Extract(source, "    bool originalSkyrimHair =", "    if (starfieldConstantLerp)");
        var tint = SourceContract.Extract(source, "    else if (!originalSkyrimHair && !classicFalloutHair)",
            "    bool fnvActiveAdtBase =");
        var specular = SourceContract.Extract(source, "    if (input.vTextureState.w == -8.0", "    // FNV sun specular");
        return $$"""
            StructuredBuffer<uint> Inputs : register(t0);
            RWStructuredBuffer<uint> Outputs : register(u0);
            struct Surface {
                float4 vVertexColor;
                float4 vEffectTint;
                float4 vTextureState;
                float4 vRenderState;
                uint4 vTexIndices;
                float3 vTangent;
                float3 vBitangent;
                float3 vWorldNormal;
                float3 vWorldPos;
                float vSpecularLodFade;
            };
            static uint caseOffset;
            float ReadFloat(uint index) { return asfloat(Inputs[caseOffset + index]); }
            float3 ReadFloat3(uint index) {
                return float3(ReadFloat(index), ReadFloat(index + 1u), ReadFloat(index + 2u));
            }
            float4 ReadFloat4(uint index) { return float4(ReadFloat3(index), ReadFloat(index + 3u)); }
            // The LayerMap texel the extracted lerp samples through TexIndices.z.
            float4 SampleMaterialTexture(uint slot, float2 uv, float packedState) { return ReadFloat4(4u); }
            // The analytic AnisoMap alpha the C# reference's sampler delegate reads.
            float SampleFalloutHairAniso(uint slot, float2 uv) {
                if (ReadFloat(37u) < 0.5) { return saturate(0.2 + 0.5 * uv.x + 0.25 * uv.y); }
                float2 d = uv - float2(ReadFloat(38u), ReadFloat(39u));
                float r = ReadFloat(40u);
                return max(0.0, 1.0 - dot(d, d) / (r * r));
            }
            {{layerFlag}}
            [numthreads(1, 1, 1)]
            void main(uint3 id : SV_DispatchThreadID) {
                caseOffset = id.x * {{CaseWords}}u;
                Surface input = (Surface)0;
                // Vertex red and blue are set apart from 1 so a tint that reads them would show.
                input.vVertexColor = float4(0.2, ReadFloat(11u), 0.7, 1.0);
                input.vEffectTint = float4(ReadFloat3(8u), 1.0);
                // Bit 19: a resident hair LayerMap in TexIndices.z (OblivionHairLayerPolicy.TextureFlag).
                input.vTextureState = float4(0.0, 0.0, 524288.0, ReadFloat(41u));
                input.vRenderState = float4(0.0, 1.0, 1.0, 0.0);
                input.vTexIndices = uint4(0u, 1u, 2u, 3u);
                input.vTangent = ReadFloat3(16u);
                input.vBitangent = ReadFloat3(19u);
                input.vWorldNormal = ReadFloat3(22u);
                input.vWorldPos = float3(0.0, 0.0, 0.0);
                input.vSpecularLodFade = ReadFloat(36u);
                float4 uSunColorLighting = float4(ReadFloat3(31u), 1.0);
                float4 uSunDirIntensity = float4(ReadFloat3(25u), ReadFloat(34u));
                float4 uCameraPosFogPower = float4(ReadFloat3(28u), 0.0);
                float sunShadow = ReadFloat(35u);
                float specMask = ReadFloat(12u);
                float3 falloutHairMapN = ReadFloat3(13u);
                float2 materialUv = float2(0.25, 0.75);
                float4 sample = ReadFloat4(0u);
            {{layer}}
                float3 vertexRgb = input.vVertexColor.rgb;
            {{tags}}
                bool originalSkyrimSkin = false;
                if (originalSkyrimSkin) { }
            {{tint}}
                // The lit diffuse before shading: sample.rgb * vertexRgb (reference.frag.hlsl "baseLit * vertexRgb").
                float3 albedo = sample.rgb * vertexRgb;
                float3 lit = 0.0;
            {{specular}}
                uint o = id.x * {{OutputWords}}u;
                Outputs[o] = asuint(albedo.x);
                Outputs[o + 1u] = asuint(albedo.y);
                Outputs[o + 2u] = asuint(albedo.z);
                Outputs[o + 3u] = asuint(lit.x);
                Outputs[o + 4u] = asuint(lit.y);
                Outputs[o + 5u] = asuint(lit.z);
            }
            """;
    }

    private static uint[] Run(HairProbeCase[] cases)
    {
        var input = new uint[cases.Length * CaseWords];
        for (var index = 0; index < cases.Length; index++)
        {
            cases[index].Pack(input.AsSpan(index * CaseWords, CaseWords));
        }

        using var probe = new StarfieldLayerStackWarpProbe(Shader(), input, cases.Length * OutputWords, cases.Length);
        return probe.Capture();
    }

    private static HairProbeCase[] Cases()
    {
        var general = new HairProbeCase
        {
            Base = new Vector4(0.2f, 0.3f, 0.4f, 0.9f),
            Layer = new Vector4(0.8f, 0.6f, 0.1f, 0.35f),
            DoubledTint = new Vector3(1.2f, 0.8f, 0.4f),
            VertexGreen = 0.75f,
            NormalAlpha = 0.6f,
            MapNormal = Vector3.Normalize(new Vector3(0.3f, -0.2f, 0.93f)),
            Tangent = Vector3.UnitX,
            Bitangent = Vector3.UnitY,
            Normal = Vector3.UnitZ,
            Light = Vector3.Normalize(new Vector3(0.6f, 0.1f, 0.8f)),
            Camera = new Vector3(0.2f, -0.3f, 1f),
            SunColor = new Vector3(0.45f, 0.4f, 0.35f),
            SunIntensity = 0.9f,
            Shadow = 0.8f,
            Fade = 0.95f,
            TextureStateW = -8f
        };

        var normal = Vector3.Normalize(new Vector3(0.2f, 0.3f, 0.93f));
        var tangent = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, normal));
        var rotated = general with
        {
            Layer = new Vector4(0.9f, 0.5f, 0.2f, 1f),
            VertexGreen = 1f,
            NormalAlpha = 1f,
            MapNormal = Vector3.Normalize(new Vector3(-0.25f, 0.4f, 0.88f)),
            Tangent = tangent,
            Bitangent = Vector3.Cross(normal, tangent),
            Normal = normal,
            Light = Vector3.Normalize(new Vector3(0.5f, -0.3f, 0.8f)),
            Camera = new Vector3(-0.4f, 0.2f, 2f)
        };

        var bump = general with
        {
            Layer = new Vector4(0.8f, 0.6f, 0.1f, 0f),
            DoubledTint = new Vector3(1.2f, 0.8f, 0.4f),
            VertexGreen = 1f,
            NormalAlpha = 1f,
            MapNormal = Vector3.UnitZ,
            Light = Vector3.Normalize(new Vector3(0.6f, 0f, 0.8f)),
            Camera = new Vector3(0f, 0f, 5f),
            SunColor = new Vector3(0.5f),
            SunIntensity = 1f,
            Shadow = 1f,
            Fade = 1f,
            BumpAtShiftedLobe = true
        };
        bump = bump with { BumpCenter = ShiftedLobeCoordinate(bump) };

        // SM3002: the same surface draws the same albedo and no specular.
        var plain = general with { TextureStateW = -7f };
        return [general, rotated, bump, plain];
    }

    /// <summary>The (dot(Nsh, L), dot(Nsh, H)) coordinate of the tinted lobe, carried through T, B, N.</summary>
    private static Vector2 ShiftedLobeCoordinate(HairProbeCase probe)
    {
        var shifted = FalloutHairShadingReference.ShiftedNormal(
            FalloutHairShadingReference.SoftenedNormal(probe.MapNormal));
        var world = shifted.X * probe.Tangent + shifted.Y * probe.Bitangent + shifted.Z * probe.Normal;
        var half = Vector3.Normalize(Vector3.Normalize(probe.Camera) + probe.Light);
        return new Vector2(Vector3.Dot(world, probe.Light), Vector3.Dot(world, half));
    }

    private static Vector3 ExpectedAlbedo(HairProbeCase probe) =>
        FalloutHairShadingReference.Albedo(probe.Base, probe.Layer,
            FalloutHairShadingReference.Tint(probe.DoubledTint, probe.VertexGreen));

    private static Vector3 ExpectedSpecular(HairProbeCase probe, float shiftX)
    {
        // TextureState.w -8 is SM3003; -7 (SM3002, or SM3003 demoted without its AnisoMap) has no specular.
        if (probe.TextureStateW != -8f)
        {
            return Vector3.Zero;
        }

        return FalloutHairShadingReference.SunSpecular(
            probe.MapNormal, probe.Tangent, probe.Bitangent, probe.Normal, probe.Light, Vector3.Normalize(probe.Camera),
            FalloutHairShadingReference.Tint(probe.DoubledTint, probe.VertexGreen), probe.SunColor, probe.SunIntensity,
            probe.Shadow, probe.Fade, probe.NormalAlpha, probe.VertexGreen, probe.AnisoMap, shiftX);
    }

    private static float Word(uint[] words, int index, int component) =>
        BitConverter.UInt32BitsToSingle(words[index * OutputWords + component]);

    private static void AssertNear(Vector3 expected, Vector3 actual, string label)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"{label}: expected {expected}, WARP {actual}.");
    }

    /// <summary>One probe surface; the field order is the input layout the HLSL reads (42 words).</summary>
    private sealed record HairProbeCase
    {
        public Vector4 Base { get; init; }
        public Vector4 Layer { get; init; }
        public Vector3 DoubledTint { get; init; }
        public float VertexGreen { get; init; }
        public float NormalAlpha { get; init; }
        public Vector3 MapNormal { get; init; }
        public Vector3 Tangent { get; init; }
        public Vector3 Bitangent { get; init; }
        public Vector3 Normal { get; init; }
        public Vector3 Light { get; init; }
        public Vector3 Camera { get; init; }
        public Vector3 SunColor { get; init; }
        public float SunIntensity { get; init; }
        public float Shadow { get; init; }
        public float Fade { get; init; }
        public bool BumpAtShiftedLobe { get; init; }
        public Vector2 BumpCenter { get; init; }
        public float TextureStateW { get; init; }

        /// <summary>The analytic AnisoMap alpha, identical to the probe's SampleFalloutHairAniso.</summary>
        public float AnisoMap(Vector2 uv)
        {
            if (!BumpAtShiftedLobe)
            {
                return Math.Clamp(0.2f + 0.5f * uv.X + 0.25f * uv.Y, 0f, 1f);
            }

            var d = uv - BumpCenter;
            return MathF.Max(0f, 1f - Vector2.Dot(d, d) / (BumpRadius * BumpRadius));
        }

        public void Pack(Span<uint> words)
        {
            var at = 0;
            Put(words, ref at, Base.X, Base.Y, Base.Z, Base.W);
            Put(words, ref at, Layer.X, Layer.Y, Layer.Z, Layer.W);
            Put(words, ref at, DoubledTint.X, DoubledTint.Y, DoubledTint.Z);
            Put(words, ref at, VertexGreen, NormalAlpha);
            Put(words, ref at, MapNormal.X, MapNormal.Y, MapNormal.Z);
            Put(words, ref at, Tangent.X, Tangent.Y, Tangent.Z);
            Put(words, ref at, Bitangent.X, Bitangent.Y, Bitangent.Z);
            Put(words, ref at, Normal.X, Normal.Y, Normal.Z);
            Put(words, ref at, Light.X, Light.Y, Light.Z);
            Put(words, ref at, Camera.X, Camera.Y, Camera.Z);
            Put(words, ref at, SunColor.X, SunColor.Y, SunColor.Z);
            Put(words, ref at, SunIntensity, Shadow, Fade);
            Put(words, ref at, BumpAtShiftedLobe ? 1f : 0f, BumpCenter.X, BumpCenter.Y, BumpRadius);
            Put(words, ref at, TextureStateW);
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
