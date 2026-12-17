#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.SpeedTree;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>One submesh of a cached reference mesh: its GPU vertex/index buffer views, diffuse/normal texture entries, and packed alpha/render state.</summary>
internal sealed class CachedSubmesh12
{
    internal const float StarfieldConstantLerpTextureState = -2f;
    internal const float StarfieldVertexLerpTextureState = -3f;
    internal const float OriginalSkyrimHairTextureState = -4f;

    /// <summary>
    ///     SF-LAYERS B17: a layer-stack candidate's base-layer fallback with a constant Multiply tint, carried in the
    ///     EffectFalloff lane (the vertex buffer holds the raw COLOR, whose alpha is never coverage under this tag).
    /// </summary>
    internal const float StarfieldConstantMultiplyTextureState = -5f;

    /// <summary>
    ///     SF-LAYERS B17: a layer-stack candidate's base-layer fallback with a vertex Multiply tint (sample x vertex
    ///     rgb; the vertex alpha is never coverage under this tag).
    /// </summary>
    internal const float StarfieldVertexMultiplyTextureState = -6f;
    internal const uint StarfieldOpacityTextureFlag = 1u << 15;
    internal const uint BgsmEmissionTextureFlag = 1u << 16;
    internal const uint TreeAnimationTextureFlag = 1u << 17;
    internal const uint BendableSplineWindTextureFlag = 1u << 18;

    /// <summary>
    ///     Texture-state bit 23: the draw is a Fallout 4 BSLightingShaderProperty surface whose lighting is the read
    ///     Fallout4.exe light pass (FO4-MATERIALS; reference.frag.hlsl IsFallout4Lighting). Bits 19 to 22 are taken by
    ///     the TES4 hair layer, original Skyrim skin/Facegen and independent model-normal routing.
    /// </summary>
    internal const uint Fallout4LightingTextureFlag = 1u << 23;

    /// <summary>
    ///     Texture-state bit 22 without bit 20: the EffectFalloff lane holds an actor's body color and its weight for a
    ///     Fallout 4 (bit 23) or Fallout 76 skin surface (reference.frag.hlsl, Fo4SkinTint). With bit 20 the bit marks an
    ///     original Skyrim Facegen head.
    /// </summary>
    internal const uint Fallout4SkinTintTextureFlag = 1u << 22;

    private Vector4 _textureState;
    private bool _textureStateCached;

    public required VertexBufferView VertexBufferView { get; init; }
    public required IndexBufferView IndexBufferView { get; init; }
    public required int IndexCount { get; init; }
    public required GpuTextureCache12.Entry Diffuse { get; init; }
    public required GpuTextureCache12.Entry Normal { get; init; }

    /// <summary>
    ///     Exact source <c>.mat</c> identity for a Starfield material, before diffuse/normal slot
    ///     resolution. Null for every other material family. Keeping the material name separate from
    ///     the resolved texture entries prevents a diffuse DDS from being mistaken for evidence that
    ///     this submesh came through the audited Starfield material route.
    /// </summary>
    public required string? StarfieldMaterialPath { get; init; }

    /// <summary>
    ///     Persistent CE2 material-colour state. Constant Lerp reuses the Starfield-only
    ///     uEffectFalloff lane. Vertex Lerp consumes the uploaded vertex alpha. Both W values are
    ///     blend weights and never contribute to output opacity.
    /// </summary>
    public StarfieldMaterialColorRenderState StarfieldMaterialColor { get; init; }

    /// <summary>
    ///     Persistent CE2 AlphaSettings cutout state. Its threshold and slot-2 coverage are separate
    ///     from material-colour Lerp alpha and never select the blended draw stream.
    /// </summary>
    public StarfieldMaterialAlphaRenderState StarfieldMaterialAlpha { get; init; }

    /// <summary>
    ///     CE2 layer-0 texture-set slot 2. Its RED channel drives coverage for the bounded static
    ///     AlphaSettings path; it shares TexIndices.z only with mutually-exclusive material routes.
    /// </summary>
    public GpuTextureCache12.Entry? StarfieldOpacity { get; init; }

    /// <summary>Where a placed Starfield decal's picture is in its textures; null for everything else.</summary>
    public PlacedDecalUv? DecalUv { get; init; }

    /// <summary>
    ///     SF-LAYERS Part B: the accepted layer stack this submesh draws and the upper-layer and mask entries its build
    ///     acquired, or null (no stack, a refused stack, or one the texture budget refused). Layer 0 is
    ///     <see cref="Diffuse" /> and <see cref="Normal" />. Until its entries are ready the submesh draws its B17
    ///     fallback, or nothing when <see cref="StarfieldStackOnly" />.
    /// </summary>
    public StarfieldLayerStackBinding12? StarfieldLayers { get; init; }

    /// <summary>
    ///     True when the texture budget (B21, <c>budget:</c>) refused this submesh's accepted stack at its build: it
    ///     keeps the base layer until it is built again. Read by the viewer session, which shows but does not store a
    ///     tile whose scene holds such a mark.
    /// </summary>
    public bool StarfieldLayerBudgetRefused { get; init; }

    /// <summary>
    ///     True for a layered material that names no color in any layer (today's no-draw skip) whose stack was
    ///     accepted: under owner choice 7 as recommended (provisional) it is drawn only as its stack with the game's
    ///     constants, never through a fallback, and draws nothing while its stack cannot draw.
    /// </summary>
    public bool StarfieldStackOnly { get; init; }

    /// <summary>
    ///     True only when <see cref="Normal" /> was derived from slot 1 of
    ///     <see cref="StarfieldMaterialPath" />, rather than supplied by the ordinary NIF normal lane.
    /// </summary>
    public required bool HasDerivedStarfieldNormal { get; init; }

    /// <summary>
    ///     Diagnostics back-ref to the mesh whose arena allocation backs the buffer views. Set once
    ///     at upload; null only for submeshes built outside the mesh cache (tests). Lets draw-time
    ///     validation detect a batch drawing an evicted mesh (<see cref="CachedNifMesh12.IsDisposed" />)
    ///     or views outside the mesh's allocation.
    /// </summary>
    public CachedNifMesh12? OwnerMesh { get; set; }

    /// <summary>FNV-1a of this submesh's uploaded vertex window — filled only at
    /// FALLOUT_VIEWER_GEOMETRY_VALIDATE=2 (0 otherwise) for draw-time byte comparison.</summary>
    internal ulong DebugVertexHash;

    /// <inheritdoc cref="DebugVertexHash" />
    internal ulong DebugIndexHash;

    /// <summary>
    ///     FO4/FO76 per-texel specular mask (<c>_s.dds</c>, R channel), or null when the material has
    ///     none — the shader then leaves specular off for alpha-less (BC5) normal maps instead of
    ///     applying a uniform mask, which blows out whole scenes.
    /// </summary>
    public GpuTextureCache12.Entry? SpecularMap { get; init; }

    /// <summary>Scene-only RBG model normals; bit21 selects normal space without skin20 or Facegen22.</summary>
    public bool UsesModelSpaceNormals { get; init; }

    // Separate from FO4 specular and gradient roles. Acquired by the same mesh resource owner.
    public OriginalSkyrimSkinMaterial? OriginalSkyrimSkin { get; init; }
    public Vector3? OriginalSkyrimHairTint { get; init; }
    public GpuTextureCache12.Entry? OriginalSkyrimSubsurface { get; init; }
    public GpuTextureCache12.Entry? OriginalSkyrimSpecular { get; init; }
    public GpuTextureCache12.Entry? OriginalSkyrimFacegenDetail { get; init; }
    public GpuTextureCache12.Entry? OriginalSkyrimFacegenTint { get; init; }

    /// <summary>TES4 actor SM3 hair LayerMap; a named, mutually-exclusive TexIndices.z arm.</summary>
    public GpuTextureCache12.Entry? OblivionHairLayer { get; init; }

    public bool HasResidentOblivionHairLayer => OblivionHairLayerPolicy.IsResidentLayer(
        OblivionHairLayer?.CacheKey,
        OblivionHairLayer?.IsResident == true,
        OblivionHairLayer?.IsCubemap == true,
        OblivionHairLayer?.Format ?? default);

    /// <summary>
    ///     FO3/FNV hair permutation from the shape's shader block; null for every other submesh. The flag alone, never a
    ///     texture path, selects TextureState.w -7 (SM3002) or -8 (SM3003).
    /// </summary>
    public FalloutHairMaterial? FalloutHair { get; init; }

    /// <summary>FO3/FNV hair slot-2 LayerMap; shares the TexIndices.z arm and bit 19 with the TES4 layer.</summary>
    public GpuTextureCache12.Entry? FalloutHairLayer { get; init; }

    /// <summary>FO3/FNV SM3003 AnisoMap (textures\effects\aniso.dds, BC3); carried in TexIndices.w.</summary>
    public GpuTextureCache12.Entry? FalloutHairAniso { get; init; }

    public bool HasResidentFalloutHairLayer => OblivionHairLayerPolicy.IsResidentLayer(
        FalloutHairLayer?.CacheKey,
        FalloutHairLayer?.IsResident == true,
        FalloutHairLayer?.IsCubemap == true,
        FalloutHairLayer?.Format ?? default);

    public bool HasResidentFalloutHairAniso => OblivionHairLayerPolicy.IsResidentLayer(
        FalloutHairAniso?.CacheKey,
        FalloutHairAniso?.IsResident == true,
        FalloutHairAniso?.IsCubemap == true,
        FalloutHairAniso?.Format ?? default);

    /// <summary>
    ///     The base-map texture a draw binds: the stored diffuse, or for a TES4 flipbook (design OB-FIRE2) the frame
    ///     NiFlipController::Update selects at the viewer clock, with an attached flame's per-reference phase when the
    ///     draw names its reference (<paramref name="referenceFormId" /> 0: the stored phase, as an instanced batch
    ///     draws). A frame still loading shows the stored base texture.
    /// </summary>
    /// <param name="clockSeconds">The renderer's animation clock.</param>
    /// <param name="animationsEnabled">False parks the flipbook at clock 0.</param>
    /// <param name="referenceFormId">The drawn reference's FormID, or 0.</param>
    /// <returns>The bindless texture index.</returns>
    public uint ResolveDiffuseIndex(double clockSeconds, bool animationsEnabled, uint referenceFormId)
    {
        if (Flipbook is not { } flipbook || FlipFrames is not { Length: > 0 } frames)
        {
            return Diffuse.BindlessIndex;
        }

        var frame = flipbook.ResolveFrame(clockSeconds, animationsEnabled, FlameAttachmentOrdinal, referenceFormId);
        return (uint)frame < (uint)frames.Length && frames[frame].IsReady
            ? frames[frame].BindlessIndex
            : Diffuse.BindlessIndex;
    }

    /// <summary>Read live descriptor promotion in every static, frozen, instanced and blended draw.</summary>
    public uint ResolveAuxiliaryTextureIndex(uint fallbackIndex) =>
        StarfieldOpacity?.BindlessIndex ?? ClassicParallaxHeightMap?.BindlessIndex ??
        ClassicEnvMask?.BindlessIndex ?? SpecularMap?.BindlessIndex ??
        (HasResidentFalloutHairLayer ? FalloutHairLayer!.BindlessIndex :
            HasResidentOblivionHairLayer ? OblivionHairLayer!.BindlessIndex : fallbackIndex);

    /// <summary>
    ///     FO4/FO76 grayscale-to-palette texture, or null. When set, the shader replaces the diffuse
    ///     RGB with <c>palette.Sample(u: diffuse.G, v: GradientMapV × vertexColor.R)</c>.
    /// </summary>
    public GpuTextureCache12.Entry? GradientMap { get; init; }

    /// <summary>
    ///     Classic FO3/FNV Lighting30 glow mask. It shares TexIndices.w with the FO4 gradient map;
    ///     the engine families and policy routes are mutually exclusive.
    /// </summary>
    public GpuTextureCache12.Entry? Lighting30GlowMap { get; init; }

    /// <summary>
    ///     FO4/FO76 regular-lighting BGSM slot-2 glow map. Unlike the classic Lighting30 map this
    ///     does not consume TexIndices.w: its bindless index rides the mutually-exclusive
    ///     EffectFalloff.w union arm so a BGSM gradient palette can remain bound simultaneously.
    /// </summary>
    public GpuTextureCache12.Entry? BgsmGlowMap { get; init; }

    /// <summary>A Skyrim eye: the third axis of its vertices is the direction from the eyeball's middle.</summary>
    public bool ReflectsAroundEyeball { get; init; }

    /// <summary>Skyrim's light on the sides that the sun does not face, which TextureState.w carries.</summary>
    public SkyrimSideLight? SkyrimSideLight { get; init; }

    /// <summary>The color of its soft and rim light. It shares TexIndices.w with the textures of other games' surfaces.</summary>
    public GpuTextureCache12.Entry? SkyrimLightMask { get; init; }

    /// <summary>The color of its back light, whose slot EnvMapState.z carries.</summary>
    public GpuTextureCache12.Entry? SkyrimBackLight { get; init; }

    /// <summary>The texture of TexIndices.w. A surface has one of these at most.</summary>
    public GpuTextureCache12.Entry? FourthTexture => GradientMap ?? FalloutHairAniso ?? Lighting30GlowMap ?? SkyrimLightMask;

    /// <summary>
    ///     Effective regular-lighting BGSM emission factor (<c>emissiveColor.rgb × scale</c>).
    ///     This is an additive lit overlay, never the full-bright <see cref="IsEmissive" /> route.
    /// </summary>
    public Vector3 BgsmEmissionColor { get; init; }

    /// <summary>
    ///     Fallout 4 or 76 hair: EffectTint.w is -1 and EffectFalloff.w names <see cref="HairStrand" /> (its index + 1,
    ///     0 without one). Never together with emission, a skin color or the view-angle falloff.
    /// </summary>
    public bool HasHairLight { get; init; }

    /// <summary>The strand direction texture of a <see cref="HasHairLight" /> surface, or null.</summary>
    public GpuTextureCache12.Entry? HairStrand { get; init; }

    /// <summary>EffectTint.w: 1 = fades by the view angle, 2 = opacity from the color strip, 3 = both, -1 = hair light, 0 = none.</summary>
    public float EffectMode => (HasEffectFalloff, HasHairLight) switch
    {
        (true, _) => TakesOpacityFromStrip ? 3f : 1f,
        (_, true) => -1f,
        _ => TakesOpacityFromStrip ? 2f : 0f
    };

    private bool TakesOpacityFromStrip => GradientMap is not null && (GradientMapUse & EffectPaletteUse.Opacity) != 0;

    /// <summary>The EffectFalloff lane of a <see cref="HasHairLight" /> surface.</summary>
    public Vector4 HairLightParams => new(0f, 0f, 0f, HairStrand is { IsResident: true } ? HairStrand.BindlessIndex + 1f : 0f);

    /// <summary>Skyrim: the emission is light that the surface's color takes.</summary>
    public bool EmissionTakesColor { get; init; }

    /// <summary>
    ///     The EffectFalloff lane of a surface with emission: its color and where it is. w is 0 all over, the glow map's
    ///     index + 1, or for <see cref="EmissionTakesColor" /> -1 all over and -(index + 2).
    /// </summary>
    public Vector4 EmissionParams
    {
        get
        {
            var map = BgsmGlowMap is { } glowMap ? glowMap.BindlessIndex + 1f : 0f;
            return new Vector4(BgsmEmissionColor, EmissionTakesColor ? -1f - map : map);
        }
    }

    public bool HasBgsmEmission =>
        BgsmEmissionColor.X > 0f || BgsmEmissionColor.Y > 0f || BgsmEmissionColor.Z > 0f;

    /// <summary>Palette row (V) for the gradient lookup; only meaningful when <see cref="GradientMap" /> is set.</summary>
    public float GradientMapV { get; init; }

    /// <summary>What <see cref="GradientMap" /> gives the surface: its color, its opacity or both.</summary>
    public EffectPaletteUse GradientMapUse { get; init; } = EffectPaletteUse.Color;

    /// <summary>
    ///     FO4 environment cubemap (BGSM slot 4), or null. The shader adds
    ///     <c>cube(reflect(V,N)) × EnvMapScale × _s.R × g(N·V)</c> once the entry has promoted to
    ///     a real TextureCube — see <see cref="EnvMapState" />.
    /// </summary>
    public GpuTextureCache12.Entry? EnvMap { get; init; }

    /// <summary>fo76utils envMapScale (envScale × raw specular strength, clamped to 8).</summary>
    public float EnvMapScale { get; init; }

    /// <summary>Material specular smoothness 0–1 (cube mip + geometry-term input).</summary>
    public float EnvMapSmoothness { get; init; }

    /// <summary>
    ///     FO3/FNV PP-lighting environment cubemap (texture-set slot 4). This drives the classic
    ///     additive SLS pass and is intentionally distinct from <see cref="EnvMap" />.
    /// </summary>
    public GpuTextureCache12.Entry? ClassicEnvMap { get; init; }

    /// <summary>Optional classic slot-5 custom environment mask (red channel).</summary>
    public GpuTextureCache12.Entry? ClassicEnvMask { get; init; }

    /// <summary>
    ///     FO3/FNV simple-parallax height map. It shares TexIndices.z with the FO4 specular map and
    ///     classic environment mask; explicit material-state bits make those routes exclusive.
    /// </summary>
    public GpuTextureCache12.Entry? ClassicParallaxHeightMap { get; init; }

    /// <summary>Authored classic BSShaderProperty EnvMapScale.</summary>
    public float ClassicEnvMapScale { get; init; }

    /// <summary>Classic bit-21/SLS2058 window-reflection direction instead of SLS2057.</summary>
    public bool ClassicEnvMapUsesWindowReflection { get; init; }

    /// <summary>
    ///     TES3/TES4-era scene-graph NiTextureEffect ENVIRONMENT_MAP with CG_SPHERE_MAP:
    ///     <see cref="ClassicEnvMap" /> is a 2D sphere map sampled through the <c>textures[]</c>
    ///     alias from the view-space reflection vector — it must never wait for (or get) cube
    ///     promotion. TextureState bit 14 routes the shader.
    /// </summary>
    public bool ClassicEnvMapIsSphereMap { get; init; }

    /// <summary>Skyrim: <see cref="ClassicEnvMap" /> is multiplied by the light that reaches the surface.</summary>
    public bool ClassicEnvMapTakesLight { get; init; }

    public Quaternion? MorrowindSphereRotation { get; init; }

    /// <summary>
    ///     Per-draw env-map constants (uEnvMap): x = cube bindless slot, y = scale, z = smoothness,
    ///     w = <see cref="NifD3D12BlendOperation" /> (consumed by the fog/output-range term). This is the generic
    ///     fog code; the world renderer replaces w with the per-game code (<see cref="ClassicFogRule" />: for Fallout 3
    ///     and New Vegas the shader family and the engine's destination-blend toggles join the equation).
    ///     x stays −1 until the entry is RESIDENT as a TextureCube — cold placeholders are 2D SRVs,
    ///     and indexing one through the shader's cube alias would read a mismatched descriptor.
    ///     Deliberately NOT cached: per-frame CB fills re-read it so promotion lands (same pattern
    ///     as the bindless indices on frozen batches).
    /// </summary>
    public Vector4 EnvMapState
    {
        get
        {
            System.Diagnostics.Debug.Assert(
                EnvMap is null || ClassicEnvMap is null,
                "FO4 and classic FO3/FNV environment-map routes are mutually exclusive.");
            var env = ClassicEnvMap ?? EnvMap;
            var scale = ClassicEnvMap is not null ? ClassicEnvMapScale : EnvMapScale;
            // Negative smoothness identifies the TES3 fixed-function vertex-generated sphere UV. A classic cube has no
            // smoothness: there 1 marks Skyrim's lit reflection, 0 the unlit one of Fallout 3 and New Vegas.
            var smoothness = this switch
            {
                { MorrowindSphereRotation: not null } => -1f,
                { ClassicEnvMap: not null } => SkyrimLane,
                _ => EnvMapSmoothness
            };
            // Sphere maps (TES3/TES4-era NiTextureEffect) are ordinary 2D SRVs sampled through
            // the textures[] alias — they must not wait for cube promotion, and indexing a 2D
            // descriptor through the cube alias stays impossible: the cube path keeps its strict
            // TextureCube gate, and TextureState bit 14 routes the shader to the 2D sample.
            var eligible = ClassicEnvMap is not null && ClassicEnvMapIsSphereMap
                ? env is { IsResident: true, IsCubemap: false }
                : env is { IsResident: true, IsCubemap: true };
            return eligible
                ? new Vector4(env!.BindlessIndex, scale, smoothness, (float)BlendOperation)
                : new Vector4(-1f, 0f, SkyrimLane, (float)BlendOperation);
        }
    }

    /// <summary>
    ///     What EnvMapState.z says about a Skyrim surface: 1 for a reflection that takes the surface's light, 2 for that of an
    ///     eye, plus 4 times the slot + 1 of its back light. 0 for the surfaces of other games.
    /// </summary>
    private float SkyrimLane => SkyrimReflection + (SkyrimBackLight is { } back ? 4f * (back.BindlessIndex + 1f) : 0f);

    private float SkyrimReflection => (ReflectsAroundEyeball, ClassicEnvMap is not null && ClassicEnvMapTakesLight) switch
    {
        (true, _) => 2f,
        (_, true) => 1f,
        _ => 0f
    };

    /// <summary>
    ///     Destination blend factor ONE (NIF blend byte 0; 10 = GL src-alpha-saturate approximates
    ///     One in the PSO too) — an additive draw. Rides EnvMapState.w so the fog term can fade
    ///     additive contributions toward BLACK with distance (the FO3/FNV NoLighting and Lighting30 rule, FNV-SKYFX
    ///     B1, B2 and B4; BMT's rule for other games) instead of lerping
    ///     toward the fog color, which ADDS fog-colored light to every distant glow (backlog A8:
    ///     the distant Strip glow never attenuated).
    /// </summary>
    public NifD3D12BlendOperation BlendOperation =>
        NifD3D12BlendMapper.ClassifyOperation(AlphaBlend, SrcBlendMode, DstBlendMode);

    public bool IsAdditiveBlend => BlendOperation == NifD3D12BlendOperation.Additive;

    /// <summary>
    ///     Multiplicative shadow/dust equation. These draws require a white fog neutral and a
    ///     normalized source range; values above one brighten the destination instead of dimming it.
    /// </summary>
    public bool IsMultiplicativeBlend => BlendOperation == NifD3D12BlendOperation.Multiplicative;

    public required Vector4 AlphaState { get; init; }
    public required Vector4 RenderState { get; init; }
    // Sun specular term (1A): xyz = tint, w = Phong exponent (0 = no specular). Mirrors the
    // uSpecular cbuffer field in reference(_instanced).vert.hlsl / reference.frag.hlsl.
    public required Vector4 Specular { get; init; }
    public bool UsesOblivionOrdinarySpecularPolicy { get; init; }

    /// <summary>
    ///     FO4-MATERIALS constant 1 (smoothness, specular scale, backlight, rolloff), or null. When set,
    ///     <see cref="Specular" /> carries it (the reference shader reads vSpecular as these four values under bit 23).
    /// </summary>
    public Vector4? Fallout4Lighting { get; init; }

    /// <summary>An actor's body color (rgb) and its weight (alpha) on a Fallout 4 or 76 skin surface, or null.</summary>
    public Vector4? Fallout4SkinTint { get; init; }

    /// <summary>
    ///     The smoothness and occlusion texture of a Fallout 76 surface, or null. With it <see cref="SpecularMap" /> is
    ///     the surface's reflectance.
    /// </summary>
    public GpuTextureCache12.Entry? LightingMap { get; init; }

    /// <summary>
    ///     The shader's Specular lanes, read again after a texture has loaded: placeholder pixels are neither a normal
    ///     map nor a reflectance. W -2 marks a Fallout 76 surface with both of its light textures loaded; X is then the
    ///     index of <see cref="LightingMap" /> + 1 and Y how the reflectance is stored (0 = as it is, 1 = sRGB, 2 = one
    ///     channel).
    /// </summary>
    public Vector4 EffectiveSpecular =>
        LightingMap is { IsResident: true } lighting && SpecularMap is { IsResident: true } reflectance
            ? new Vector4(lighting.BindlessIndex + 1f, ReflectanceStorage(reflectance), 0f, Fallout76SurfaceMark)
            : OblivionOrdinarySpecularPolicy.Resolve(
                Specular, UsesOblivionOrdinarySpecularPolicy, HasBump,
                Normal.CacheKey is not null, Normal.IsResident, Normal.Format);

    private const float Fallout76SurfaceMark = -2f;

    private static float ReflectanceStorage(GpuTextureCache12.Entry reflectance)
    {
        if (reflectance.Format == GpuTexturePayloadFormat.BC4)
        {
            return 2f;
        }

        return reflectance.StoredSrgb ? 1f : 0f;
    }

    public Vector4 TextureState
    {
        get
        {
            if (_textureStateCached)
            {
                return WithResidentHairLayer(_textureState);
            }

            System.Diagnostics.Debug.Assert(
                GradientMap is null || Lighting30GlowMap is null,
                "FO4 gradient and classic Lighting30 glow maps cannot share TexIndices.w.");
            System.Diagnostics.Debug.Assert(
                FalloutHairAniso is null || (GradientMap is null && Lighting30GlowMap is null),
                "The FO3/FNV hair AnisoMap cannot share TexIndices.w with a gradient or Lighting30 glow map.");
            System.Diagnostics.Debug.Assert(
                SpecularMap is null || ClassicEnvMask is null,
                "FO4 specular and classic environment masks cannot share TexIndices.z.");
            System.Diagnostics.Debug.Assert(
                (SpecularMap is null ? 0 : 1) +
                (ClassicEnvMask is null ? 0 : 1) +
                (ClassicParallaxHeightMap is null ? 0 : 1) +
                (StarfieldOpacity is null ? 0 : 1) <= 1,
                "Specular, classic environment-mask, classic height, and Starfield opacity maps cannot share TexIndices.z.");
            System.Diagnostics.Debug.Assert(
                !(StarfieldMaterialColor.UsesEffectFalloffLane ||
                  StarfieldMaterialColor.IsVertexLerp ||
                  StarfieldMaterialColor.IsVertexMultiply) ||
                (StarfieldMaterialPath is not null &&
                 GradientMap is null &&
                 !HasEffectFalloff &&
                 !IsLighting30),
                "Starfield Lerp and Multiply require the mutually-exclusive Starfield material lane.");
            System.Diagnostics.Debug.Assert(
                !HasBgsmEmission ||
                (StarfieldMaterialPath is null &&
                 !IsEmissive &&
                 !IsLighting30 &&
                 !HasEffectFalloff &&
                 !SoftParticle.Enabled),
                "Regular BGSM emission requires its mutually-exclusive lit-material union lane.");
            System.Diagnostics.Debug.Assert(
                !Fallout4SkinTint.HasValue || (!HasBgsmEmission && !HasEffectFalloff),
                "A Fallout 4 or 76 skin tint needs the EffectFalloff lane to itself.");
            System.Diagnostics.Debug.Assert(
                !HasHairLight || (!Fallout4SkinTint.HasValue && !HasBgsmEmission && !HasEffectFalloff),
                "Fallout 4 or 76 hair needs the EffectFalloff lane to itself.");

            // .y > 0.5 routes the instanced VS to the leaf-billboard branch; 2 additionally marks
            // an ALPHA-TESTED leaf card (SPT leaves — the PS boosts test alpha by texture LOD to
            // undo mip alpha decay; baked particle clouds are blends and stay at 1).
            var leafBillboardMode = (IsSpeedTreeBranch, IsLeafBillboard) switch
            {
                (true, _) => -1f,
                (false, true) => AlphaTest ? 2f : 1f,
                _ => 0f,
            };
            var textureStateW = -1f;
            if (FalloutHair is { } falloutHair)
            {
                // -8 (SM3003) or -7 (SM3002), owned by FalloutHairMaterialPolicy, from the material alone: residency
                // stays out of this frozen chain (WithResidentHairLayer).
                textureStateW = FalloutHairMaterialPolicy.ResolveTextureState(falloutHair);
            }
            else if (OriginalSkyrimHairTint is not null)
            {
                textureStateW = OriginalSkyrimHairTextureState;
            }
            else if (StarfieldMaterialColor.IsConstantLerp)
            {
                textureStateW = StarfieldConstantLerpTextureState;
            }
            else if (StarfieldMaterialColor.IsVertexLerp)
            {
                textureStateW = StarfieldVertexLerpTextureState;
            }
            else if (StarfieldMaterialColor.IsConstantMultiply)
            {
                textureStateW = StarfieldConstantMultiplyTextureState;
            }
            else if (StarfieldMaterialColor.IsVertexMultiply)
            {
                textureStateW = StarfieldVertexMultiplyTextureState;
            }
            else if (GradientMap is not null && (GradientMapUse & EffectPaletteUse.Color) != 0)
            {
                textureStateW = GradientMapV;
            }
            else if (SkyrimSideLight is { } sideLight)
            {
                textureStateW = sideLight.Lane;
            }

            var state = new Vector4(
                (float)Normal.NormalDecodeMode,
                leafBillboardMode,
                // Exact integer flags carried in a float constant: bit 0 = sample TexIndices.z for
                // the spec mask, bits 1/2 = clamp U/V, bit 3 = TexIndices.w is a Lighting30 glow
                // map, bit 4 = classic Lighting30 material route, bit 5 = TallGrassShaderProperty,
                // bit 6 = classic FO3/FNV environment pass, bit 7 = TexIndices.z is its custom mask,
                // bit 9 = classic bit-21/SLS2058 window-reflection direction (bit 8 is parallax),
                // bit 14 = the classic env texture is a TES3/TES4-era NiTextureEffect 2D SPHERE map,
                // bit 15 = Starfield layer-0 opacity, bit 16 = regular-lighting BGSM emission,
                // bit 17 = TREE_ANIM identity, bit 18 = FO4 bendable-spline wind identity
                // (vertex alpha is wind data for both)
                // (bits 10-13 are runtime-only, ORed in by ResolveTextureState). All values are
                // exactly representable in a float; shaders decode with integer bit tests.
                (SpecularMap is not null ? 1f : 0f) +
                (ClampTextureU ? 2f : 0f) +
                (ClampTextureV ? 4f : 0f) +
                (Lighting30GlowMap is not null ? 8f : 0f) +
                (IsLighting30 ? 16f : 0f) +
                (IsTallGrass ? 32f : 0f) +
                (ClassicEnvMap is not null && ClassicEnvMapScale > 0f ? 64f : 0f) +
                (ClassicEnvMask is not null ? 128f : 0f) +
                (ClassicParallaxHeightMap is not null ? 256f : 0f) +
                (ClassicEnvMapUsesWindowReflection ? 512f : 0f) +
                (ClassicEnvMap is not null && ClassicEnvMapScale > 0f && ClassicEnvMapIsSphereMap
                    ? 16384f
                    : 0f) +
                (StarfieldOpacity is not null ? (float)StarfieldOpacityTextureFlag : 0f) +
                (HasBgsmEmission ? (float)BgsmEmissionTextureFlag : 0f) +
                (IsTreeAnimation ? (float)TreeAnimationTextureFlag : 0f) +
                (IsBendableSplineWind ? (float)BendableSplineWindTextureFlag : 0f) +
                (UsesModelSpaceNormals ? (float)(1u << 21) : 0f) +
                (Fallout4Lighting is not null ? (float)Fallout4LightingTextureFlag : 0f) +
                (Fallout4SkinTint.HasValue ? (float)Fallout4SkinTintTextureFlag : 0f),
                textureStateW); // .w >= 0 = palette row; -2/-3 = Starfield constant/vertex Lerp; -5/-6 Multiply
            if (TexturesReady)
            {
                _textureState = state;
                _textureStateCached = true;
            }

            return WithResidentHairLayer(state);
        }
    }

    private Vector4 WithResidentHairLayer(Vector4 state)
    {
        // Residency is deliberately excluded from _textureStateCached: pending, failed and
        // replacement entries must never leave a stale positive sampling flag in frozen draws.
        var compatible = SpecularMap is null && ClassicEnvMask is null &&
                         ClassicParallaxHeightMap is null && StarfieldOpacity is null;
        System.Diagnostics.Debug.Assert(
            (OblivionHairLayer is null && FalloutHairLayer is null) || compatible,
            "Oblivion and FO3/FNV hair layers and other TexIndices.z material lanes cannot coexist.");
        if (compatible && (HasResidentOblivionHairLayer || HasResidentFalloutHairLayer))
        {
            state.Z = (uint)state.Z | OblivionHairLayerPolicy.TextureFlag;
        }

        // FO3/FNV SM3003 draws as SM3002 until its AnisoMap is resident, so the shader never samples a missing map.
        state.W = FalloutHairMaterialPolicy.ApplyAnisoResidency(state.W, HasResidentFalloutHairAniso);
        return state;
    }

    /// <summary>Tests the exact material entries still waiting for live allocation, excluding unrelated cache work.</summary>
    /// <param name="cache">The cache that owns the borrowed material entries.</param>
    /// <returns>Whether a required texture has resolved work held by live admission.</returns>
    internal bool HasLiveTextureAdmissionHold(GpuTextureCache12 cache)
    {
        if (cache.IsLiveAdmissionHeld(Diffuse) || cache.IsLiveAdmissionHeld(Normal) ||
            cache.IsLiveAdmissionHeld(SpecularMap) || cache.IsLiveAdmissionHeld(LightingMap) ||
            cache.IsLiveAdmissionHeld(GradientMap) ||
            cache.IsLiveAdmissionHeld(OblivionHairLayer) || cache.IsLiveAdmissionHeld(OriginalSkyrimSubsurface) ||
            cache.IsLiveAdmissionHeld(OriginalSkyrimSpecular) || cache.IsLiveAdmissionHeld(OriginalSkyrimFacegenDetail) ||
            cache.IsLiveAdmissionHeld(OriginalSkyrimFacegenTint) || cache.IsLiveAdmissionHeld(Lighting30GlowMap) ||
            cache.IsLiveAdmissionHeld(BgsmGlowMap) || cache.IsLiveAdmissionHeld(HairStrand) ||
            cache.IsLiveAdmissionHeld(SkyrimLightMask) || cache.IsLiveAdmissionHeld(SkyrimBackLight) ||
            cache.IsLiveAdmissionHeld(EnvMap) ||
            cache.IsLiveAdmissionHeld(ClassicEnvMap) || cache.IsLiveAdmissionHeld(ClassicEnvMask) ||
            cache.IsLiveAdmissionHeld(ClassicParallaxHeightMap) || cache.IsLiveAdmissionHeld(StarfieldOpacity) ||
            cache.IsLiveAdmissionHeld(FalloutHairLayer) || cache.IsLiveAdmissionHeld(FalloutHairAniso))
        {
            return true;
        }
        if (StarfieldLayers is { } layers)
        {
            for (var i = 0; i < layers.AcquiredEntries.Count; i++)
            {
                if (cache.IsLiveAdmissionHeld(layers.AcquiredEntries[i])) return true;
            }
        }
        if (FlipFrames is { } frames)
        {
            foreach (var entry in frames)
            {
                if (cache.IsLiveAdmissionHeld(entry)) return true;
            }
        }
        return false;
    }

    /// <summary>The file textures this part draws with, each once. Starfield layer stacks are not listed.</summary>
    internal GpuTextureCache12.Entry[] StreamedTextures => _streamedTextures ??= CollectStreamedTextures();

    private GpuTextureCache12.Entry[]? _streamedTextures;
    private int _levelRound;
    private int _roundLevel;

    /// <summary>Records one placement's texture level in a distance round.</summary>
    /// <returns>False when a placement at least as near was already recorded in this round.</returns>
    internal bool LowerRoundLevel(int round, int level)
    {
        if (_levelRound == round && level >= _roundLevel)
        {
            return false;
        }

        _levelRound = round;
        _roundLevel = level;
        return true;
    }

    private GpuTextureCache12.Entry[] CollectStreamedTextures()
    {
        GpuTextureCache12.Entry?[] slots =
        [
            Diffuse, Normal, SpecularMap, LightingMap, GradientMap, OblivionHairLayer, FalloutHairLayer, FalloutHairAniso,
            OriginalSkyrimSubsurface, OriginalSkyrimSpecular, OriginalSkyrimFacegenDetail, OriginalSkyrimFacegenTint,
            SkyrimLightMask, SkyrimBackLight,
            Lighting30GlowMap, BgsmGlowMap, HairStrand, EnvMap, ClassicEnvMap, ClassicEnvMask, ClassicParallaxHeightMap,
            StarfieldOpacity, .. FlipFrames ?? []
        ];
        // Shared fallbacks and generated textures have no cache key: there is no file to read again.
        return slots.OfType<GpuTextureCache12.Entry>().Where(static entry => entry.CacheKey is not null).Distinct().ToArray();
    }

    public bool TexturesReady => Diffuse.IsReady && Normal.IsReady &&
                                  SpecularMap is not { IsReady: false } && LightingMap is not { IsReady: false } &&
                                  GradientMap is not { IsReady: false } &&
                                  OblivionHairLayer is not { IsReady: false } &&
                                  FalloutHairLayer is not { IsReady: false } &&
                                  FalloutHairAniso is not { IsReady: false } &&
                                  OriginalSkyrimSubsurface is not { IsReady: false } &&
                                  OriginalSkyrimSpecular is not { IsReady: false } &&
                                  OriginalSkyrimFacegenDetail is not { IsReady: false } &&
                                  OriginalSkyrimFacegenTint is not { IsReady: false } &&
                                  Lighting30GlowMap is not { IsReady: false } &&
                                  BgsmGlowMap is not { IsReady: false } &&
                                  SkyrimLightMask is not { IsReady: false } &&
                                  SkyrimBackLight is not { IsReady: false } &&
                                  HairStrand is not { IsReady: false } &&
                                  EnvMap is not { IsReady: false } &&
                                  ClassicEnvMap is not { IsReady: false } &&
                                  ClassicEnvMask is not { IsReady: false } &&
                                  ClassicParallaxHeightMap is not { IsReady: false } &&
                                  StarfieldOpacity is not { IsReady: false } &&
                                  // SF-LAYERS B16: a stack draws only when its own upper and mask entries are ready.
                                  StarfieldLayers is not { IsReady: false } &&
                                  // Design review DR-12: a capture waits for every flip frame, so it never records the
                                  // base texture for a frame still loading.
                                  (FlipFrames is null || Array.TrueForAll(FlipFrames, static entry => entry.IsReady));
    public required bool HasBump { get; init; }
    public required NifAlphaRenderMode AlphaRenderMode { get; init; }
    public required bool AlphaBlend { get; init; }
    public required bool AlphaTest { get; init; }
    public required float AlphaTestThreshold { get; init; }
    public required byte AlphaTestFunction { get; init; }
    public required byte SrcBlendMode { get; init; }
    public required byte DstBlendMode { get; init; }
    public required float MaterialAlpha { get; init; }

    /// <summary>Optional live material-opacity curve sampled by the blended draw path.</summary>
    public NifMaterialAlphaController? MaterialAlphaController { get; init; }

    /// <summary>A played TES4 NiFlipController (design OB-FIRE2), or null; its frames are <see cref="FlipFrames" />.</summary>
    public NifFlipbook? Flipbook { get; init; }

    /// <summary>One acquired texture per flipbook frame (released with the mesh), or null without a flipbook.</summary>
    public GpuTextureCache12.Entry[]? FlipFrames { get; init; }

    /// <summary>A carried TES4 flame's attachment ordinal (the per-reference phase key), or -1.</summary>
    public int FlameAttachmentOrdinal { get; init; } = -1;

    /// <summary>
    ///     Strict FNV BS34 ambient-sway descriptor in baked mesh-root-local coordinates. The phase
    ///     seed remains per placed reference and is evaluated while matrices enter the frame ring,
    ///     so this property stays part of the submesh batch key without splitting instances.
    /// </summary>
    public PhysicsLiteSwayDescriptor? PhysicsLiteSway { get; init; }

    /// <summary>
    ///     Rigid node-animated playback track (controller-driven parent node, no skin). One delta
    ///     matrix per frame for ALL instances (global animation clock, engine parity), applied
    ///     while matrices enter the frame ring — like <see cref="PhysicsLiteSway" /> but without a
    ///     per-reference phase seed.
    /// </summary>
    public NifRigidNodeAnimation? RigidNodeAnimation { get; init; }
    public required bool DoubleSided { get; init; }
    public required bool IsEmissive { get; init; }

    /// <summary>
    ///     Exact TallGrassShaderProperty identity. VertexColor.w is raw authored wind weight for
    ///     these cached vertices; the reference VS restores outgoing coverage alpha to one.
    /// </summary>
    public bool IsTallGrass { get; init; }

    /// <summary>
    ///     SLSF2_Tree_Anim or BSLeafAnimNode/BSTreeNode route. VertexColor.w remains authored wind
    ///     weight; TextureState bit 17 excludes it from main- and shadow-pass pixel coverage.
    /// </summary>
    public bool IsTreeAnimation { get; init; }

    /// <summary>
    ///     Generated FO4 BNDS wind route. VertexColor.w is displacement weight, and the DNAM
    ///     flexibility value is packed into the existing per-batch wind constant union.
    /// </summary>
    public bool IsBendableSplineWind { get; init; }

    public float BendableSplineWindFlexibility { get; init; }

    /// <summary>True for the classic scene-lit Lighting30 material path (never full-bright).</summary>
    public bool IsLighting30 { get; init; }

    /// <summary>
    ///     The shape's shader property is FO3/FNV <c>BSShaderNoLightingProperty</c>: the world renderer gives it
    ///     BSShaderNoLighting's destination-blend fog toggles (<see cref="ClassicFogRule" />, FNV-SKYFX B1).
    /// </summary>
    public bool IsNoLightingShader { get; init; }

    /// <summary>
    ///     Audit-only PC-final PS1 basic-bump identity, reused as the strict ordinary-material and
    ///     vertex-color discriminator by the separately gated active-retail FNV ADT policy.
    /// </summary>
    public FnvClassicBasicShaderMode ClassicBasicShaderMode { get; init; }

    /// <summary>
    ///     Raw selected Lighting30 RGB in xyz and NiMaterial emission multiplier in w. The shader
    ///     applies w and IMGS EmissiveMult only while HDR is active.
    /// </summary>
    public Vector4 Lighting30Emission { get; init; } = new(0f, 0f, 0f, 1f);

    /// <summary>
    ///     Material emission that plays over time, or null. Sampled while constants are written
    ///     (<see cref="MaterialGlowConstants12" />), once for all placements of a batch, so copies glow in step.
    /// </summary>
    public NifMaterialGlowAnimation? MaterialGlow { get; init; }

    /// <summary>
    ///     Stable block index of the source shape in the decoded NIF. This remains CPU-only and is
    ///     not part of the shared mesh or GPU instance identity; -1 means unavailable.
    /// </summary>
    public int SourceBlockIndex { get; init; } = -1;

    /// <summary>
    ///     Stable index in the <c>DecodedNifMesh12.Submeshes</c> collection supplied to the shared
    ///     materializer. CPU-only; the standalone viewer uses it to recover its parallel native
    ///     semantics after water/refraction/no-draw admission has filtered the GPU submesh list.
    /// </summary>
    public int MaterializationSourceIndex { get; init; } = -1;

    public required Vector3 LocalBoundsCenter { get; init; }
    public required float LocalBoundsRadius { get; init; }

    /// <summary>
    ///     True if this submesh sat under a <c>NiBillboardNode</c> in the source NIF. The renderer
    ///     routes it to the per-draw blended path and replaces the placement world matrix with a
    ///     cylindrical camera-facing matrix so the quad re-aims at the camera every frame.
    /// </summary>
    public required bool IsBillboard { get; init; }

    /// <summary>Authored NiBillboardNode facing rule.</summary>
    public NifBillboardMode BillboardMode { get; init; } = NifBillboardMode.RotateAboutUp;

    /// <summary>
    ///     Authored horizontal front axis recovered from the submesh's indexed winding. +Y is the
    ///     historical fallback; FNV effect meshes such as FireBall09 author their visible side as -Y.
    /// </summary>
    public Vector3 BillboardFrontNormal { get; init; } = Vector3.UnitY;

    /// <summary>
    ///     TES4 rotate-about-up billboards (modes 1 and 5) and Skyrim's rigid ones (modes 2 and 4): the NiBillboardNode's
    ///     model-space frame. The renderer turns the card about the node origin (NifBillboardFacing.ResolveNodeWorld);
    ///     null keeps the <see cref="BillboardFrontNormal" /> route.
    /// </summary>
    public Matrix4x4? BillboardNodeFrame { get; init; }

    public bool IsLeafBillboard { get; init; }

    /// <summary>
    ///     One local-space center per baked particle quad. Null for ordinary geometry and
    ///     SpeedTree leaf cards. The blended renderer uses these to build a transient stable
    ///     back-to-front index order for the current camera.
    /// </summary>
    public Vector3[]? ParticleCenters { get; init; }

    /// <summary>
    ///     Optional owner of transient, time-sampled particle geometry. Null is the default/static path.
    ///     Its views are frame-ring-backed and therefore activated or cleared before every draw frame.
    /// </summary>
    public LiveParticleOwner12? LiveParticles { get; init; }

    /// <summary>BGSM/BGEM material addressing: clamp U when TileU is disabled.</summary>
    public bool ClampTextureU { get; init; }

    /// <summary>BGSM/BGEM material addressing: clamp V when TileV is disabled.</summary>
    public bool ClampTextureV { get; init; }

    /// <summary>SpeedTree bark/frond vertex route. TextureState.y = -1 tells the VS to decode the
    /// specialized TBN-magnitude wind payload while remaining distinct from leaf billboards.</summary>
    public bool IsSpeedTreeBranch { get; init; }

    /// <summary>TREE CNAM (RockSpeed, RustleSpeed); defaults to 1 for bare .spt meshes.</summary>
    public Vector2 SpeedTreeWindSpeeds { get; init; } = Vector2.One;

    /// <summary>Opt-in .spt runtime-LOD component/level, or null on the default single-LOD path.</summary>
    public SpeedTreeLodMetadata? SpeedTreeLod { get; init; }

    /// <summary>
    ///     LEGACY depth-writing-blend classification (blend + test + cutting threshold, e.g.
    ///     NVSeaPlant02). The renderer draws it inline BEFORE the water pass with a depth-writing
    ///     blend PSO on every stream-off route, so water occludes it from above instead of it
    ///     painting over the surface. Tested FO3/FNV hair (FalloutHairAlphaPolicy.WritesDepth) also
    ///     sets it, from the engine's rule rather than the heuristic; the world renderer keeps that
    ///     hair in its sorted list with depth writes instead of the pre-water hoist.
    /// </summary>
    public bool DepthWritingBlend { get; init; }

    /// <summary>
    ///     ENGINE z-write rule bit (decompile-proven — memory fnv_alpha_zwrite_order_re_2026_08_04):
    ///     TRUE when the engine turns z-write OFF for this shape (decal / hair flag with blend, except
    ///     tested FO3/FNV hair / NoLighting flags2-bit0-clear); FALSE for lit geometry, which keeps z-write even when
    ///     blended. Metadata-less shapes mirror <see cref="DepthWritingBlend" />. Consumed only by
    ///     the unified transparency stream's per-draw PSO choice.
    /// </summary>
    public bool EngineZWriteOff { get; init; }

    /// <summary>
    ///     NoLighting Shader Flags bit 31 "zbuffer test" CLEAR ⇒ depth test OFF (rare — the
    ///     authored default sets it). Same stream-only consumer as <see cref="EngineZWriteOff" />.
    /// </summary>
    public bool DepthTestOff { get; init; }

    /// <summary>
    ///     True for decal overlay geometry (BGSM decal byte / shader-flags bits 26-27 — grime,
    ///     cracks, posters authored coplanar with their backing surface). The renderer selects a
    ///     depth-biased PSO variant so the decal wins the depth tie instead of z-fighting.
    /// </summary>
    public bool IsDecal { get; init; }

    /// <summary>BGEM effect tint (base color × scale) multiplied into the source texture RGB;
    /// (1,1,1) for non-effect materials so the shader term is a no-op.</summary>
    public Vector3 EffectTint { get; init; } = Vector3.One;

    /// <summary>Source shader has External_Emittance and consumes the owning REFR's XEMI target.</summary>
    public bool UsesExternalEmittance { get; init; }

    /// <summary>BSEffect LightingInfluence blend weight; classic external-emittance paths use one.</summary>
    public float ExternalEmittanceInfluence { get; init; } = 1f;

    /// <summary>BGEM |N·V| opacity falloff (startAngle, stopAngle, startOpacity, stopOpacity);
    /// only consumed when <see cref="HasEffectFalloff" />.</summary>
    public Vector4 EffectFalloffParams { get; init; }

    /// <summary>True when the effect material enables the view-angle opacity falloff.</summary>
    public bool HasEffectFalloff { get; init; }

    /// <summary>
    ///     Scene-depth feather eligibility resolved once from authored soft-effect data or the
    ///     explicitly-scoped particle/effects fallback. Disabled for ordinary alpha geometry.
    /// </summary>
    public NifSoftParticleSettings SoftParticle { get; init; }

    /// <summary>
    ///     Constant UV scroll velocity (UV units/second) from a TES3 NiUVController looping ramp
    ///     (waterfalls, lava). Zero = static. The renderer fills the per-draw UV offset with
    ///     <c>frac(velocity × animClock)</c> — batching is unaffected because the velocity is a
    ///     property of the submesh, which IS the batch key.
    /// </summary>
    public Vector2 UvScrollVelocity { get; init; }

    /// <summary>
    ///     CPU skinning inputs for keyframe playback (raw skin-space base geometry + influences +
    ///     inverse binds), null for unskinned/unanimated submeshes. Consumed by the per-frame mesh
    ///     skinner together with the owning mesh's animation rig.
    /// </summary>
    public BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning.NifSubmeshSkin? Skin { get; init; }

    /// <summary>
    ///     CPU copy of the interleaved rest-pose vertices, retained ONLY for skinned submeshes
    ///     (<see cref="Skin" /> non-null) as the per-frame skinner's write template — it rewrites
    ///     position/normal and keeps uv/color/tangents. Null for the common static submesh.
    /// </summary>
    public Gpu.GpuMeshUploader.GpuVertex[]? RestPoseVertices { get; init; }

    /// <summary>
    ///     Per-frame skinned-pose vertex buffer override, set (or cleared) every frame by the CPU
    ///     mesh skinner for animated skinned meshes; null = draw the static rest-pose VB. Ring-buffer
    ///     backed — valid for the frame it was written, hence the clear-or-refresh-every-frame rule.
    ///     Render-thread only.
    /// </summary>
    public VertexBufferView? AnimatedVertexBufferView { get; set; }

    /// <summary>The vertex buffer the draw should bind this frame (live particle, skinned, then static).</summary>
    public VertexBufferView EffectiveVertexBufferView =>
        LiveParticles is { HasLiveFrame: true, VertexBufferView: { } live }
            ? live
            : AnimatedVertexBufferView ?? VertexBufferView;

    /// <summary>Current coherent index-buffer partner for <see cref="EffectiveVertexBufferView" />.</summary>
    public IndexBufferView EffectiveIndexBufferView =>
        LiveParticles is { HasLiveFrame: true, IndexBufferView: { } live }
            ? live
            : IndexBufferView;

    /// <summary>Zero during an authored quiet live interval; static count when live upload fell back.</summary>
    public int EffectiveIndexCount =>
        LiveParticles is { HasLiveFrame: true } live ? live.IndexCount : IndexCount;

    /// <summary>Per-quad centers matching the effective VB, for the transient camera-sort IB.</summary>
    public Vector3[]? EffectiveParticleCenters =>
        LiveParticles is { HasLiveFrame: true } live ? live.ParticleCenters : ParticleCenters;
}
#endif
