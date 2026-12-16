using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.SpeedTree;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     One geometry block's renderable data with transforms already applied.
/// </summary>
internal sealed class RenderableSubmesh
{
    /// <summary>
    ///     Sentinel <see cref="DiffuseTexturePath" /> marking geometry routed as a placed water
    ///     surface. Most sources author <c>WaterShaderProperty</c> and no diffuse; the bounded TES3
    ///     Vivec classifier also maps one legacy textured signature here. The D3D12 world mesh cache
    ///     diverts the geometry to its dedicated water renderer, while standalone consumers use the
    ///     water fallback texture. Reusing the path string carries the classification through decode
    ///     and persistent caching, but intentionally does not preserve the TES3 source material.
    /// </summary>
    public const string WaterSurfaceTexturePath = "fallout:water-surface";

    /// <summary>Name of the source NiTriShape/NiTriStrips block, if available.</summary>
    public string? ShapeName { get; init; }

    /// <summary>
    ///     Owning NiMaterialProperty's NiObjectNET name, not a later-game external material path.
    ///     NPC composition uses it before GPU decoding; raw meshes do not acquire actor materials.
    /// </summary>
    public string? LegacyMaterialName { get; set; }

    /// <summary>
    ///     Source-verified PC Oblivion body-skin subset: a static base-only legacy skin material
    ///     with authored normals, UVs and tangent extra data. This is provenance, not shader
    ///     selection: NPC composition must still validate resolved textures and current geometry.
    ///     False includes unsupported or malformed source variants, not just non-skin materials.
    /// </summary>
    public bool HasAuthoredOblivionBodySkinInputs { get; set; }

    /// <summary>
    ///     Original base texture family captured with the source eligibility above. Composition
    ///     preserves this provenance even after an actor atlas replaces DiffuseTexturePath, so
    ///     repeated eligibility checks cannot mistake an injected atlas for the authored family.
    /// </summary>
    public string? AuthoredOblivionBodySkinDiffusePath { get; set; }

    /// <summary>
    ///     Exact finite authored ambient RGB of the verified body source. Retained for provenance;
    ///     the bounded SKIN2000 no-color path does not multiply lighting by this material value.
    /// </summary>
    public (float R, float G, float B)? AuthoredOblivionBodySkinAmbientColor { get; set; }

    /// <summary>
    ///     Strict static PC TES4 ordinary legacy source, with no inherited properties/effects or
    ///     secondary normal. A current material/texture check is still required before using the
    ///     resident normal format to constrain specular. Skin, hair and eye sources are excluded.
    /// </summary>
    public bool HasAuthoredOblivionOrdinaryInputs { get; set; }

    /// <summary>Original base path read from that source, retained across texture substitutions.</summary>
    public string? AuthoredOblivionOrdinaryDiffusePath { get; set; }

    /// <summary>X, Y, Z per vertex (length = numVertices * 3).</summary>
    public required float[] Positions { get; init; }

    /// <summary>
    ///     Serialized NiGeometryData NiBound transformed into the same baked mesh-root-local frame
    ///     as <see cref="Positions" />. Null for generated/deformed geometry or malformed authored
    ///     bounds; the reference decoder then derives a deterministic sphere from the vertices.
    /// </summary>
    public NifLocalBounds? LocalBounds { get; set; }

    /// <summary>3 indices per triangle (length = numTriangles * 3).</summary>
    public required ushort[] Triangles { get; init; }

    /// <summary>X, Y, Z per vertex (optional, for shading). Same length as Positions.</summary>
    public float[]? Normals { get; init; }

    /// <summary>U, V per vertex (optional, for texture mapping). Length = numVertices * 2.</summary>
    public float[]? UVs { get; init; }

    /// <summary>R, G, B, A per vertex (optional). Length = numVertices * 4.</summary>
    public byte[]? VertexColors { get; init; }

    /// <summary>
    ///     Bounded CE2 material-colour operation. Constant Lerp preserves expanded RGB plus its
    ///     independent composition weight. Vertex Lerp identifies <see cref="VertexColors" /> as
    ///     shader data whose RGB is the target and whose alpha is the blend weight, not opacity.
    /// </summary>
    public StarfieldMaterialColorRenderState StarfieldMaterialColor { get; init; }

    /// <summary>
    ///     Bounded CE2 AlphaSettings coverage state. This is distinct from material opacity/blend
    ///     and from <c>StarfieldMaterialColor.LinearTint.W</c>, which is a tint-Lerp weight.
    /// </summary>
    public StarfieldMaterialAlphaRenderState StarfieldMaterialAlpha { get; init; }

    /// <summary>
    ///     SF-LAYERS Part B (B13): the external .mesh COLOR stream as decoded (R, G, B, A per vertex, alpha raw),
    ///     independent of the base-colour policy that fills <see cref="VertexColors" />. Transient: the extractor
    ///     sets it on a BSGeometry and clears it on every submesh that does not become a drawn layer stack, so only
    ///     <see cref="StarfieldLayers" />'s draw carries it on. Settable because that clear happens after
    ///     construction; never persisted.
    /// </summary>
    public byte[]? StarfieldMeshVertexColors { get; set; }

    /// <summary>
    ///     SF-LAYERS part-b2 (B1 u): true when the external .mesh holds a second UV array
    ///     (<c>StarfieldMeshFile.Uvs2</c> not null). Read only by the layer-stack decision at extraction; never
    ///     persisted (the draw holds what it decided).
    /// </summary>
    public bool StarfieldMeshHasSecondUvSet { get; set; }

    /// <summary>
    ///     SF-LAYERS Part B: the Starfield CE2 layer stack decided once at extraction (B1), set only for a Starfield
    ///     <c>.mat</c> whose stack has at least two authored layers (Part A's <c>Layers.Count</c>). Either the
    ///     draw (with the raw .mesh COLOR and the base-layer fallback state of B17) or the first refusal's text, in
    ///     which case the submesh draws as today. Null for every other submesh.
    /// </summary>
    public StarfieldLayerStackSource? StarfieldLayers { get; set; }

    /// <summary>
    ///     Three floats a vertex: the direction in which the texture's U grows, which the red of a normal map tilts the
    ///     surface along. Optional, and as long as Positions. A NIF stores it second: nif.xml calls it the bitangent,
    ///     in the arrays of NiGeometryData and in BSVertexData.
    /// </summary>
    public float[]? Tangents { get; set; }

    /// <summary>
    ///     Three floats a vertex: the direction in which the texture's V grows (down the picture), which the green of a
    ///     normal map tilts the surface along. Optional, and as long as Positions. A NIF stores it first, as nif.xml's
    ///     tangent.
    /// </summary>
    public float[]? Bitangents { get; set; }

    /// <summary>Diffuse texture path resolved from shader properties (e.g., "textures\architecture\foo.dds").</summary>
    public string? DiffuseTexturePath { get; set; }

    /// <summary>
    ///     Clamp the diffuse/material texture on U instead of wrapping it. FO4/FO76 external
    ///     materials author this as the inverse of the BGSM/BGEM <c>TileU</c> flag.
    /// </summary>
    public bool ClampTextureU { get; set; }

    /// <summary>
    ///     Clamp the diffuse/material texture on V instead of wrapping it. FO4/FO76 external
    ///     materials author this as the inverse of the BGSM/BGEM <c>TileV</c> flag.
    /// </summary>
    public bool ClampTextureV { get; set; }

    /// <summary>Normal map texture path resolved from shader properties (slot 1).</summary>
    public string? NormalMapTexturePath { get; set; }

    /// <summary>Original-TESV actor skin only; null retains every existing material route.</summary>
    public OriginalSkyrimSkinMaterial? OriginalSkyrimSkin { get; set; }

    /// <summary>
    ///     FO4/FO76 specular map path (<c>_s.dds</c>: R = per-texel specular mask) from the BGSM
    ///     material (slot 6 on FO4, slot 8 reflectance on FO76). Null for games whose mask rides the
    ///     normal map's alpha (FNV DXT5) or when the material has no specular texture.
    /// </summary>
    public string? SpecularMapTexturePath { get; set; }

    /// <summary>
    ///     FO4/FO76 grayscale-to-palette texture (BGSM slot 3), or null. The shader replaces the
    ///     diffuse RGB with <c>palette.Sample(u: diffuse.G, v: GradientMapV × vertexColor.R)</c> —
    ///     without it, palette-tinted assets render their authoring base (FO4's lavender bricks).
    /// </summary>
    public string? GradientMapTexturePath { get; set; }

    /// <summary>Palette row for the grayscale-to-palette lookup (0–1); meaningless when the map is null.</summary>
    public float GradientMapV { get; set; }

    /// <summary>What <see cref="GradientMapTexturePath" /> gives the surface; Skyrim's effects may take their opacity from it.</summary>
    public EffectPaletteUse GradientMapUse { get; set; } = EffectPaletteUse.Color;

    /// <summary>
    ///     Whether <see cref="GradientMapV" /> is the row a material swap stores for this material. It wins over the
    ///     row of the base record (<c>BGSModelMaterialSwap::Apply</c>, 1.10.155).
    /// </summary>
    public bool HasSwapGradientMapV { get; set; }

    /// <summary>
    ///     FO4/FO76 regular-BGSM glow texture (material slot 2), when the material's emissive term
    ///     is active. This is distinct from classic Lighting30's similarly numbered glow-map lane.
    /// </summary>
    public string? BgsmGlowMapTexturePath { get; set; }

    /// <summary>
    ///     Effective FO4/FO76 regular-BGSM emissive RGB: authored emissive color multiplied by its
    ///     authored scale. Zero, with <see cref="BgsmGlowMapTexturePath" /> null, means inactive.
    /// </summary>
    public Vector3 BgsmEmissionColor { get; set; }

    /// <summary>
    ///     True for Skyrim: <see cref="BgsmEmissionColor" /> is light that the surface's color takes
    ///     (<see cref="SkyrimSurfaceGlow" />), where Fallout 4 and 76 add it to the finished color.
    /// </summary>
    public bool EmissionTakesColor { get; set; }

    /// <summary>
    ///     The <c>_l.dds</c> texture of a Fallout 76 surface (red = smoothness, green = occlusion), or null. Set only
    ///     together with <see cref="SpecularMapTexturePath" />, which then holds the reflectance texture <c>_r.dds</c>.
    /// </summary>
    public string? LightingMapTexturePath { get; set; }

    /// <summary>
    ///     True for Fallout 4 and 76 hair: the sun lights it along the strands of <see cref="HairStrandTexturePath" />.
    /// </summary>
    public bool HasHairLight { get; set; }

    /// <summary>The strand direction texture (<c>_f.dds</c>) of a <see cref="HasHairLight" /> surface, or null.</summary>
    public string? HairStrandTexturePath { get; set; }

    /// <summary>
    ///     FO4 environment/cubemap texture (BGSM slot 4 — typically
    ///     <c>shared\cubemaps\mipblur_defaultoutside1.dds</c>), or null. The shader adds
    ///     <c>cube(reflect(V,N)) × EnvironmentMapScale × _s.R × g(N·V)</c> — the dominant FO4
    ///     "shiny" term; without it metal/gloss reads as matte diffuse.
    /// </summary>
    public string? EnvironmentMapTexturePath { get; set; }

    /// <summary>
    ///     Environment reflection strength: fo76utils <c>min(envScale × specular strength, 8)</c>.
    ///     0 disables the term. Distinct from the FNV eye-cubemap <see cref="EnvMapScale" />.
    /// </summary>
    public float EnvironmentMapScale { get; set; }

    /// <summary>
    ///     Material specular smoothness (0–1) for the env term's gloss: selects the cube mip
    ///     ((1−smoothness)·maxMip) and the geometry factor, per-texel modulated by the
    ///     <c>_s</c> map's G channel in the shader (fo76utils drawPixel_FO4).
    /// </summary>
    public float EnvironmentMapSmoothness { get; set; }

    /// <summary>
    ///     FO3/FNV classic PP-lighting environment cubemap (texture-set slot 4), or null. This is a
    ///     distinct additive shader pass whose mask comes from slot 5 red, falling back to the normal
    ///     map alpha; it must not inherit FO4's <c>_s</c> mask/smoothness semantics.
    /// </summary>
    public string? ClassicEnvironmentMapTexturePath { get; set; }

    /// <summary>Optional FO3/FNV custom environment mask (texture-set slot 5, red channel).</summary>
    public string? ClassicEnvironmentMaskTexturePath { get; set; }

    /// <summary>Authored classic <c>BSShaderProperty.EnvMapScale</c>; zero disables the pass.</summary>
    public float ClassicEnvironmentMapScale { get; set; }

    /// <summary>
    ///     True for BSShaderFlags bit 21 (Window_Environment_Mapping). It selects SLS2058
    ///     <c>ENVMAP_W</c>, whose incident-vector sign is opposite the ordinary SLS2057 pass.
    /// </summary>
    public bool ClassicEnvironmentMapUsesWindowReflection { get; set; }

    /// <summary>
    ///     True when <see cref="ClassicEnvironmentMapTexturePath" /> is a TES3/TES4-era scene-graph
    ///     <c>NiTextureEffect</c> ENVIRONMENT_MAP with CG_SPHERE_MAP: a 2D sphere map sampled from
    ///     the view-space reflection vector through the ordinary 2D texture route — never the
    ///     cubemap promotion path. See <see cref="Materials.NifTextureEffectEnvironmentPolicy" />.
    /// </summary>
    public bool ClassicEnvironmentMapIsSphereMap { get; set; }

    /// <summary>
    ///     True for Skyrim, whose reflection is multiplied by the light that reaches the surface. Fallout 3 and New Vegas
    ///     add theirs unlit.
    /// </summary>
    public bool ClassicEnvironmentMapTakesLight { get; set; }

    /// <summary>Model-space effect orientation for an opaque TES3 base-only sphere pass.</summary>
    public Quaternion? MorrowindSphereRotation { get; set; }

    /// <summary>
    ///     FO3/FNV simple PP-lighting height map (texture-set slot 3), or null. This is populated
    ///     only when bit 11 is set, bit 28 (POM) is clear, and the mesh has usable UV/TBN data.
    /// </summary>
    public string? ClassicParallaxHeightMapTexturePath { get; set; }

    /// <summary>
    ///     True when the material marks this shape a decal — coplanar overlay geometry (grime,
    ///     cracks, posters) the engine draws with a depth bias over the surface underneath. Sources:
    ///     the BGSM/BGEM decal byte (FO4/FO76 material files) and shader-flags bits 26/27
    ///     (Decal / Dynamic_Decal — same bit positions in FO3/FNV BSShaderFlags and Skyrim+ SLSF1).
    ///     Without the bias these shapes z-fight their backing surface.
    /// </summary>
    public bool IsDecal { get; set; }

    /// <summary>
    ///     Effect-shader color tint: inline Skyrim BSEffect / BGEM base color × base color scale,
    ///     multiplied into the source texture RGB. (1,1,1) for non-effect materials.
    /// </summary>
    public (float R, float G, float B) EffectTint { get; set; } = (1f, 1f, 1f);

    /// <summary>
    ///     True when the source shader carries External_Emittance. The placed REFR's XEMI source is
    ///     resolved at draw time so weather-backed colors can follow the clock without re-decoding.
    /// </summary>
    public bool UsesExternalEmittance { get; set; }

    /// <summary>BSEffect LightingInfluence blend weight; classic properties use one.</summary>
    public float ExternalEmittanceInfluence { get; set; } = 1f;

    /// <summary>
    ///     Effect view-angle falloff (BGEM): opacity ramps StartOpacity→StopOpacity as |N·V| crosses
    ///     StartAngle→StopAngle (both stored as cosines). Null when the material has no falloff —
    ///     the term that fades effect planes at grazing angles; without it crossed-plane mist blobs
    ///     render every plane at full opacity (blinding additive blooms).
    /// </summary>
    public (float StartAngle, float StopAngle, float StartOpacity, float StopOpacity)? EffectFalloff { get; set; }

    /// <summary>
    ///     Authored scene-depth intersection falloff in game units. Currently sourced from the
    ///     inline Skyrim-family BSEffectShaderProperty when SLSF1_Soft_Effect is set; zero means the
    ///     source format supplied no usable soft depth and the narrowly-scoped runtime policy may
    ///     choose an engine-family fallback for particle/effects geometry; a negative one keeps hard edges.
    /// </summary>
    public float SoftParticleFalloffDepth { get; set; }

    /// <summary>Shader property metadata resolved from the source NIF.</summary>
    public NifShaderTextureMetadata? ShaderMetadata { get; init; }

    /// <summary>
    ///     True if this submesh uses BSShaderNoLightingProperty (self-illuminated, e.g., neon signs), or a TES4
    ///     lighting-mode-0 NiVertexColorProperty (<see cref="LegacyEmissiveSource" />).
    /// </summary>
    public bool IsEmissive { get; set; }

    /// <summary>
    ///     The TES4 lighting-mode-0 route (design FIRE-1 part A; Oblivion.exe's fixed-function state, D-2): the
    ///     material emissive or the vertex color lights the texture, no scene light. None keeps the shader-property
    ///     emissive rules.
    /// </summary>
    public NifLegacyEmissiveSource LegacyEmissiveSource { get; set; }

    /// <summary>True if BSShaderFlags2 bit 5 (Vertex_Colors) is set, meaning vertex colors should modulate the texture.</summary>
    public bool UseVertexColors { get; init; }

    /// <summary>
    ///     The effective NiZBufferProperty Flags of a NetImmerse 4.0.0.2 (Morrowind) shape with no shader metadata, or
    ///     null for every other shape and a Morrowind shape without one (MW-K8 rule R1;
    ///     <see cref="Materials.NifTes3FixedFunctionPolicy" />). Read by the transparency stream's z-write and depth-test
    ///     choice (<see cref="Inspection.NifAlphaClassifier" />).
    /// </summary>
    public ushort? Tes3ZBufferFlags { get; set; }

    /// <summary>
    ///     True for every NetImmerse 4.0.0.2 (Morrowind) shape: Morrowind.exe never enables specular from a NIF (MW-K8
    ///     rule R3), so <see cref="Materials.NifSpecularPolicy" /> and the CPU rasterizer draw no highlight whatever the
    ///     material's specular color.
    /// </summary>
    public bool EngineSpecularOff { get; set; }

    /// <summary>
    ///     The read Fallout 4 BSLightingShaderProperty surface (FO4-MATERIALS: the material precedence of
    ///     <see cref="Fallout4MaterialPrecedence" /> and the light-pass scalars), or null for every other game and shape.
    ///     When set, the D3D12 decoder binds the resolved smooth/spec map whatever <see cref="Materials.NifSpecularPolicy" />
    ///     says and draws the read Fallout 4 lighting (the shader's texture-state bit 23). The record is immutable, so
    ///     copies share it.
    /// </summary>
    public Fallout4ResolvedLightingMaterial? Fallout4Material { get; set; }

    /// <summary>
    ///     True for a Fallout 76 surface whose material sets SkinTint, in a material file or in a stored head: skin that
    ///     takes an actor's body color.
    /// </summary>
    public bool IsFallout76Skin { get; set; }

    /// <summary>
    ///     The actor's body color (rgb) and its weight (alpha) on a Fallout 4 or 76 skin surface, or null. Set only on an
    ///     assembled actor (<see cref="NpcAssembly.Fallout4ActorSkinTint" />), never by the mesh itself.
    /// </summary>
    public Vector4? Fallout4SkinTint { get; set; }

    /// <summary>
    ///     True when the vertex-color alpha channel is authored opacity. False keeps the raw channel
    ///     available as non-opacity shader data while render/export consumers substitute opaque alpha.
    ///     FO3/FNV <c>TallGrassShaderProperty</c> uses this channel as wind amplitude, not coverage.
    /// </summary>
    public bool UseVertexAlphaForOpacity { get; set; } = true;

    /// <summary>
    ///     True when the source lighting shader declares SLSF2_Tree_Anim, or when formats without
    ///     readable shader flags place the shape below <c>BSLeafAnimNode</c>/<c>BSTreeNode</c>.
    ///     Its raw vertex alpha is TREE_ANIM wind data; diffuse alpha times material alpha alone
    ///     controls pixel coverage. This is distinct from procedural SpeedTree geometry.
    /// </summary>
    public bool IsTreeAnimation { get; set; }

    /// <summary>True if NiStencilProperty DrawMode is DRAW_BOTH (3), meaning both sides should be rendered.</summary>
    public bool IsDoubleSided { get; set; }

    /// <summary>True if NiAlphaProperty flags bit 0 is set (alpha blending enabled).</summary>
    public bool HasAlphaBlend { get; set; }

    /// <summary>True if NiAlphaProperty flags bit 9 is set (alpha testing enabled).</summary>
    public bool HasAlphaTest { get; set; }

    /// <summary>Alpha test threshold (0-255). Pixels with alpha &lt;= this value are discarded. Default 128 per NIF spec.</summary>
    public byte AlphaTestThreshold { get; set; } = 128;

    /// <summary>
    ///     Alpha test comparison function from NiAlphaProperty bits 10-12.
    ///     0=ALWAYS, 1=LESS, 2=EQUAL, 3=LEQUAL, 4=GREATER, 5=NOTEQUAL, 6=GEQUAL, 7=NEVER.
    ///     Default 4 (GREATER) matches the standard renderer semantics (pass if a &gt; threshold).
    /// </summary>
    public byte AlphaTestFunction { get; set; } = 4;

    /// <summary>Source blend factor from NiAlphaProperty bits 1-4 (default 6 = SRC_ALPHA).</summary>
    public byte SrcBlendMode { get; set; } = 6;

    /// <summary>Dest blend factor from NiAlphaProperty bits 5-8 (default 7 = INV_SRC_ALPHA).</summary>
    public byte DstBlendMode { get; set; } = 7;

    /// <summary>
    ///     Material alpha from NiMaterialProperty/BGSM/BGEM. Authored values above 1 are retained for
    ///     the effect pipeline; values below 1 trigger alpha blending.
    /// </summary>
    public float MaterialAlpha { get; set; } = 1f;

    /// <summary>
    ///     Optional manager-driven NiAlphaController bound to this submesh's NiMaterialProperty.
    ///     The GPU renderer samples it from the shared animation clock and multiplies the result by
    ///     <see cref="MaterialAlpha" />. Null keeps the ordinary static-material path byte-identical.
    /// </summary>
    public NifMaterialAlphaController? MaterialAlphaController { get; set; }

    /// <summary>
    ///     Optional source-authored base-map flipbook for standalone model playback. The stored
    ///     diffuse remains the fallback; clone and decoded-viewer boundaries snapshot the mutable arrays.
    /// </summary>
    public NifFlipbook? Flipbook { get; set; }

    /// <summary>Material glossiness from NiMaterialProperty. Fallout 3 / New Vegas commonly default this to 10.</summary>
    public float MaterialGlossiness { get; init; } = 10f;

    /// <summary>Material specular color from NiMaterialProperty (RGB, 0-1). Controls specular highlight tint and intensity.</summary>
    public (float R, float G, float B) SpecularColor { get; init; } = (0, 0, 0);

    /// <summary>
    ///     Legacy NiMaterialProperty diffuse color (BsVersion &lt; 26 — TES3/TES4-era streams only),
    ///     carried so UNTEXTURED shapes can bind it as their base color instead of the opaque-white
    ///     fallback (e.g. SewerExitGateExterior01's authored-black 'Plane02'). Null when the shape
    ///     has no NiMaterialProperty or the stream is FO3+ (whose materials have no diffuse lane).
    /// </summary>
    public (float R, float G, float B)? MaterialDiffuse { get; set; }

    /// <summary>True if BSShaderFlags bit 17 (Eye_Environment_Mapping = 0x20000) is set.</summary>
    public bool IsEyeEnvmap { get; set; }

    /// <summary>Exact stock TES4 eye provenance, assigned only by actor eye preparation.</summary>
    internal bool HasReviewedOblivionEyeSource { get; set; }

    /// <summary>Stored eye NiBound, carried through attachment transforms independently of FaceGen deformation.</summary>
    internal NifLocalBounds? OblivionEyeBounds { get; set; }

    /// <summary>BSShaderProperty EnvMapScale — controls eye cubemap reflection strength. Typical 0.5-1.0.</summary>
    public float EnvMapScale { get; init; }

    /// <summary>
    ///     Render order for layer-based compositing (engine renders head parts in scene graph order).
    ///     0 = head (default), 1 = hair, 2 = eyes. Higher layers render after lower layers.
    /// </summary>
    public int RenderOrder { get; set; }

    /// <summary>
    ///     Multiplicative tint color (R, G, B in 0-1 range). Applied to texture color during rasterization.
    ///     Used for hair color tinting (engine applies HCLR as shader uniform on hair/eyebrow/beard submeshes).
    ///     Null = no tint (1.0 multiplier).
    /// </summary>
    public (float R, float G, float B)? TintColor { get; set; }

    /// <summary>
    ///     True for Oblivion actor hair assembled for the retail SM3002/HAIR material family.
    ///     This is explicit because its stock metadata-less NiMaterialProperty must not be inferred
    ///     as the generic white-specular material used by later shader-property NIFs.
    /// </summary>
    public bool UsesClassicHairMaterial { get; set; }

    /// <summary>
    ///     FO3/FNV hair permutation (SM3002, or SM3003 with the AnisoMap lobe) read from the shape's own shader
    ///     block by <see cref="FalloutHairMaterialPolicy" />, or null for every other shape. It carries the slot-2
    ///     LayerMap path; slot 0 may still be replaced by the actor's HAIR record, as the engine does.
    /// </summary>
    public FalloutHairMaterial? FalloutHair { get; set; }

    /// <summary>Exact static TES4 Hair source with authored green/alpha equal to one.</summary>
    public bool HasAuthoredOblivionHairLayerInputs { get; set; }

    /// <summary>Actor-selected diffuse family associated with the optional SM3 hair layer.</summary>
    public string? OblivionHairLayerDiffusePath { get; set; }

    /// <summary>Independent SM3 LayerMap, never specular or coverage data.</summary>
    public string? OblivionHairLayerTexturePath { get; set; }

    /// <summary>
    ///     True if this submesh uses the classic FaceGen skin shader. Deterministic head rendering
    ///     and the native Oblivion Actors viewer use this explicit identity to select the retail
    ///     SKIN2000 normal/direct/cubic-rim lighting specialization.
    /// </summary>
    public bool IsFaceGen { get; set; }

    /// <summary>Original stock TES4 head maps; the composed diffuse remains the CPU/export input.</summary>
    internal ClassicSkinAuthoredAlbedo? AuthoredSkinAlbedo { get; set; }

    /// <summary>
    ///     Legacy sampled color retained from the sibling <c>_sk</c> texture for descriptor
    ///     provenance. Retail Oblivion SKIN2000 has no subsurface sampler or transmission term, so
    ///     the classic-skin specialization deliberately does not consume this value.
    /// </summary>
    public (float R, float G, float B) SubsurfaceColor { get; set; }

    /// <summary>
    ///     Animated emissive color from NiMaterialColorController (TC_SELF_ILLUM or TC_DIFFUSE).
    ///     When set, the submesh is treated as self-illuminated with this color applied additively.
    ///     Extracted from the first keyframe of the controller's NiPosData.
    /// </summary>
    public (float R, float G, float B)? AnimatedEmissiveColor { get; set; }

    /// <summary>
    ///     The material emission that plays by itself on a placed Fallout 3 / New Vegas object, sampled from the shared
    ///     animation clock. Null keeps the static emission.
    /// </summary>
    public NifMaterialGlowAnimation? MaterialGlow { get; set; }

    /// <summary>
    ///     Static material emissive glow color (NiMaterialProperty Emissive Color × Emissive Mult),
    ///     read for self-illuminated (SHADER_NOLIGHTING / effect) shapes. This IS the engine's glow
    ///     color — the diffuse of such shapes is typically a white gradient sheet the emissive tints
    ///     (NV_BarrelPile03's goo: white shadefade01.dds × green (0.05, 1, 0) × 2 — without this the
    ///     glow renders clipped white). Null when the shape has no NiMaterialProperty (render as-is).
    /// </summary>
    public (float R, float G, float B)? EmissiveColor { get; set; }

    /// <summary>
    ///     Raw selected emittance for a standard FO3/FNV Lighting30 material (NiMaterialProperty,
    ///     or resolved XEMI when External_Emittance is set). Unlike <see cref="EmissiveColor" />,
    ///     this remains scene-lit and is folded into the shader's ambient term (or multiplied by
    ///     <see cref="Lighting30GlowMapTexturePath" />). Null means no source was available.
    /// </summary>
    public (float R, float G, float B)? Lighting30EmissionColor { get; set; }

    /// <summary>
    ///     Explicit classic Lighting30 route. Kept even when the authored emission is black and no
    ///     glow map is present so downstream code never infers shader identity from color values.
    /// </summary>
    public bool IsLighting30 { get; set; }

    /// <summary>
    ///     NiMaterialProperty Emissive Mult kept separate from the raw Lighting30 color: the engine
    ///     applies it only in HDR mode. XEMI replaces only RGB and retains this material multiplier.
    /// </summary>
    public float Lighting30EmissionMultiplier { get; set; } = 1f;

    /// <summary>
    ///     Standard Lighting30 GlowMap (classic PP texture-set slot 2). Hair and FaceGen also use
    ///     slot 2, so this is populated only by <see cref="NifLighting30EmissionPolicy" />.
    /// </summary>
    public string? Lighting30GlowMapTexturePath { get; set; }

    /// <summary>
    ///     Constant UV scroll velocity (UV units/second) resolved from a TES3-era NiUVController
    ///     looping ramp (waterfalls, lava). Zero = no scroll. The renderer applies
    ///     <c>uv += frac(velocity × animClock)</c> as a per-draw constant — the authored UVs stay
    ///     untouched, so a renderer without an animation clock draws the static base frame.
    /// </summary>
    public Vector2 UvScrollVelocity { get; set; }

    /// <summary>
    ///     Pre-skinning vertex positions in world space (same layout as <see cref="Positions" />).
    ///     Populated only for skinned submeshes; used by boundary vertex stitching to identify
    ///     coincident vertices across different source NIFs, then cleared after stitching.
    /// </summary>
    public float[]? BindPosePositions { get; set; }

    /// <summary>
    ///     Path of the source NIF file this submesh was extracted from.
    ///     Used by boundary vertex stitching to distinguish cross-NIF seams from within-NIF geometry.
    /// </summary>
    public string? SourceNifPath { get; set; }

    /// <summary>
    ///     Block index of the source NiTriShape/NiTriStrips in the NIF file.
    ///     Used to partition submeshes by attachment group without re-extracting.
    /// </summary>
    public int SourceBlockIndex { get; set; } = -1;

    /// <summary>
    ///     Sky-dome classification when this submesh came from a <c>SkyShaderProperty</c> (FO3/FNV) or
    ///     <c>BSSkyShaderProperty</c> (Skyrim+) — i.e. it's a layer of a climate sky NIF (atmosphere /
    ///     stars / clouds). Null for ordinary world geometry. The sky renderer keys blend + texture-source
    ///     off this (gradient for SKY, additive for STARS, alpha + weather-override for CLOUDS), so the
    ///     decision is driven by the real NIF data, not a per-game heuristic. <see cref="DiffuseTexturePath" />
    ///     holds the layer's baked texture (empty for the gradient atmosphere layer).
    /// </summary>
    public SkyObjectType? SkyType { get; set; }

    /// <summary>
    ///     True if this submesh's geometry sat under a <c>NiBillboardNode</c> in the source NIF
    ///     (e.g. the smoke glow under "billboardUp" in effects\NVashpile01.NIF). The billboard node's
    ///     own rotation is dropped during the bake (only its translation is kept) so the renderer can
    ///     re-aim the quad at the camera per frame instead of using the baked-in orientation. Only set
    ///     when the caller opts in via <c>NifGeometryExtractor.Extract(collectBillboards: true)</c>.
    /// </summary>
    public bool IsBillboard { get; set; }

    /// <summary>
    ///     Camera-facing rule authored by the containing <c>NiBillboardNode</c>. Skyrim fire commonly
    ///     uses <see cref="NifBillboardMode.AlwaysFaceCenter" />, which must pitch as well as yaw;
    ///     treating every node as rotate-about-up collapses its flame cards into a flat glow.
    /// </summary>
    public NifBillboardMode BillboardMode { get; set; } = NifBillboardMode.RotateAboutUp;

    /// <summary>
    ///     TES4: the model-space transform of the nearest <c>NiBillboardNode</c>, its own local rotation
    ///     included, for modes 1 and 5, which Oblivion.exe faces in this frame (NiBillboardNode::RotateToCamera,
    ///     design FIRE-1 D-5). The bake still strips the node's rotation; the renderer turns the card about the
    ///     node origin through <c>NifBillboardFacing.ResolveNodeFrameWorld</c>. Skyrim: the same for the rigid modes 2
    ///     and 4, which take the camera's axes, as the frame that the vertices were baked in, its rotation dropped. Null
    ///     keeps <c>NifBillboardFacing.ResolveRotation</c> (Fallout 3, New Vegas and every other mode).
    /// </summary>
    public Matrix4x4? BillboardNodeFrame { get; set; }

    /// <summary>
    ///     True for SpeedTree leaf cards: each quad is a camera-facing billboard (SpeedTree RT builds
    ///     leaf cards CPU-side as flat 2D corner offsets around a center — <c>CLeafGeometry::Update</c> —
    ///     and re-faces them to the camera per frame). The GPU does the equivalent in the vertex shader:
    ///     the per-vertex <see cref="Tangents" /> carry the card CENTER (mesh-local) and
    ///     <see cref="Bitangents" /> the signed 2D card-space corner offset <c>(±halfW, ±halfH, 0)</c>, so
    ///     the VS reconstructs <c>worldCenter + camRight·off.x + camUp·off.y</c>. Distinct from
    ///     <see cref="IsBillboard" />, which re-aims a WHOLE submesh as one rigid quad.
    /// </summary>
    public bool IsLeafBillboard { get; set; }

    /// <summary>
    ///     True for a baked particle cloud whose vertices are four-vertex camera-facing quads.
    ///     Unlike SpeedTree leaf cards, particle quads must also be depth-sorted independently
    ///     inside the submesh each frame. The per-quad center is carried in the first vertex's
    ///     tangent (the same center used by the billboard vertex-shader route).
    /// </summary>
    public bool IsParticleCloud { get; set; }

    /// <summary>
    ///     Non-persisted legacy particle source for the opt-in live D3D12 path. Null for ordinary geometry
    ///     and for renderers that consume only the static baked arrays above.
    /// </summary>
    public ParticleRuntimeDefinition? ParticleRuntime { get; set; }

    /// <summary>
    ///     True for SpeedTree bark/frond geometry carrying the specialized branch-wind payload.
    ///     Tangent direction/length encodes TBN + matrix slot, bitangent direction/length encodes
    ///     TBN + wind weight; the general vertex format remains unchanged.
    /// </summary>
    public bool IsSpeedTreeBranch { get; set; }

    /// <summary>TREE CNAM (RockSpeed, RustleSpeed), applied per SpeedTree batch.</summary>
    public Vector2 SpeedTreeWindSpeeds { get; set; } = Vector2.One;

    /// <summary>
    ///     Non-persisted identity for one component of the temporary opt-in SpeedTree runtime-LOD
    ///     sequence. Null on the established single-LOD path and on ordinary NIF geometry.
    /// </summary>
    public SpeedTreeLodMetadata? SpeedTreeLod { get; set; }

    public int VertexCount => Positions.Length / 3;
    public int TriangleCount => Triangles.Length / 3;
}

/// <summary>
///     SF-LAYERS Part B (item 7): a submesh's Starfield layer stack as extraction decided it. Exactly one of
///     <paramref name="Draw" /> and <paramref name="Refusal" /> is set. With a refusal the other two members are unused
///     (null and <c>default</c>) and the submesh draws as today; the refusal is recorded later by the mesh cache, not
///     logged at extraction.
/// </summary>
/// <param name="Draw">The accepted stack (<c>StarfieldBlenderParameterMap.TryBuild</c>), or null when refused.</param>
/// <param name="Refusal">The first failed eligibility check's text (B1), or null when drawn.</param>
/// <param name="RawVertexColors">
///     The raw .mesh COLOR (R, G, B, A per vertex) the candidate's vertex buffer carries (B13); null when the mesh
///     has no COLOR stream (the decoder then writes white) or when refused.
/// </param>
/// <param name="BaseFallback">The base-layer fallback state of B17 (never None for a drawn stack).</param>
internal sealed record StarfieldLayerStackSource(
    StarfieldLayerStackDraw? Draw,
    string? Refusal,
    byte[]? RawVertexColors,
    StarfieldMaterialColorRenderState BaseFallback);
