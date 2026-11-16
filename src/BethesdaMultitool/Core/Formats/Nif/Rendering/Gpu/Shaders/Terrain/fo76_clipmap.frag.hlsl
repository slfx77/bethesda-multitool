// Fallout 76 terrain grids, pixel program (FO76-CLIPMAP-DRAW design r2 6.2, D5, D6, D9, D16; addendum of November 15).
// BMT's per-texel land-texture mix, new in K2 ("BMT's mix, new; the game's is height-blended, read owed R2"): the four
// texels of the pixel's level around it each give their quadrant's texture set (the quadrant map, then the set
// table) and their stored land-texture word, decoded as BtdFile.GetCellLandTexture decodes it and mixed as
// Fallout76LandTextureWord.Mix mixes it (each layer slot with a texture at w / 7, the base at 1 less their sum,
// renormalized when the sum is not 1); the four mixes are weighted bilinearly. A texel whose quadrant has no set (past
// the map) draws BMT's untextured terrain color, the near terrain's base with textures off (white; D16). No color
// tint yet (K3). Lighting, shadows, fog and the mirror clip are the near terrain's (D9).
//
// A level whose ring hole is not whole patches (a wider level 0, design 5.6, or hidden levels that leave level 0 next
// to level 3 or 4, or level 1 next to level 4: at the game's width two or more consecutive hidden levels, at 8 cells
// level 2 alone; TerrainClipmapFrame.FinerClipLevel) drops its samples inside the finer drawn level's window, tested
// per sample, so the finer level draws them and no sample outside is lost (FO76-GROUND-SEAMS; Ours).

#define CLIPMAP_LEVELS 5
#define CLIPMAP_PATCH_TEXELS 16
#define CLIPMAP_TEXTURE_SLOTS 256
#define CLIPMAP_TEXEL_UNITS 32.0
#define CLIPMAP_QUADRANT_SHIFT 6
#define CLIPMAP_ENTRIES_PER_SET 8
#define CLIPMAP_LAYERS 5
#define CLIPMAP_BITS_PER_LAYER 3
#define CLIPMAP_WEIGHT_MAX 7
#define CLIPMAP_RENORMALIZE_TOLERANCE 1e-4

Texture2D    textures[] : register(t0, space1);
SamplerState sDiffuse  : register(s0);
SamplerState sShadowPoint : register(s3); // CLAMP, point: sun-shadow-map depth taps (PCF)

cbuffer PerFrame : register(b0)
{
    float4x4 uViewProj;
};

// The per-draw block both clipmap programs read (TerrainPipelineFactory12.WriteClipmapDrawConstants fills it).
cbuffer ClipmapDraw : register(b1)
{
    // xy = the world position of texel uLevelWindow[L].xy minus the render origin; z = the texel spacing (32 x 2^L).
    float4 uLevelOrigin[CLIPMAP_LEVELS];
    // xy = the drawn window's first texel (absolute, from file sample 0); z = patches a side; w = next drawn coarser.
    int4 uLevelWindow[CLIPMAP_LEVELS];
    // x = the finer level whose window this level clips (-1: none); y = 1 when the level is drawn; z, w = 0.
    int4 uLevelLinks[CLIPMAP_LEVELS];
    // x = height, y = normal, z = land-texture word bindless indices; w = the wrap mask (W - 1).
    uint4 uLevelTextures[CLIPMAP_LEVELS];
    // x = minH - render origin z; y = maxH - minH; z = the diffuse UV scale; w = 1 to show the land textures.
    float4 uHeightRange;
    // x = quadrant map, y = texture-set table bindless indices; z, w = the map's quadrants on x and y.
    uint4 uWorldTextures;
    // x = texture slots in use; y = the default slot; z, w = res / 2 on x and y (file samples).
    int4 uSlots;
    // The diffuse bindless index of every texture slot, four a row.
    uint4 uSlotDiffuse[CLIPMAP_TEXTURE_SLOTS / 4];
};

#include "atmosphere.hlsli"
#include "scene_lighting.hlsli"
#include "fog.hlsli"
#include "shadow_sampling.hlsli"

// The near terrain's light (terrain_textured.frag.hlsl), unchanged, so the grids and the placed meshes shade alike.
float3 AtmosphereLight(float3 N, float3 worldPos, float2 pixelPosition, float sunShadow)
{
    if (uSunColorLighting.w < 0.5)
    {
        float legacyLambert = saturate(dot(N, normalize(float3(0.5, 0.5, 1.0))));
        return (0.4 + 0.6 * legacyLambert).xxx;
    }

    float kAmbientScale = uAmbientColor.w > 0.0001 ? uAmbientColor.w : 1.0;
    float3 unitNormal = normalize(N);
    float3 ambient = uAmbientColor.rgb;
    if (uDirectionalAmbientMode.x > 0.5)
    {
        float4 ambientNormal = float4(unitNormal, 1.0);
        ambient = float3(
            dot(uSkyrimDirectionalAmbientRow0, ambientNormal),
            dot(uSkyrimDirectionalAmbientRow1, ambientNormal),
            dot(uSkyrimDirectionalAmbientRow2, ambientNormal));
    }
    else if (uAmbientPositiveX.w > 0.5)
    {
        float3 normalSquared = unitNormal * unitNormal;
        ambient = (unitNormal.x >= 0.0 ? uAmbientPositiveX.rgb : uAmbientNegativeX.rgb) * normalSquared.x +
                  (unitNormal.y >= 0.0 ? uAmbientPositiveY.rgb : uAmbientNegativeY.rgb) * normalSquared.y +
                  (unitNormal.z >= 0.0 ? uAmbientPositiveZ.rgb : uAmbientNegativeZ.rgb) * normalSquared.z;
    }
    float ndotl = saturate(dot(N, uSunDirIntensity.xyz));
    float3 shade = ambient * kAmbientScale +
        uSunColorLighting.rgb * (ndotl * sunShadow) +
        PlacedLightContribution(N, worldPos, pixelPosition);
    return max(shade, 0.0);
}

// BtdFile.GetCellLandTexture's two steps (Fallout76LandTextureWord.Decode): the five 3-bit groups reversed, bit 15
// dropped.
uint DecodeLandTextureWord(uint word)
{
    word = ((word & 0x7E00u) >> 9) | (word & 0x01C0u) | ((word & 0x003Fu) << 9);
    word = ((word & 0x7038u) >> 3) | (word & 0x01C0u) | ((word & 0x0E07u) << 3);
    return word;
}

uint SlotDiffuseIndex(int slot)
{
    int used = slot >= 0 && slot < uSlots.x ? slot : uSlots.y;
    uint4 group = uSlotDiffuse[(uint)used >> 2];
    uint lane = (uint)used & 3u;
    return lane == 0u ? group.x : lane == 1u ? group.y : lane == 2u ? group.z : group.w;
}

float3 SampleSlot(int slot, float2 uv, float2 uvDx, float2 uvDy)
{
    return textures[NonUniformResourceIndex(SlotDiffuseIndex(slot))].SampleGrad(sDiffuse, uv, uvDx, uvDy).rgb;
}

float TableEntry(int entryIndex, int setIndex)
{
    return textures[NonUniformResourceIndex(uWorldTextures.y)].Load(int3(entryIndex, setIndex, 0)).r;
}

// The texture set of a level-L texel: the quadrant (64 file samples a side) of its first file sample; -1 past the map.
int SetOfTexel(uint level, int2 texel)
{
    int2 fileSamples = texel << level;
    int2 quadrant = fileSamples >> CLIPMAP_QUADRANT_SHIFT;
    if (quadrant.x < 0 || quadrant.y < 0 || quadrant.x >= (int)uWorldTextures.z || quadrant.y >= (int)uWorldTextures.w)
    {
        return -1;
    }

    return (int)textures[NonUniformResourceIndex(uWorldTextures.x)].Load(int3(quadrant, 0)).r;
}

// One texel's mixed color (Fallout76LandTextureWord.Mix, then the slots' textures).
float3 MixTexel(uint level, int2 texel, float2 uv, float2 uvDx, float2 uvDy)
{
    int setIndex = SetOfTexel(level, texel);
    if (setIndex < 0)
    {
        return float3(1.0, 1.0, 1.0);
    }

    uint4 planes = uLevelTextures[level];
    uint2 at = asuint(texel) & planes.w;
    float stored = textures[NonUniformResourceIndex(planes.z)].Load(int3(int2(at), 0)).r;
    uint word = DecodeLandTextureWord((uint)(stored * 65535.0 + 0.5));

    float layerWeights[CLIPMAP_LAYERS];
    int layerSlots[CLIPMAP_LAYERS];
    float layerSum = 0.0;
    [unroll] for (int layer = 0; layer < CLIPMAP_LAYERS; layer++)
    {
        int slot = (int)TableEntry(1 + layer, setIndex);
        uint weight = (word >> (CLIPMAP_BITS_PER_LAYER * layer)) & CLIPMAP_WEIGHT_MAX;
        layerSlots[layer] = slot;
        layerWeights[layer] = slot < 0 ? 0.0 : (float)weight / (float)CLIPMAP_WEIGHT_MAX;
        layerSum += layerWeights[layer];
    }

    float baseWeight = max(1.0 - layerSum, 0.0);
    float total = layerSum + baseWeight;
    float scale = total > 0.0 && abs(total - 1.0) > CLIPMAP_RENORMALIZE_TOLERANCE ? 1.0 / total : 1.0;
    float3 color = baseWeight * SampleSlot((int)TableEntry(0, setIndex), uv, uvDx, uvDy);
    [unroll] for (int mixed = 0; mixed < CLIPMAP_LAYERS; mixed++)
    {
        if (layerWeights[mixed] > 0.0)
        {
            color += layerWeights[mixed] * SampleSlot(layerSlots[mixed], uv, uvDx, uvDy);
        }
    }

    return color * scale;
}

struct PSInput
{
    float4 Position : SV_Position;
    float3 vWorldNormal : TEXCOORD0;
    float2 vTexel : TEXCOORD1;
    float3 vWorldPos : TEXCOORD2;
    nointerpolation uint vLevel : TEXCOORD3;
};

struct PSOutput
{
    float4 color : SV_Target;
    uint coverage : SV_Coverage;
};

// True when a file-sample position lies strictly inside a window [low, high) (the finer level draws it).
bool InsideWindow(float2 fileSamples, float2 low, float2 high)
{
    return all(fileSamples > low) && all(fileSamples < high);
}

PSOutput main(PSInput input)
{
    uint level = input.vLevel;
    float levelScale = (float)(1u << level);

    // Absolute world XY from the texel (file sample s at world 32 (s - res / 2)): the land textures tile in world space.
    float2 fileSamples = input.vTexel * levelScale;
    float2 world = (fileSamples - float2(uSlots.zw)) * CLIPMAP_TEXEL_UNITS;
    float2 uv = world * uHeightRange.z;
    float2 uvDx = ddx(uv);
    float2 uvDy = ddy(uv);

    // Mirror-pass clip plane (b3 uClipPlane, origin-relative space; neutral (0,0,0,1) = no-op).
    clip(dot(input.vWorldPos, uClipPlane.xyz) + uClipPlane.w);

    // Ours (FO76-GROUND-SEAMS): only a level whose ring hole is off its patch grid has a finer link
    // (TerrainClipmapFrame.FinerClipLevel). It drops each of its samples that lies inside the finer window, tested at
    // that sample; the other samples keep it. A center test alone dropped the samples outside the window too.
    uint sampleCount = max(GetRenderTargetSampleCount(), 1u);
    uint coverage = sampleCount >= 32u ? 0xFFFFFFFFu : (1u << sampleCount) - 1u;
    int finer = uLevelLinks[level].x;
    if (finer >= 0)
    {
        int4 finerWindow = uLevelWindow[finer];
        float finerScale = (float)(1u << (uint)finer);
        float2 low = float2(finerWindow.xy) * finerScale;
        float2 high = low + (float)(finerWindow.z * CLIPMAP_PATCH_TEXELS) * finerScale;
        if (sampleCount == 1u)
        {
            coverage = InsideWindow(fileSamples, low, high) ? 0u : coverage;
        }
        else
        {
            uint kept = 0u;
            [loop] for (uint sampleIndex = 0u; sampleIndex < sampleCount; sampleIndex++)
            {
                float2 sampleTexel = EvaluateAttributeAtSample(input.vTexel, sampleIndex);
                if (!InsideWindow(sampleTexel * levelScale, low, high))
                {
                    kept |= 1u << sampleIndex;
                }
            }

            coverage = kept;
        }

        if (coverage == 0u)
        {
            discard;
        }
    }

    float3 color = float3(1.0, 1.0, 1.0);
    if (uHeightRange.w > 0.5)
    {
        int4 window = uLevelWindow[level];
        int2 firstTexel = window.xy;
        int2 lastTexel = window.xy + int2(window.z, window.z) * CLIPMAP_PATCH_TEXELS - int2(1, 1);
        float2 cornerTexel = floor(input.vTexel);
        float2 f = input.vTexel - cornerTexel;
        int2 a = clamp(int2(cornerTexel), firstTexel, lastTexel);
        int2 b = clamp(int2(cornerTexel) + int2(1, 1), firstTexel, lastTexel);
        color = (1.0 - f.x) * (1.0 - f.y) * MixTexel(level, a, uv, uvDx, uvDy) +
                f.x * (1.0 - f.y) * MixTexel(level, int2(b.x, a.y), uv, uvDx, uvDy) +
                (1.0 - f.x) * f.y * MixTexel(level, int2(a.x, b.y), uv, uvDx, uvDy) +
                f.x * f.y * MixTexel(level, b, uv, uvDx, uvDy);
    }

    float3 normal = normalize(input.vWorldNormal);
    float sunShadow = uSunColorLighting.w >= 0.5 ? ShadowFactor(input.vWorldPos) : 1.0;
    float3 shade = AtmosphereLight(normal, input.vWorldPos, input.Position.xy, sunShadow);
    PSOutput output;
    output.color = float4(ApplyFog(color * shade, input.vWorldPos), 1.0);
    output.coverage = coverage;
    return output;
}
