namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The Skyrim shader flag bits the K4 material mapping reads, exactly as nif.xml defines them:
///     SkyrimShaderPropertyFlags1 (SLSF1, nif.xml:14290-14392) and SkyrimShaderPropertyFlags2 (SLSF2,
///     nif.xml:14393-14470). Both BSLightingShaderProperty and BSEffectShaderProperty store the pair below BS 130. A bit
///     is a mask here; every other bit stays in native state as the raw flag words.
/// </summary>
internal static class NifSkyrimShaderFlags
{
    /// <summary>SLSF1 bit 0, Specular.</summary>
    public const uint Specular = 1u << 0;

    /// <summary>SLSF1 bit 3, Vertex_Alpha.</summary>
    public const uint VertexAlpha = 1u << 3;

    /// <summary>SLSF1 bit 4, Greyscale_To_PaletteColor.</summary>
    public const uint GreyscaleToPaletteColor = 1u << 4;

    /// <summary>SLSF1 bit 5, Greyscale_To_PaletteAlpha.</summary>
    public const uint GreyscaleToPaletteAlpha = 1u << 5;

    /// <summary>SLSF1 bit 6, Use_Falloff.</summary>
    public const uint UseFalloff = 1u << 6;

    /// <summary>SLSF1 bit 7, Environment_Mapping.</summary>
    public const uint EnvironmentMapping = 1u << 7;

    /// <summary>SLSF1 bit 11, Parallax.</summary>
    public const uint Parallax = 1u << 11;

    /// <summary>SLSF1 bit 12, Model_Space_Normals.</summary>
    public const uint ModelSpaceNormals = 1u << 12;

    /// <summary>SLSF1 bit 15, Refraction.</summary>
    public const uint Refraction = 1u << 15;

    /// <summary>SLSF1 bit 16, Fire_Refraction.</summary>
    public const uint FireRefraction = 1u << 16;

    /// <summary>SLSF1 bit 17, Eye_Environment_Mapping.</summary>
    public const uint EyeEnvironmentMapping = 1u << 17;

    /// <summary>SLSF1 bit 19, Screendoor_Alpha_Fade.</summary>
    public const uint ScreendoorAlphaFade = 1u << 19;

    /// <summary>SLSF1 bit 22, Own_Emit.</summary>
    public const uint OwnEmit = 1u << 22;

    /// <summary>SLSF1 bit 23, Projected_UV.</summary>
    public const uint ProjectedUv = 1u << 23;

    /// <summary>SLSF1 bit 26, Decal.</summary>
    public const uint Decal = 1u << 26;

    /// <summary>SLSF1 bit 27, Dynamic_Decal.</summary>
    public const uint DynamicDecal = 1u << 27;

    /// <summary>SLSF1 bit 28, Parallax_Occlusion.</summary>
    public const uint ParallaxOcclusion = 1u << 28;

    /// <summary>SLSF1 bit 29, External_Emittance.</summary>
    public const uint ExternalEmittance = 1u << 29;

    /// <summary>SLSF1 bit 30, Soft_Effect.</summary>
    public const uint SoftEffect = 1u << 30;

    /// <summary>SLSF1 bit 31, ZBuffer_Test.</summary>
    public const uint ZBufferTest = 1u << 31;

    /// <summary>SLSF2 bit 0, ZBuffer_Write.</summary>
    public const uint ZBufferWrite = 1u << 0;

    /// <summary>SLSF2 bit 4, Double_Sided.</summary>
    public const uint DoubleSided = 1u << 4;

    /// <summary>SLSF2 bit 5, Vertex_Colors.</summary>
    public const uint VertexColors = 1u << 5;

    /// <summary>SLSF2 bit 6, Glow_Map.</summary>
    public const uint GlowMap = 1u << 6;

    /// <summary>SLSF2 bit 9, Multi_Index_Snow.</summary>
    public const uint MultiIndexSnow = 1u << 9;

    /// <summary>SLSF2 bit 13, Billboard.</summary>
    public const uint Billboard = 1u << 13;

    /// <summary>SLSF2 bit 16, Wireframe.</summary>
    public const uint Wireframe = 1u << 16;

    /// <summary>SLSF2 bit 19, Premult_Alpha.</summary>
    public const uint PremultAlpha = 1u << 19;

    /// <summary>SLSF2 bit 21, Anisotropic_Lighting.</summary>
    public const uint AnisotropicLighting = 1u << 21;

    /// <summary>SLSF2 bit 24, Multi_Layer_Parallax.</summary>
    public const uint MultiLayerParallax = 1u << 24;

    /// <summary>SLSF2 bit 25, Soft_Lighting.</summary>
    public const uint SoftLighting = 1u << 25;

    /// <summary>SLSF2 bit 26, Rim_Lighting.</summary>
    public const uint RimLighting = 1u << 26;

    /// <summary>SLSF2 bit 27, Back_Lighting.</summary>
    public const uint BackLighting = 1u << 27;

    /// <summary>SLSF2 bit 29, Tree_Anim.</summary>
    public const uint TreeAnim = 1u << 29;

    /// <summary>SLSF2 bit 30, Effect_Lighting.</summary>
    public const uint EffectLighting = 1u << 30;

    /// <summary>
    ///     The SLSF1 bits whose engine effect is visible on the shaded surface and has no Shared carrier, each with the name
    ///     the uncarried fidelity row uses. A set bit of this list is reported; the other bits stay raw native state only
    ///     (shadow, LOD, fade and skinning hints change no pixel of a static export).
    /// </summary>
    public static IReadOnlyList<(uint Mask, string Name)> UncarriedFlags1 { get; } =
    [
        (Refraction, "Refraction"), (FireRefraction, "Fire_Refraction"), (ScreendoorAlphaFade, "Screendoor_Alpha_Fade"),
        (ProjectedUv, "Projected_UV"), (Decal, "Decal"), (DynamicDecal, "Dynamic_Decal"),
        (ParallaxOcclusion, "Parallax_Occlusion"), (ExternalEmittance, "External_Emittance"),
        (SoftEffect, "Soft_Effect")
    ];

    /// <summary>The SLSF2 bits of the same kind as <see cref="UncarriedFlags1" />.</summary>
    public static IReadOnlyList<(uint Mask, string Name)> UncarriedFlags2 { get; } =
    [
        (MultiIndexSnow, "Multi_Index_Snow"), (Billboard, "Billboard"), (Wireframe, "Wireframe"),
        (PremultAlpha, "Premult_Alpha"), (AnisotropicLighting, "Anisotropic_Lighting"),
        (MultiLayerParallax, "Multi_Layer_Parallax"), (SoftLighting, "Soft_Lighting"), (RimLighting, "Rim_Lighting"),
        (BackLighting, "Back_Lighting"), (TreeAnim, "Tree_Anim")
    ];
}
