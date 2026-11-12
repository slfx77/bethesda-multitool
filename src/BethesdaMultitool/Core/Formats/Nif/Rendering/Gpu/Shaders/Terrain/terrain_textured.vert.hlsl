// v3 Phase 2c+ engine-accurate terrain vertex shader. Replaces the prior per-quadrant
// origin/scale math with per-vertex blend weights: each vertex carries a Vector4 of weights
// into up to 4 cell-wide diffuse texture slots, sourced from `CellTerrainTextureSet`. The
// per-pixel weighted sum in the fragment shader reproduces the engine's per-vertex blend
// table behaviour, so cross-quadrant boundaries and (with neighbor-fed weight tables)
// cross-cell boundaries fade smoothly instead of the prior hard seam.
//
// Slot 0 vertex stream: TerrainVertex — 12 bytes (height float, octahedral SNORM16 normal,
// R8G8B8A8 colour). It used to be the shared 72-byte GpuMeshUploader.GpuVertex, three of whose
// six fields this path never read: the UV below is derived from the world position, and the
// fragment shader builds its tangent frame analytically from the geometric normal, so the texcoord,
// tangent and bitangent were carried for nothing. World X and Y are not stored either — a LAND cell
// is a regular grid, so they are rebuilt here from SV_VertexID and the b4 root constants.
// Slot 1 vertex stream: per-vertex aLayerWeights (float4), built per-cell from the engine-
// accurate per-vertex weight table and uploaded as an independent GPU buffer per cell.

// Layer-weight quads this variant reads, one float4 each (four slots). A cell declares only
// ceil(ActiveSlotCount / 4) — typically 1 or 2, since a cell paints 2-6 land textures — and the
// remaining quads are all-zero at every vertex of that cell, so leaving them out is exact rather
// than lossy. 0 is the depth-only and shadow-cascade variant: those passes bind no pixel shader and
// discard the weights, so they fetch none at all. 4 is the pre-3d format and the default here, which
// keeps the file compilable (and testable) with no macros supplied.
#ifndef TERRAIN_BLEND_QUADS
#define TERRAIN_BLEND_QUADS 4
#endif

cbuffer PerFrame : register(b0)
{
    float4x4 uViewProj;
};

// b1 = PerCell texture indices, consumed by the fragment shader. b2 = PerMode
// (debug + UV scale). Per-quadrant constants from the prior layout are gone; everything
// per-cell varies via bindless texture indices + the per-vertex weight stream.
cbuffer PerMode : register(b2)
{
    // x = 1.0 → show diffuse terrain textures (consumed by the fragment shader)
    // y = diffuse UV scale (world units → texture repeats; 1/512 = 8 repeats per cell)
    // z = apply VCLR; w = FNV terrain-normal gate (both consumed by the fragment shader)
    float4 uDebugMode_UvScale_Pad;
#if TERRAIN_LOD_FOLD
    // Fallout 76 distant terrain only (FO76-TERRLOD T5; TerrainPipelineFactory12.CompileLodVertexShader). The plain
    // variant never sees these lines, so its block stays 16 bytes and its bytecode stays as it was. Both are world
    // units, absolute (not camera-relative): uFoldRect = min x, min y, max x, max y of the fold rectangle
    // (TerrainLodRingPlan.FoldRectangle; an unfolded run gets TerrainLodRingPlan.EmptyFoldRectangle, min above max,
    // which no vertex passes); uFoldParams.x = the fold floor, an absolute world height like aHeight
    // (TerrainLodRingPlan.FoldFloor: the BTD header's MinHeight less the Assumed margin 2,048); y, z, w unused.
    float4 uFoldRect;
    float4 uFoldParams;
#endif
};

// 1G — camera-relative render origin (xyz) from the shared atmosphere CB (b3). Subtracted from each
// world vertex before projection (kills the worldspace-edge wobble). Zero when camera-relative is off;
// the leading 9 float4 are the sun/sky/fog/camera fields this VS does not use.
#include "atmosphere.hlsli"

// Octahedral SNORM16 -> unit normal. Mirrors TerrainNormalPacking.Decode step for step (including
// the >= 0 tie-break, so a zero component folds the same way on both sides); the two must agree or
// a CPU-side assertion about what the shader sees means nothing. Branchless fold: for a point that
// landed in the lower hemisphere (z < 0), x' = x - sign(x)*(-z) = sign(x)*(1 - |y|), which is the
// mirror-and-unfold the encoder applied.
float3 DecodeOctNormal(float2 e)
{
    float3 n = float3(e.x, e.y, 1.0 - abs(e.x) - abs(e.y));
    float t = saturate(-n.z);
    n.xy += float2(n.x >= 0.0 ? -t : t, n.y >= 0.0 ? -t : t);
    return normalize(n);
}

// Per-cell grid, as four VS-only root constants. Root constants rather than a per-cell CBV because
// the shadow and depth-only terrain passes deliberately bind no per-cell constant buffer.
cbuffer TerrainCellGrid : register(b4)
{
    float2 uCellOriginXy;
    float  uVertexSpacing;
    uint   uGridSize;
};

struct VSInput
{
    // Slot 0 — TerrainVertex, 12 bytes.
    float  aHeight       : TEXCOORD0;  // R32_FLOAT — world Z; X/Y come from uVertexId
    float2 aNormalOct    : TEXCOORD1;  // R16G16_SNORM octahedral
    float4 aVertexColor  : TEXCOORD2;  // R8G8B8A8_UNORM
    // Slot 1 — per-vertex layer weights as float4s (slots 0..3, 4..7, 8..11, 12..15). Declaring
    // fewer than the layout supplies is legal; declaring MORE is the one mismatch D3D12 rejects, so
    // TerrainVertexLayout.ElementsFor and this count must be chosen together.
#if TERRAIN_BLEND_QUADS >= 1
    float4 aLayerWeights0 : TEXCOORD3;
#endif
#if TERRAIN_BLEND_QUADS >= 2
    float4 aLayerWeights1 : TEXCOORD4;
#endif
#if TERRAIN_BLEND_QUADS >= 3
    float4 aLayerWeights2 : TEXCOORD5;
#endif
#if TERRAIN_BLEND_QUADS >= 4
    float4 aLayerWeights3 : TEXCOORD6;
#endif
    // Not a vertex buffer: the index buffer value, which for the shared LAND index buffer IS
    // j * gridSize + i. Every terrain draw is DrawIndexedInstanced with BaseVertexLocation 0.
    uint   aVertexId      : SV_VertexID;
};

struct VSOutput
{
    float4 Position      : SV_Position;
    float3 vWorldNormal  : TEXCOORD0;
    float4 vVertexColor  : TEXCOORD1;
    float2 vWorldUv      : TEXCOORD2;
#if TERRAIN_BLEND_QUADS >= 1
    float4 vLayerWeights0 : TEXCOORD3;
#endif
#if TERRAIN_BLEND_QUADS >= 2
    float4 vLayerWeights1 : TEXCOORD4;
#endif
#if TERRAIN_BLEND_QUADS >= 3
    float4 vLayerWeights2 : TEXCOORD5;
#endif
#if TERRAIN_BLEND_QUADS >= 4
    float4 vLayerWeights3 : TEXCOORD6;
#endif
    float3 vWorldPos     : TEXCOORD7;  // world-space position for per-pixel distance fog
};

VSOutput main(VSInput input)
{
    VSOutput o;

    // Rebuild the horizontal position the CPU no longer sends. `precise` forbids the compiler from
    // reassociating or contracting this into a fused multiply-add: the result is bit-identical
    // either way for every grid the games use (origin, index*spacing and their sum are all
    // integer-valued floats well inside 2^24), but the guarantee is what keeps a cell's east column
    // and its neighbour's west column landing on the SAME float. One ULP of disagreement there is a
    // hairline crack along every cell boundary in the worldspace.
    uint gridIndexX = input.aVertexId % uGridSize;
    uint gridIndexY = input.aVertexId / uGridSize;
    precise float worldX = uCellOriginXy.x + (float)gridIndexX * uVertexSpacing;
    precise float worldY = uCellOriginXy.y + (float)gridIndexY * uVertexSpacing;
    float3 worldPos = float3(worldX, worldY, input.aHeight);
#if TERRAIN_LOD_FOLD
    // The fold (FO76-TERRLOD T5, revision 2 M1; BMT's own drawing choice, not a claim about the game, whose seam is
    // Open): a distant-terrain vertex STRICTLY inside the fold rectangle on both axes is lowered to the fold floor, so
    // the vertices on the cut line (the rectangle's edge) keep their height and the first LOD segment inside the cut
    // falls under the near ground. TerrainLodRingPlan.FoldsVertex is the C# twin of this test: keep them identical.
    if (worldX > uFoldRect.x && worldX < uFoldRect.z && worldY > uFoldRect.y && worldY < uFoldRect.w)
    {
        worldPos.z = min(worldPos.z, uFoldParams.x);
    }
#endif

    // Camera-relative: shift the vertex by -origin before projection. UVs keep ABSOLUTE world XY so the
    // terrain texture tiling is unchanged. vWorldPos becomes camera-relative to match the shader's
    // camera (= 0 in this mode) for distance fog.
    float3 worldPosRel = worldPos - uCameraOrigin.xyz;
    o.Position = mul(uViewProj, float4(worldPosRel, 1.0));
    o.vWorldNormal = DecodeOctNormal(input.aNormalOct);
    o.vVertexColor = input.aVertexColor;
    o.vWorldUv = worldPos.xy * uDebugMode_UvScale_Pad.y;
#if TERRAIN_BLEND_QUADS >= 1
    o.vLayerWeights0 = input.aLayerWeights0;
#endif
#if TERRAIN_BLEND_QUADS >= 2
    o.vLayerWeights1 = input.aLayerWeights1;
#endif
#if TERRAIN_BLEND_QUADS >= 3
    o.vLayerWeights2 = input.aLayerWeights2;
#endif
#if TERRAIN_BLEND_QUADS >= 4
    o.vLayerWeights3 = input.aLayerWeights3;
#endif
    o.vWorldPos = worldPosRel; // camera-relative world pos (matches the shader camera = 0 for fog)
    return o;
}
