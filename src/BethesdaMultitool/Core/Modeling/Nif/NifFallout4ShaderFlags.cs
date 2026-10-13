namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The Fallout 4 shader flag bits the cut-2 package K6 material mapping reads, by their nif.xml names
///     (Fallout4ShaderPropertyFlags1 and Fallout4ShaderPropertyFlags2, versions #FO4#). The two words reuse some of
///     Skyrim's bit positions with other meanings (bit 8 of word 1 is RGB_Falloff, not Receive_Shadows), so they are
///     never read through <see cref="NifSkyrimShaderFlags" />.
/// </summary>
internal static class NifFallout4ShaderFlags
{
    /// <summary>F4SF1 bit 0, Specular.</summary>
    public const uint Specular = 1u << 0;

    /// <summary>F4SF1 bit 3, Vertex_Alpha.</summary>
    public const uint VertexAlpha = 1u << 3;

    /// <summary>F4SF1 bit 4, GreyscaleToPalette_Color.</summary>
    public const uint GreyscaleToPaletteColor = 1u << 4;

    /// <summary>F4SF1 bit 5, GreyscaleToPalette_Alpha.</summary>
    public const uint GreyscaleToPaletteAlpha = 1u << 5;

    /// <summary>F4SF1 bit 6, Use_Falloff.</summary>
    public const uint UseFalloff = 1u << 6;

    /// <summary>F4SF1 bit 7, Environment_Mapping.</summary>
    public const uint EnvironmentMapping = 1u << 7;

    /// <summary>F4SF1 bit 12, Model_Space_Normals.</summary>
    public const uint ModelSpaceNormals = 1u << 12;

    /// <summary>F4SF1 bit 15, Refraction.</summary>
    public const uint Refraction = 1u << 15;

    /// <summary>F4SF1 bit 22, Own_Emit.</summary>
    public const uint OwnEmit = 1u << 22;

    /// <summary>F4SF1 bit 26, Decal.</summary>
    public const uint Decal = 1u << 26;

    /// <summary>F4SF1 bit 27, Dynamic_Decal.</summary>
    public const uint DynamicDecal = 1u << 27;

    /// <summary>F4SF1 bit 30, Soft_Effect.</summary>
    public const uint SoftEffect = 1u << 30;

    /// <summary>F4SF1 bit 31, ZBuffer_Test.</summary>
    public const uint ZBufferTest = 1u << 31;

    /// <summary>F4SF2 bit 0, ZBuffer_Write.</summary>
    public const uint ZBufferWrite = 1u << 0;

    /// <summary>F4SF2 bit 4, Double_Sided.</summary>
    public const uint DoubleSided = 1u << 4;

    /// <summary>F4SF2 bit 5, Vertex_Colors.</summary>
    public const uint VertexColors = 1u << 5;

    /// <summary>F4SF2 bit 6, Glow_Map.</summary>
    public const uint GlowMap = 1u << 6;

    /// <summary>F4SF2 bit 30, Effect_Lighting.</summary>
    public const uint EffectLighting = 1u << 30;
}
