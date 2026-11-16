// Fallout 76 terrain grids, vertex program (FO76-CLIPMAP-DRAW design r2 3.1, 5.4, 5.6; addendum of November 15).
// One fixed patch of 17 x 17 vertices (16 x 16 texels) is drawn once per listed patch: the instance list (root SRV
// t8, slot 5) holds one uint per patch, column | row << 11 | level << 22 (TerrainClipmapViewCut.Pack, 0-based), and
// the patch's vertex (vx, vy) is SV_VertexID % 17, / 17 (the store's index buffer, GpuTerrainClipmapStore12).
// Every vertex sits on one texel of its level, read with Load from the level's wrap-addressed texture (texel g at
// g & (W - 1)); the CPU sends each level's window origin already minus the frame's render origin (in double), so no
// absolute coordinate reaches the GPU.
//
// The seam rule (design 5.4, D3): a vertex of level L < 4 takes the NEXT DRAWN coarser level k (the renderer's
// uLevelWindow[L].w; L + 1 at the game's width, a farther level above it or when L + 1 is hidden, -1 for none) when it
// lies (b) on any of the level's four outer sides, or (a), on the game's 64-patch grid only, on any edge of a patch in
// column or row 63, or on the east edge of column 62 or the north edge of row 62 (Ours). Level k is sampled at the
// vertex's own position, linearly between its two texels along the edge (at an even texel its texel, at an odd one
// the mean of its neighbors when k = L + 1). Level 4 takes no other level. Every constant shared with C# is named
// once in C# (TerrainPipelineFactory12, TerrainClipmapLayout, TerrainClipmapViewCut) and pinned by
// TerrainClipmapShaderCompileTests.

#define CLIPMAP_LEVELS 5
#define CLIPMAP_COARSEST_LEVEL 4
#define CLIPMAP_PATCH_TEXELS 16
#define CLIPMAP_PATCH_VERTICES 17
#define CLIPMAP_GAME_PATCHES 64
#define CLIPMAP_COORDINATE_BITS 11
#define CLIPMAP_COORDINATE_MASK 0x7FF
#define CLIPMAP_LEVEL_SHIFT 22
#define CLIPMAP_TEXTURE_SLOTS 256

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

Texture2D textures[] : register(t0, space1);
StructuredBuffer<uint> gPatchList : register(t8, space0);

struct VSOutput
{
    float4 Position : SV_Position;
    float3 vWorldNormal : TEXCOORD0;
    float2 vTexel : TEXCOORD1;
    float3 vWorldPos : TEXCOORD2;
    nointerpolation uint vLevel : TEXCOORD3;
};

float LoadPlane(uint textureIndex, uint wrapMask, int2 texel)
{
    uint2 at = asuint(texel) & wrapMask;
    return textures[NonUniformResourceIndex(textureIndex)].Load(int3(int2(at), 0)).r;
}

// Level k's height at a level-L texel position (k > L): linear between level k's texels along the edge. Both reads
// are clamped to level k's drawn window [origin, origin + patches x 16 - 1] (review C-2): a texel past it would wrap
// to the window's opposite side. A guard only: the frame draws a level only inside the next coarser drawn level's
// window (review BEH-3).
float CoarserHeight(int coarser, uint level, int2 texel)
{
    uint shift = (uint)coarser - level;
    float2 position = float2(texel) / (float)(1u << shift);
    float2 first = floor(position);
    float2 f = position - first;
    int4 coarserWindow = uLevelWindow[coarser];
    int2 windowFirst = coarserWindow.xy;
    int2 windowLast = coarserWindow.xy + int2(coarserWindow.z, coarserWindow.z) * CLIPMAP_PATCH_TEXELS - int2(1, 1);
    int2 i0 = clamp(int2(first), windowFirst, windowLast);
    int2 i1 = clamp(int2(first) + int2(1, 1), windowFirst, windowLast);
    uint heightIndex = uLevelTextures[coarser].x;
    uint wrapMask = uLevelTextures[coarser].w;
    float h00 = LoadPlane(heightIndex, wrapMask, i0);
    float h10 = LoadPlane(heightIndex, wrapMask, int2(i1.x, i0.y));
    float h01 = LoadPlane(heightIndex, wrapMask, int2(i0.x, i1.y));
    float h11 = LoadPlane(heightIndex, wrapMask, i1);
    return lerp(lerp(h00, h10, f.x), lerp(h01, h11, f.x), f.y);
}

bool TakesCoarserLevel(uint level, uint column, uint row, uint vx, uint vy, int patches, int coarser)
{
    if (coarser < 0 || level >= CLIPMAP_COARSEST_LEVEL)
    {
        return false;
    }

    uint lastPatch = (uint)patches - 1u;
    bool westSide = column == 0u && vx == 0u;
    bool eastSide = column == lastPatch && vx == CLIPMAP_PATCH_TEXELS;
    bool southSide = row == 0u && vy == 0u;
    bool northSide = row == lastPatch && vy == CLIPMAP_PATCH_TEXELS;
    if (westSide || eastSide || southSide || northSide)
    {
        return true; // (b)
    }

    if (patches != CLIPMAP_GAME_PATCHES)
    {
        return false;
    }

    bool onPatchEdge = vx == 0u || vx == CLIPMAP_PATCH_TEXELS || vy == 0u || vy == CLIPMAP_PATCH_TEXELS;
    if ((column == lastPatch || row == lastPatch) && onPatchEdge)
    {
        return true; // (a), Read: patch 31 samples L + 1 on every boundary vertex
    }

    // (a), Ours: patch 30's east and north edges, shared with patch 31.
    return (column == lastPatch - 1u && vx == CLIPMAP_PATCH_TEXELS) ||
           (row == lastPatch - 1u && vy == CLIPMAP_PATCH_TEXELS);
}

VSOutput main(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    VSOutput o;

    uint entry = gPatchList[instanceId];
    uint column = entry & CLIPMAP_COORDINATE_MASK;
    uint row = (entry >> CLIPMAP_COORDINATE_BITS) & CLIPMAP_COORDINATE_MASK;
    uint level = entry >> CLIPMAP_LEVEL_SHIFT;
    uint vx = vertexId % CLIPMAP_PATCH_VERTICES;
    uint vy = vertexId / CLIPMAP_PATCH_VERTICES;

    int4 window = uLevelWindow[level];
    uint4 planes = uLevelTextures[level];
    int2 offset = int2((int)(column * CLIPMAP_PATCH_TEXELS + vx), (int)(row * CLIPMAP_PATCH_TEXELS + vy));
    int2 texel = window.xy + offset;

    // The window's last vertex reads its last texel (texel W wraps to a texel of the other side): the height when the
    // level takes no coarser level (review C-3: the coarsest drawn level's east and north edges), and the normal.
    int2 lastTexel = window.xy + int2(window.z, window.z) * CLIPMAP_PATCH_TEXELS - int2(1, 1);
    float height = LoadPlane(planes.x, planes.w, min(texel, lastTexel));
    if (TakesCoarserLevel(level, column, row, vx, vy, window.z, window.w))
    {
        height = CoarserHeight(window.w, level, texel);
    }

    // Normals: BMT's central differences in the game's R8G8_SNORM form, z rebuilt as the game does (design 6.2).
    uint2 normalAt = asuint(min(texel, lastTexel)) & planes.w;
    float2 packedNormal = textures[NonUniformResourceIndex(planes.y)].Load(int3(int2(normalAt), 0)).rg;
    float3 normal = float3(packedNormal, sqrt(saturate(1.0 - dot(packedNormal, packedNormal))));

    // Camera-relative: the CPU subtracted the render origin from the level's origin in double.
    float4 origin = uLevelOrigin[level];
    precise float x = origin.x + origin.z * (float)offset.x;
    precise float y = origin.y + origin.z * (float)offset.y;
    precise float z = uHeightRange.x + height * uHeightRange.y;
    float3 worldPosRel = float3(x, y, z);

    o.Position = mul(uViewProj, float4(worldPosRel, 1.0));
    o.vWorldNormal = normal;
    o.vTexel = float2(texel);
    o.vWorldPos = worldPosRel;
    o.vLevel = level;
    return o;
}
