using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     Shader and texture-slot metadata resolved from a NIF shader property block.
/// </summary>
internal sealed class NifShaderTextureMetadata
{
    private IReadOnlyList<string?> _textureSlots = [];
    private Materials.SkyrimSeActorLightingParameters? _skyrimSeActorLighting;

    /// <summary>Strict BS100 actor values, separate from original TESV and absent from generic mesh/world routes.</summary>
    public Materials.SkyrimSeActorLightingParameters? SkyrimSeActorLighting => _skyrimSeActorLighting;

    /// <summary>Creates an owned descriptor retaining all source fields and explicit SSE actor lighting.</summary>
    /// <param name="lighting">Typed BS100 source values, never original-TESV inferred offsets.</param>
    /// <returns>A descriptor sharing immutable slot strings and retaining its original source profile.</returns>
    /// <remarks>Constant time and storage; the borrowed descriptor and texture list are unchanged.</remarks>
    internal NifShaderTextureMetadata WithSkyrimSeActorLighting(Materials.SkyrimSeActorLightingParameters lighting)
    {
        var result = (NifShaderTextureMetadata)MemberwiseClone();
        result._skyrimSeActorLighting = lighting;
        return result;
    }

    public string PropertyType { get; init; } = "";
    public uint? ShaderType { get; init; }
    public uint? ShaderFlags { get; init; }
    public uint? ShaderFlags2 { get; init; }

    /// <summary>Exact LE BS100 lighting bit12; native scenes use the K5-assumed TESV RBG model-normal interpretation.</summary>
    public bool UsesSkyrimSeModelSpaceNormals { get; init; }
    public float? EnvMapScale { get; init; }

    /// <summary>Environment Map Scale of a Skyrim (BS 83 and 100) block of shader type 1, or null.</summary>
    public float? SkyrimEnvironmentMapScale { get; init; }

    /// <summary>The eyeballs of a Skyrim (BS 83 and 100) block of shader type 16, or null.</summary>
    public SkyrimEyes? SkyrimEyes { get; init; }

    /// <summary>The soft, rim and back light of a Skyrim (BS 83 and 100) surface, or null for one without any.</summary>
    public SkyrimSideLight? SkyrimSideLight { get; init; }

    /// <summary>The highlight of a Skyrim (BS 83 and 100) surface, or null for a dull one.</summary>
    public SkyrimSurfaceHighlight? SkyrimHighlight { get; init; }

    /// <summary>The glow of a Skyrim (BS 83 and 100) surface, or null for one that gives off no light.</summary>
    public SkyrimSurfaceGlow? SkyrimGlow { get; init; }

    /// <summary>Strict original-TESV (BS83) inline lighting, before any actor TXST override.</summary>
    public Materials.OriginalSkyrimLightingParameters? OriginalSkyrimLighting { get; init; }

    /// <summary>
    ///     The block-side facts of a Fallout 4 (BS 130) BSLightingShaderProperty and its shape's NiAlphaProperty in
    ///     Fallout4.exe's field order, or null for every other block (FO4-MATERIALS; the precedence is
    ///     <see cref="Fallout4MaterialPrecedence" />). Its texture set is the block's own inline set, never the material
    ///     Name that <see cref="TextureSlots" /> carries when the inline set has no diffuse.
    /// </summary>
    public Fallout4LightingBlockFacts? Fallout4Lighting { get; init; }

    /// <summary>Original BS155 inline shader data; CRC flag lists remain distinct from legacy shader bit fields.</summary>
    public NifFallout76ShaderView? Fallout76InlineShader { get; init; }

    /// <summary>Authored BS83 type-6 Hair Tint Color, independent of actor HCLR and diffuse alpha.</summary>
    public Vector3? OriginalSkyrimHairTint { get; init; }

    /// <summary>
    ///     Raw FO3/FNV <c>BSShaderPPLightingProperty</c> parallax-occlusion tail. These values are
    ///     retained for inspection/POM work only; PC-final simple parallax does not consume them.
    /// </summary>
    public float? ParallaxMaxPasses { get; init; }

    public float? ParallaxScale { get; init; }

    /// <summary>Static shader-property UV transform authored before the texture reference.</summary>
    public Vector2 UvOffset { get; init; }

    public Vector2 UvScale { get; init; } = Vector2.One;

    /// <summary>
    ///     Inline Skyrim <c>BSEffectShaderProperty</c> base color. The engine uploads
    ///     <c>BaseColor.rgb * BaseColorScale</c> to the effect pixel shader; kept separate here so
    ///     the decoded values remain inspectable and the extractor can form the exact tint.
    /// </summary>
    public (float R, float G, float B, float A)? EffectBaseColor { get; init; }

    /// <summary>Inline Skyrim effect RGB multiplier (the float following Base Color).</summary>
    public float? EffectBaseColorScale { get; init; }

    /// <summary>The color strip of a Skyrim effect surface, or null when the surface does not use one.</summary>
    public EffectPalette? EffectPalette { get; init; }

    /// <summary>
    ///     Inline Skyrim effect lighting influence, normalized from the packed misc byte to 0..1.
    ///     Retail's selected unlit permutation computes
    ///     <c>rgb *= lerp(1, externalEmittanceColor, influence)</c>; the dormant Lit permutation
    ///     substitutes scene lighting for that color.
    /// </summary>
    public float? EffectLightingInfluence { get; init; }

    /// <summary>
    ///     Inline Skyrim effect view-angle falloff values. Callers apply these only when
    ///     SLSF1_Use_Falloff is set; retaining the raw quad mirrors the on-disk property.
    /// </summary>
    public (float StartAngle, float StopAngle, float StartOpacity, float StopOpacity)? EffectFalloff { get; init; }

    /// <summary>
    ///     Inline Skyrim-family <c>BSEffectShaderProperty.Soft Falloff Depth</c>. It is consumed only
    ///     when SLSF1_Soft_Effect (flags1 bit 30) is authored; null for legacy FO3/FNV shader
    ///     properties and layouts whose tail is unavailable, <see cref="Effects.NifSoftParticlePolicy.NeverSoft" /> for a
    ///     Skyrim property without the flag.
    /// </summary>
    public float? SoftEffectFalloffDepth { get; init; }

    /// <summary>
    ///     FO3/FNV BSShaderNoLightingProperty view-angle falloff (Start/Stop angle cosines +
    ///     Start/Stop opacity — the 4 floats after the shader's FileName, BS version &gt; 26).
    ///     The engine ramps effect opacity by |N·V| through these; without them, crossed-plane and
    ///     shell effects (dust storms, light-ray cones, glow fills) render as solid silhouettes.
    ///     Null when the block predates the fields or isn't a no-lighting shader.
    /// </summary>
    public (float StartAngle, float StopAngle, float StartOpacity, float StopOpacity)? NoLightingFalloff { get; init; }

    public IReadOnlyList<string?> TextureSlots { get => _textureSlots; init => _textureSlots = value; }

    /// <summary>Copies the descriptor with an owned, read-only snapshot of replacement texture slots.</summary>
    /// <param name="slots">Borrowed complete slot list; neither it nor this descriptor is modified.</param>
    /// <returns>A new descriptor retaining all nontexture source semantics.</returns>
    /// <exception cref="ArgumentNullException">The replacement list is null.</exception>
    /// <remarks>Costs linear time and storage in the slot count; immutable nontexture descriptors remain shared.</remarks>
    internal NifShaderTextureMetadata WithTextureSlots(IReadOnlyList<string?> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        var result = (NifShaderTextureMetadata)MemberwiseClone();
        result._textureSlots = Array.AsReadOnly(slots.ToArray());
        return result;
    }

    /// <summary>
    ///     FO4/FO76 external material path (<c>materials\….bgsm</c>/<c>.bgem</c>) from the shader's Name,
    ///     populated even when the inline texture set supplied a diffuse — the engine gives the material's
    ///     render state (alpha test/blend, two-sided, specular) priority over the NIF's inline properties.
    /// </summary>
    public string? MaterialPath { get; init; }

    public string? DiffusePath => GetTextureSlot(0);
    public string? NormalMapPath => GetTextureSlot(1);
    public string? GlowMapPath => GetTextureSlot(2);
    public string? HeightMapPath => GetTextureSlot(3);
    public string? EnvironmentMapPath => GetTextureSlot(4);
    public string? EnvironmentMaskPath => GetTextureSlot(5);

    public bool HasRemappableTextures =>
        ShaderFlags.HasValue && (ShaderFlags.Value & (1u << 25)) != 0;

    public string? GetTextureSlot(int index)
    {
        return index >= 0 && index < TextureSlots.Count
            ? TextureSlots[index]
            : null;
    }
}
