using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Collision;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.SpeedTree;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

// CollisionProvenance distinguishes a decoded Havok soup, explicit layer-15 authored-none, and
// absent/unsupported Havok. The latter alone may synthesize visual fallback collision.
// Animation (v32+) carries the keyframe rig for animated statics (banners); the baked Vertices stay
// REST-POSE, so a consumer that ignores it still draws the correct static mesh.
internal sealed record DecodedNifMesh12(
    IReadOnlyList<DecodedSubmesh12> Submeshes,
    Vector3[]? CollisionPositions = null,
    int[]? CollisionTriangles = null,
    HavokCollisionProvenance CollisionProvenance = HavokCollisionProvenance.AbsentOrUnsupported,
    NifMeshAnimation? Animation = null,
    // Source provenance, deliberately distinct from IsParticleCloud: a controller-delayed
    // system can produce no baked cloud while its containing NIF still needs a source decode in live mode.
    bool ContainsParticleSource = false,
    // Actor-generated pixels share this payload's byte-bounded lifetime; never cached as an archive NIF.
    IReadOnlyDictionary<string, DecodedTexture>? GeneratedTextures = null,
    WorldActorMeshProvenance? ActorProvenance = null,
    // The native memory of this model's large vertex blocks, freed when it is on the GPU; null when every one is an array.
    DecodedVertexLease12? VertexLease = null);

internal sealed record DecodedSubmesh12(
    DecodedVertices12 Vertices,
    ushort[] Indices,
    string? DiffuseTexturePath,
    string? NormalMapTexturePath,
    bool HasBump,
    NifAlphaRenderMode AlphaRenderMode,
    bool AlphaBlend,
    bool AlphaTest,
    float AlphaTestThreshold,
    byte AlphaTestFunction,
    byte SrcBlendMode,
    byte DstBlendMode,
    float MaterialAlpha,
    bool DoubleSided,
    bool IsEmissive,
    Vector3 LocalBoundsCenter,
    float LocalBoundsRadius,
    bool IsBillboard,
    // NiMaterialProperty specular: highlight tint + Phong exponent, gated to where the shader enables
    // it (1A). Carried through the decode so it can drive a GPU specular term.
    Vector3 SpecularColor = default,
    float Glossiness = 0f,
    bool SpecularEnabled = false,
    // SpeedTree leaf cards: GPU re-faces each quad to the camera (tangent = card center, bitangent =
    // signed 2D offset).
    bool IsLeafBillboard = false,
    // Effects-folder foliage (e.g. NVSeaPlant02): an alpha-blend shape the engine writes depth for. The
    // reference renderer draws it inline before the water pass with a depth-writing blend PSO so water
    // occludes it from above.
    bool DepthWritingBlend = false,
    // FO4/FO76 material specular map (_s.dds: R = per-texel specular mask). Without it the shader has
    // no mask for BC5 normal maps (no alpha channel) and specular is suppressed rather than uniform —
    // a mask of 1.0 everywhere blows out whole scenes.
    string? SpecularMapTexturePath = null,
    // FO4/FO76 grayscale-to-palette texture + row: the shader replaces diffuse RGB with
    // palette(u: diffuse.G, v: GradientMapV × vertexColor.R).
    string? GradientMapTexturePath = null,
    float GradientMapV = 0f,
    EffectPaletteUse GradientMapUse = EffectPaletteUse.Color,
    // Decal (BGSM decal byte / shader-flags bits 26-27): coplanar overlay geometry drawn with a
    // depth-biased PSO so it wins the depth tie against its backing surface.
    bool IsDecal = false,
    // BGEM effect terms (fo76utils getDiffuseColor_Effect): rgb tint = baseColor × scale;
    // FalloffParams = (startAngle, stopAngle, startOpacity, stopOpacity) — an |N·V| opacity ramp,
    // enabled when HasFalloff (without them, mist blobs render blinding white).
    Vector3 EffectTint = default,
    Vector4 EffectFalloffParams = default,
    bool HasEffectFalloff = false,
    // FO4 cubemap environment mapping (BGSM slot 4): the shader adds cube(reflect(V,N)) ×
    // EnvironmentMapScale × _s.R × g(N·V), mip-selected by smoothness × _s.G
    // (without them, FO4 metal/gloss reads matte).
    string? EnvironmentMapTexturePath = null,
    float EnvironmentMapScale = 0f,
    float EnvironmentMapSmoothness = 0f,
    // TES3 NiUVController constant scroll (waterfalls, lava): UV units/second the renderer applies
    // as a per-draw offset off the animation clock. Zero = static.
    Vector2 UvScrollVelocity = default,
    // CPU skinning inputs for keyframe playback: raw skin-space base geometry + influences
    // + inverse binds, null for unskinned/unanimated submeshes. The baked Vertices are rest-pose.
    NifSubmeshSkin? Skin = null,
    // SpeedTree bark/frond route + per-tree TREE.CNAM time multipliers.
    bool IsSpeedTreeBranch = false,
    Vector2 SpeedTreeWindSpeeds = default,
    // BGSM/BGEM common TileU/TileV flags, normalized to sampler clamp booleans.
    bool ClampTextureU = false,
    bool ClampTextureV = false,
    // Baked particle-cloud marker. The cache derives one center per four-vertex quad and the
    // blended renderer emits a camera-sorted transient index buffer each frame.
    bool IsParticleCloud = false,
    // Authored BSEffect soft-intersection depth in game units. Legacy FNV effects generally leave
    // this zero and are admitted only by NifSoftParticlePolicy's scoped particle/effects fallback.
    float SoftParticleFalloffDepth = 0f,
    // NiControllerSequence → NiAlphaController material-opacity curve, so
    // effects retain their authored fade instead of reverting to full opacity.
    NifMaterialAlphaController? MaterialAlphaController = null,
    // Strict FNV BS34 Havok-lite route. Pivot/axis are already converted from constraint body-local
    // into the extractor's baked root-local frame. Phase remains per placed reference at draw time.
    PhysicsLiteSwayDescriptor? PhysicsLiteSway = null,
    // Rigid node-animated statics (saloon sign chains, mill wheels): baked model-space delta
    // samples for geometry parented to controller-driven nodes without a skin. Applied at draw
    // time exactly like the sway transform (pre-multiplied into instance worlds, global clock).
    NifRigidNodeAnimation? RigidNodeAnimation = null,
    // Source graph for the opt-in live path; a source decode always supplies it.
    ParticleRuntimeDefinition? ParticleRuntime = null,
    // Opt-in .spt runtime-LOD identity.
    SpeedTreeLodMetadata? SpeedTreeLod = null,
    // Classic FO3/FNV Lighting30 material emission (v52+). Kept distinct from IsEmissive:
    // Lighting30 stays scene-lit and optionally masks its emission with the classified glow map.
    bool IsLighting30 = false,
    string? Lighting30GlowMapTexturePath = null,
    Vector3 Lighting30EmissionColor = default,
    float Lighting30EmissionMultiplier = 1f,
    // Exact FO3/FNV property identity. The FNV placement policy separately gates wind/hard-end;
    // this marker exists so the VS can consume raw vertex alpha and restore coverage alpha.
    bool IsTallGrass = false,
    // Classic FO3/FNV PP-lighting environment pass (v54+). Slot 5 is a red-channel custom mask;
    // when absent, the shader uses the normal map's alpha. The final bool preserves bit-21/SLS2058
    // window direction. Kept separate from FO4 BGSM _s data.
    string? ClassicEnvironmentMapTexturePath = null,
    string? ClassicEnvironmentMaskTexturePath = null,
    float ClassicEnvironmentMapScale = 0f,
    bool ClassicEnvironmentMapUsesWindowReflection = false,
    // Classic simple parallax (v55+). Policy has already excluded bit-28 POM and unusable UV/TBN.
    string? ClassicParallaxHeightMapTexturePath = null,
    // Audit-only PC-final SLS1009/SLS1013 identity (v57+), with all-vertex validity in v58,
    // static/effective material scope in v59, transformed-basis preservation in v60, and raw
    // type-1/non-skinned/non-single-pass scope in v62. Active retail ADT reuses it only as a strict
    // ordinary-material/vertex-color discriminator behind its own FNV draw gate.
    FnvClassicBasicShaderMode ClassicBasicShaderMode = FnvClassicBasicShaderMode.None,
    // Stable source-shape provenance (v63+). This is CPU-only identity for diagnostics and future
    // property-associated light observations; -1 means the source block is unavailable.
    int SourceBlockIndex = -1,
    // Authored NiBillboardNode mode (v64+). RotateAboutUp preserves pre-v64 behavior.
    NifBillboardMode BillboardMode = NifBillboardMode.RotateAboutUp,
    // ENGINE z-write rule bit (v68+, decompile-proven — see NifAlphaClassifier): TRUE when the
    // engine turns z-write OFF for this shape (decal / hair flag / NoLighting flags2-bit0-clear);
    // FALSE for lit geometry, which KEEPS z-write even when blended. Metadata-less shapes mirror
    // the legacy DepthWritingBlend. Consumed only by the unified transparency stream's per-draw
    // PSO choice — every stream-off route keeps reading DepthWritingBlend above.
    bool EngineZWriteOff = false,
    // NoLighting Shader Flags bit 31 "zbuffer test": CLEAR ⇒ depth test OFF (v68+). Same
    // stream-only consumer; the authored default 0x82000000 has the bit SET, so this is rare.
    bool DepthTestOff = false,
    // Legacy NiMaterialProperty diffuse for UNTEXTURED shapes (v72+): bound as a pinned 1×1 solid
    // in place of the white fallback (see NifMaterialDiffusePolicy). Null when no material was
    // authored, on FO3+ streams (no diffuse lane), and on emissive shapes (whose specular slot
    // already carries the glow tint — a diffuse base bind would wrongly modulate the glow).
    Vector3? MaterialDiffuse = null,
    // TES3/TES4-era scene-graph NiTextureEffect ENVIRONMENT_MAP with CG_SPHERE_MAP (v79+): the
    // classic env-map texture is a 2D sphere map sampled from the view-space reflection vector,
    // resolved through the ordinary 2D upload path — never the cubemap promotion route. Retail
    // TES4 authors NO such blocks (9,612-NIF sweep 2026-08-19: base + SI + DLC BSAs all zero);
    // the arm lights up for TES3 chrome (glass armor) and modded/runtime-captured TES4 content.
    bool ClassicEnvironmentMapIsSphereMap = false,
    // Bounded Starfield material-Lerp state (v82+ constant, v88+ vertex). Constant LinearTint.xyz
    // is CE2-expanded and W is its weight; vertex Lerp reads raw uploaded RGBA. Neither W is opacity.
    StarfieldMaterialColorRenderState StarfieldMaterialColor = default,
    // Bounded Starfield AlphaSettings state (v83+). Layer-0 slot-2 red drives GREATER cutout;
    // material opacity/blending and tint-Lerp alpha remain separate and are not represented here.
    StarfieldMaterialAlphaRenderState StarfieldMaterialAlpha = default,
    // FO4/FO76 regular-BGSM emissive lane (v86+): slot-2 glow map plus effective RGB
    // (EmissiveColor × EmissiveScale). Zero/null means inactive; it never changes IsEmissive.
    string? BgsmGlowMapTexturePath = null,
    Vector3 BgsmEmissionColor = default,
    SkyrimSurfaceHighlight? SkyrimHighlight = null,
    // The vertices of a Skyrim eye hold the direction from the eyeball's middle (BethesdaViewerSkyrimEyes12).
    bool ReflectsAroundEyeball = false,
    // Skyrim's soft, rim and back light. Skin has the soft light of its own material and leaves this null.
    SkyrimSideLight? SkyrimSideLight = null,
    // Skyrim: the emission is light under the surface's color (RenderableSubmesh.EmissionTakesColor).
    bool EmissionTakesColor = false,
    // Provenance for decoded/native-viewer payloads: default(Vector3) alone cannot tell "effect tint
    // field absent" from an authored/generated exact black tint.
    bool EffectTintSpecified = false,
    // External-emittance is placement state. Decode only the shader eligibility/weight so the
    // world renderer can sample REFR XEMI at draw time without color-keyed mesh variants.
    bool UsesExternalEmittance = false,
    float ExternalEmittanceInfluence = 1f,
    // SLSF2_Tree_Anim or BSLeafAnimNode/BSTreeNode ancestry. VertexColor.w remains raw wind data;
    // TextureState bit 17 makes diffuse alpha times material alpha the sole coverage input.
    bool IsTreeAnimation = false,
    // Generated BNDS identity. VertexColor.w is the quantized displacement weight;
    // flexibility is the exact DNAM value supplied to the recovered shader equation.
    bool IsBendableSplineWind = false,
    float BendableSplineWindFlexibility = 0f,
    // Strict TES4 source/composition eligibility; the normal's live format is read at draw time.
    bool UsesOblivionOrdinarySpecularPolicy = false,
    // Strict TES4 actor Hair only; positive resident LayerMap is sampled independently of BaseMap.
    string? OblivionHairLayerTexturePath = null,
    // FO3/FNV hair permutation from the shape's own shader block (FalloutHairMaterialPolicy). The flag, not a texture
    // path, marks the shape: it selects TextureState.w -7 (SM3002) or -8 (SM3003) and keeps the raw vertex colors so
    // COLOR0.g reaches the shader. Null for every other submesh.
    FalloutHairMaterial? FalloutHair = null,
    // FO3/FNV hair slot-2 LayerMap; shares the TexIndices.z arm and bit 19 with the TES4 layer (the games are exclusive).
    string? FalloutHairLayerTexturePath = null,
    // textures\effects\aniso.dds for a SM3003 shape only (FalloutHair.Specular); carried in TexIndices.w.
    string? FalloutHairAnisoTexturePath = null,
    // Actor-composed original TESV only; never cached as an ordinary archive mesh.
    OriginalSkyrimSkinMaterial? OriginalSkyrimSkin = null,
    // Authored type-6 tint for standalone/actor scenes; VC.g remains the shader's blend weight.
    Vector3? OriginalSkyrimHairTint = null,
    // TES4 rotate-about-up billboards (modes 1 and 5) and Skyrim's rigid ones (modes 2 and 4): the NiBillboardNode's
    // model-space frame, which the card turns about. Null keeps ResolveRotation.
    Matrix4x4? BillboardNodeFrame = null,
    // FO3/FNV BSShaderNoLightingProperty identity (v102+, FNV-SKYFX): the world renderer gives these shapes
    // BSShaderNoLighting's destination-blend fog toggles (ClassicFogRule). From the shader metadata, never IsEmissive.
    bool IsNoLightingShader = false,
    // TES4 NiFlipController on the base map (v103+, design OB-FIRE2): one texture path per frame plus the controller's
    // clock. Null keeps the stored base texture (every other game, and every flip BMT does not play).
    NifFlipbook? Flipbook = null,
    // TES4 FlameNode attachment ordinal (v103+): >= 0 marks a flame carried from a flame STAT into this host mesh; the
    // ordinal keys its per-reference phase (R6) and keeps it out of the visual-soup collision fallback. -1 otherwise.
    int FlameAttachmentOrdinal = -1,
    // Fallout 4 BSLightingShaderProperty surface (v105+, FO4-MATERIALS): constant 1 = (smoothness, specular scale,
    // backlight, rolloff) of the read deferred light pass; the shader draws it under texture-state bit 23. Null for every
    // other draw.
    Vector4? Fallout4Lighting = null,
    // v106 (SF-LAYERS Part B): a Starfield CE2 layer-stack candidate's interpreted stack record (N1's draw), whose
    // vertices then hold the raw .mesh COLOR and whose StarfieldMaterialColor is the base-layer fallback state
    // (ConstantMultiply / VertexMultiply); or the first refusal's text of a refused stack, which draws as today. At most
    // one of the two is set; both null for every other submesh.
    StarfieldLayerStackDraw? StarfieldLayers = null,
    string? StarfieldLayerRefusal = null,
    // Scene-only model-space RBG sampling, independent of original Skyrim skin/tint/lighting.
    // World decode does not opt in.
    bool UsesModelSpaceNormals = false,
    Quaternion? MorrowindSphereRotation = null,
    // Ordinary desktop Fallout 3 / New Vegas BSShaderNoLighting has no scene-depth input.
    bool HasClassicFalloutNoLightingPixels = false,
    // Fallout 3 / New Vegas material emission that plays over time (NifMaterialGlowCollector). Null = static emission.
    NifMaterialGlowAnimation? MaterialGlow = null,
    // Actor-composed Fallout 4 and 76 only: the body color and its weight for a SkinTint surface (texture-state bit 22).
    Vector4? Fallout4SkinTint = null,
    // Fallout 4 and 76 hair (RenderableSubmesh.HasHairLight) and its strand direction texture, which the mesh cache binds
    // through the EffectFalloff lane.
    bool HasHairLight = false,
    // Skyrim's classic environment pass takes the surface's light (RenderableSubmesh.ClassicEnvironmentMapTakesLight).
    bool ClassicEnvironmentMapTakesLight = false,
    string? HairStrandTexturePath = null,
    // Fallout 76: the smoothness and occlusion texture beside the reflectance in SpecularMapTexturePath.
    string? LightingMapTexturePath = null,
    // A placed Starfield decal: the texture whose red is its opacity, and where its picture is in its textures.
    string? DecalOpacityTexturePath = null,
    PlacedDecalUv? DecalUv = null);
