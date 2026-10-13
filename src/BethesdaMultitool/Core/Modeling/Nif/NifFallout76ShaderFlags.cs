namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The Fallout 76 shader flags the cut-2 package K7 material mapping reads. At BS 155 a shader's 'Shader Property
///     Data' stores no flag words: it stores two lists of 32-bit flag identifiers, SF1 and SF2, each entry one value of
///     nif.xml's BSShaderCRC32 enum (versions #F76#), and a flag is set when its value occurs in either list. The values
///     here are nif.xml's, by their names there.
/// </summary>
internal static class NifFallout76ShaderFlags
{
    /// <summary>BSShaderCRC32 CAST_SHADOWS.</summary>
    public const uint CastShadows = 1563274220u;

    /// <summary>BSShaderCRC32 ZBUFFER_TEST.</summary>
    public const uint ZBufferTest = 1740048692u;

    /// <summary>BSShaderCRC32 ZBUFFER_WRITE.</summary>
    public const uint ZBufferWrite = 3166356979u;

    /// <summary>BSShaderCRC32 TWO_SIDED.</summary>
    public const uint TwoSided = 759557230u;

    /// <summary>BSShaderCRC32 VERTEXCOLORS.</summary>
    public const uint VertexColors = 348504749u;

    /// <summary>BSShaderCRC32 PBR.</summary>
    public const uint Pbr = 731263983u;

    /// <summary>BSShaderCRC32 SKINNED.</summary>
    public const uint Skinned = 3744563888u;

    /// <summary>BSShaderCRC32 ENVMAP.</summary>
    public const uint Envmap = 2893749418u;

    /// <summary>BSShaderCRC32 VERTEX_ALPHA.</summary>
    public const uint VertexAlpha = 2333069810u;

    /// <summary>BSShaderCRC32 FACE.</summary>
    public const uint Face = 314919375u;

    /// <summary>BSShaderCRC32 GRAYSCALE_TO_PALETTE_COLOR.</summary>
    public const uint GrayscaleToPaletteColor = 442246519u;

    /// <summary>BSShaderCRC32 DECAL.</summary>
    public const uint Decal = 3849131744u;

    /// <summary>BSShaderCRC32 DYNAMIC_DECAL.</summary>
    public const uint DynamicDecal = 1576614759u;

    /// <summary>BSShaderCRC32 HAIRTINT.</summary>
    public const uint HairTint = 1264105798u;

    /// <summary>BSShaderCRC32 SKIN_TINT.</summary>
    public const uint SkinTint = 1483897208u;

    /// <summary>BSShaderCRC32 EMIT_ENABLED.</summary>
    public const uint EmitEnabled = 2262553490u;

    /// <summary>BSShaderCRC32 GLOWMAP.</summary>
    public const uint GlowMap = 2399422528u;

    /// <summary>BSShaderCRC32 REFRACTION.</summary>
    public const uint Refraction = 1957349758u;

    /// <summary>BSShaderCRC32 REFRACTION_FALLOFF.</summary>
    public const uint RefractionFalloff = 902349195u;

    /// <summary>BSShaderCRC32 NOFADE.</summary>
    public const uint NoFade = 2994043788u;

    /// <summary>BSShaderCRC32 INVERTED_FADE_PATTERN.</summary>
    public const uint InvertedFadePattern = 3030867718u;

    /// <summary>BSShaderCRC32 RGB_FALLOFF.</summary>
    public const uint RgbFalloff = 3448946507u;

    /// <summary>BSShaderCRC32 EXTERNAL_EMITTANCE.</summary>
    public const uint ExternalEmittance = 2150459555u;

    /// <summary>BSShaderCRC32 MODELSPACENORMALS.</summary>
    public const uint ModelSpaceNormals = 2548465567u;

    /// <summary>BSShaderCRC32 TRANSFORM_CHANGED.</summary>
    public const uint TransformChanged = 3196772338u;

    /// <summary>BSShaderCRC32 EFFECT_LIGHTING.</summary>
    public const uint EffectLighting = 3473438218u;

    /// <summary>BSShaderCRC32 FALLOFF.</summary>
    public const uint Falloff = 3980660124u;

    /// <summary>BSShaderCRC32 SOFT_EFFECT.</summary>
    public const uint SoftEffect = 3503164976u;

    /// <summary>BSShaderCRC32 GRAYSCALE_TO_PALETTE_ALPHA.</summary>
    public const uint GrayscaleToPaletteAlpha = 2901038324u;

    /// <summary>BSShaderCRC32 WEAPON_BLOOD.</summary>
    public const uint WeaponBlood = 2078326675u;

    /// <summary>BSShaderCRC32 LOD_OBJECTS.</summary>
    public const uint LodObjects = 2896726515u;

    /// <summary>BSShaderCRC32 NO_EXPOSURE.</summary>
    public const uint NoExposure = 3707406987u;

    /// <summary>Every nif.xml BSShaderCRC32 value by its name (for the native facts).</summary>
    public static IReadOnlyDictionary<uint, string> Names { get; } = new Dictionary<uint, string>
    {
        [CastShadows] = "CAST_SHADOWS", [ZBufferTest] = "ZBUFFER_TEST", [ZBufferWrite] = "ZBUFFER_WRITE",
        [TwoSided] = "TWO_SIDED", [VertexColors] = "VERTEXCOLORS", [Pbr] = "PBR", [Skinned] = "SKINNED",
        [Envmap] = "ENVMAP", [VertexAlpha] = "VERTEX_ALPHA", [Face] = "FACE",
        [GrayscaleToPaletteColor] = "GRAYSCALE_TO_PALETTE_COLOR", [Decal] = "DECAL", [DynamicDecal] = "DYNAMIC_DECAL",
        [HairTint] = "HAIRTINT", [SkinTint] = "SKIN_TINT", [EmitEnabled] = "EMIT_ENABLED", [GlowMap] = "GLOWMAP",
        [Refraction] = "REFRACTION", [RefractionFalloff] = "REFRACTION_FALLOFF", [NoFade] = "NOFADE",
        [InvertedFadePattern] = "INVERTED_FADE_PATTERN", [RgbFalloff] = "RGB_FALLOFF",
        [ExternalEmittance] = "EXTERNAL_EMITTANCE", [ModelSpaceNormals] = "MODELSPACENORMALS",
        [TransformChanged] = "TRANSFORM_CHANGED", [EffectLighting] = "EFFECT_LIGHTING", [Falloff] = "FALLOFF",
        [SoftEffect] = "SOFT_EFFECT", [GrayscaleToPaletteAlpha] = "GRAYSCALE_TO_PALETTE_ALPHA",
        [WeaponBlood] = "WEAPON_BLOOD", [LodObjects] = "LOD_OBJECTS", [NoExposure] = "NO_EXPOSURE"
    };

    /// <summary>The nif.xml name of a stored flag identifier, or its hexadecimal value when nif.xml names none.</summary>
    public static string NameOf(uint value)
    {
        return Names.TryGetValue(value, out var name)
            ? name
            : "0x" + value.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
    }
}
