using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutLeafAndBackfaceWarpTests
{
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void RegularLeafAlphaAndLightingBasisFollowTheRetailMaterial()
    {
        GpuTestGuard.SkipUnlessEnabled();

        var source = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var tags = SourceContract.Extract(source, "bool falloutStandard =", "bool treeAnimation =");
        var leaves = SourceContract.Extract(source, "bool falloutLeaf =", "#if ALPHA_TO_COVERAGE");
        var basis = SourceContract.Extract(source, "bool falloutAuthoredBasis =", "// FO4-MATERIALS R7");
        // The basis names the FO3/FNV hair tag (TextureState.w -7 or -8, FalloutHairMaterialPolicy).
        var hairTag = SourceContract.Extract(source, "bool classicFalloutHair =", "\n");
        var shader = $$"""
            StructuredBuffer<uint> Inputs : register(t0);
            RWStructuredBuffer<uint> Outputs : register(u0);
            struct Surface {
                float4 vEnvMap;
                float4 vTextureState;
                float4 vRenderState;
                uint4 vTexIndices;
                bool IsFrontFace;
            };
            float CalculateMaterialTextureLod(uint slot, float2 uv, float flags) { return uv.x; }
            bool IsLighting30Material(float flags) { return (((uint)flags) & 16u) != 0u; }
            [numthreads(1, 1, 1)]
            void main(uint3 id : SV_DispatchThreadID) {
                uint offset = id.x * 7u;
                Surface input = (Surface)0;
                input.vEnvMap.w = (float)Inputs[offset];
                input.vTextureState.y = (float)Inputs[offset + 1u];
                input.vTextureState.z = (float)Inputs[offset + 2u];
                input.vRenderState.x = (float)Inputs[offset + 3u];
                input.IsFrontFace = Inputs[offset + 4u] != 0u;
                bool fnvActiveAdtBase = Inputs[offset + 5u] != 0u;
                input.vTextureState.w = -(float)Inputs[offset + 6u];
                float2 materialUv = float2(4.0, 0.0);
                float4 sample = float4(0, 0, 0, 0.3125);
                float testAlpha = 0.28125;
                {{hairTag}}
                {{tags}}
                {{leaves}}
                {{basis}}
                // Eight-bit fixed-function GREATER test, with the 84/255 reference used by BMT's SPT leaf.
                Outputs[id.x] = (testAlpha > (84.0 / 255.0) ? 1u : 0u)
                    | (flipTangentBasis ? 2u : 0u) | (testAlpha == sample.a ? 4u : 0u);
            }
            """;
        uint[] input =
        [
            // fog code, leaf mode, texture flags, double-sided, front face, active ADT, -TextureState.w
            8, 2, 16, 1, 0, 0, 1,    // Fallout Lighting30, back face
            25, 2, 0, 1, 0, 1, 1,    // Fallout ADT with destination toggle, back face
            8, 0, 0, 1, 0, 0, 1,     // other Fallout material
            0, 2, 16, 1, 0, 0, 1,    // other game, same leaf and Lighting30 bit
            0, 2, 16, 1, 1, 0, 1,    // generic front face
            4, 1, 16, 0, 0, 0, 1,    // NoLighting, blended billboard, one-sided
            // FO3/FNV hair: neither SM3002 nor SM3003 declares vFace (SM3002.pso:11-20, SM3003.pso:13-23), so a back
            // face keeps the authored basis under the generic fog code the actor viewer passes and the Fallout one.
            0, 0, 0, 1, 0, 0, 8,     // SM3003 (-8) back face
            0, 0, 0, 1, 0, 0, 7,     // SM3002 (-7) back face
            8, 0, 0, 1, 0, 0, 8,     // SM3003 back face under the Fallout fog code
            // Near misses: Skyrim hair (-4) and the -1 sentinel still flip.
            0, 0, 0, 1, 0, 0, 4,
            0, 0, 0, 1, 0, 0, 1
        ];
        uint[] expected = [4, 4, 2, 3, 1, 0, 0, 0, 0, 2, 2];
        using var probe = new StarfieldLayerStackWarpProbe(shader, input, expected.Length, expected.Length);
        Assert.Equal(expected, probe.Capture());
    }
}
