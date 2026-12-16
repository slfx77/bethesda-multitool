// A surface of the Van Buren prototype as F3.exe's texture stages draw it: texture x light map x vertex color, times 1
// or 2, in the bytes the pictures store, with one clamp at the end (docs/formats/reference/van-buren.md). Drawn by
// VanBurenLevelDrawRoute in Explore > Maps' 3D view and its captures.

static const uint VB_TEXTURE_ALPHA = 1u;    // the texture's alpha multiplies the surface's
static const uint VB_ALPHA_TEST = 2u;       // an alpha of uAlphaCutoff or less is not drawn, the rest is opaque
static const uint VB_BLENDED = 4u;          // the alpha is what the target blends with
static const uint VB_OPAQUE_PART = 8u;      // of a blended surface, only the opaque pixels
static const uint VB_SOFT_PART = 16u;       // of a blended surface, only the other ones
static const uint VB_FRONT_ONLY = 32u;      // inspection: leave the back faces out
static const uint VB_BACK_ONLY = 64u;       // inspection: leave the front faces out

cbuffer LevelDraw : register(b0)
{
    row_major float4x4 uViewProjection;
    float uColorScale;
    float uAlphaCutoff;
    uint uDrawFlags;
    uint uInstanceWord;
};

struct LevelVertex
{
    float4 Position : SV_Position;
    float4 vColor : COLOR0;         // display space, as the game interpolates it
    float2 vTexture : TEXCOORD0;
    float2 vLight : TEXCOORD1;
};
