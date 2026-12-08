using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     A fully-resolved triangle ready for the software rasterizer: per-vertex positions, normals, tangents,
///     colors, and UVs, plus the material/shading state (textures, alpha, specular, emissive, tint) for the face.
/// </summary>
internal struct TriangleData
{
    // Vertex positions
    public float X0, Y0, Z0;
    public float X1, Y1, Z1;
    public float X2, Y2, Z2;
    public float AvgZ;

    // Per-vertex normals (for smooth shading)
    public float Nx0, Ny0, Nz0;
    public float Nx1, Ny1, Nz1;
    public float Nx2, Ny2, Nz2;
    public bool HasVertexNormals;

    // Per-vertex tangents (for bump mapping)
    public float Tx0, Ty0, Tz0;
    public float Tx1, Ty1, Tz1;
    public float Tx2, Ty2, Tz2;
    public float Bx0, By0, Bz0;
    public float Bx1, By1, Bz1;
    public float Bx2, By2, Bz2;
    public bool HasTangents;

    // Per-vertex colors (RGBA, 0-255)
    public float R0, G0, B0, A0;
    public float R1, G1, B1, A1;
    public float R2, G2, B2, A2;
    public bool HasVertexColors;

    // CE2 base-material vertex Lerp is a separate shader operation, not generic vertex colour.
    // Keep its unmodified alpha bytes outside the opacity lane so a Lerp weight of zero cannot
    // discard a pixel and a fractional weight cannot attenuate blending or alpha-to-coverage.
    public bool IsStarfieldVertexLerp;
    public float StarfieldVertexLerpA0, StarfieldVertexLerpA1, StarfieldVertexLerpA2;

    // FO3/FNV hair (SM3002/SM3003) declares only COLOR0.g, as the tint weight (SM3002.pso:12, SM3003.pso:14), so
    // vertex red and blue never multiply its color. Untinted, the engine tint is 1 (DESIGN-2 OPEN 4).
    public bool IsFalloutHair;

    // A blend that also writes depth where its alpha test passes: tested FO3/FNV hair (FalloutHairAlphaPolicy.WritesDepth),
    // which the game draws with z-write on, so a later layer behind a strand fails the depth test there.
    public bool BlendWritesDepth;

    // Flat face normal shade (fallback when no vertex normals)
    public float FlatShade;

    // UV coordinates per vertex
    public float U0, V0, U1, V1, U2, V2;

    // Textures
    public DecodedTexture? Texture;
    public DecodedTexture? NormalMap;
    public DecodedTexture? StarfieldOpacityMap;
    public bool ClampTextureU;
    public bool ClampTextureV;

    // Emissive (self-illuminated, no lighting applied)
    public bool IsEmissive;
    public float EmissiveR, EmissiveG, EmissiveB; // animated emissive color (from NiMaterialColorController)
    public bool HasEffectTint;
    public float EffectTintR, EffectTintG, EffectTintB; // BSEffect/BGEM base RGB × HDR scale

    // Double-sided (NiStencilProperty DRAW_BOTH: flip normals instead of culling)
    public bool IsDoubleSided;

    // NiAlphaProperty: per-mesh blend/test control
    public bool HasAlphaBlend;
    public bool HasAlphaTest;
    public byte AlphaTestThreshold;
    public byte AlphaTestFunction; // 0=ALWAYS..4=GREATER..7=NEVER
    public byte SrcBlendMode; // 0=ONE, 1=ZERO, 6=SRC_ALPHA, 7=INV_SRC_ALPHA, etc.
    public byte DstBlendMode;
    public float MaterialAlpha; // From NiMaterialProperty, 1.0 = opaque
    public NifAlphaRenderMode AlphaRenderMode;

    // Material specular: Blinn-Phong highlight from NiMaterialProperty
    public float Glossiness;
    public float SpecR, SpecG, SpecB;

    // Eye environment map (SLS2057.pso cubemap reflection approximation)
    public bool IsEyeEnvmap;
    public float EnvMapScale;

    // Layer-based render order (engine renders head parts in scene graph order)
    public int RenderOrder;

    // Hair tint from HCLR: SM3002.pso formula 2*(vc*(tint-0.5)+0.5) * accDiffuse * tex
    public bool HasTintColor;
    public float TintR, TintG, TintB;

    // FaceGen selects the source-proven Oblivion SKIN2000 normal/direct/cubic-rim equation.
    public bool IsFaceGen;
}
