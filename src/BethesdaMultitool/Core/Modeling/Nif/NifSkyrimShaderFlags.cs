namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The Skyrim shader flag bits the K4 material mapping reads, exactly as nif.xml defines them:
///     SkyrimShaderPropertyFlags1 (SLSF1, nif.xml:14290-14392) and SkyrimShaderPropertyFlags2 (SLSF2,
///     nif.xml:14393-14470). Both BSLightingShaderProperty and BSEffectShaderProperty store the pair below BS 130. A bit
///     is a mask here; every other bit stays in native state as the raw flag words.
/// </summary>
/// <remarks>
///     Cut-2 package K4b: which bit has a visible engine effect, and what it is, was read from TESV.exe
///     (TestOutput/skyrim-shader-re-20261012/REPORT.md, verified by TestOutput/skyrim-shader-re-verify-20261012/REPORT.md;
///     BSShaderProperty::GetFlag at 0x0048b3f0 reads the u64 at property +0x20, SLSF1 the low dword). TESV.exe never
///     reads SLSF1 3 Vertex_Alpha (verifier row 1a), so no rule here consumes it.
/// </remarks>
internal static class NifSkyrimShaderFlags
{
    /// <summary>SLSF1 bit 0, Specular.</summary>
    public const uint Specular = 1u << 0;

    /// <summary>SLSF1 bit 1, Skinned (the technique's Sk feature).</summary>
    public const uint Skinned = 1u << 1;

    /// <summary>SLSF1 bit 3, Vertex_Alpha (never read by TESV.exe).</summary>
    public const uint VertexAlpha = 1u << 3;

    /// <summary>SLSF1 bit 4, Greyscale_To_PaletteColor.</summary>
    public const uint GreyscaleToPaletteColor = 1u << 4;

    /// <summary>SLSF1 bit 5, Greyscale_To_PaletteAlpha.</summary>
    public const uint GreyscaleToPaletteAlpha = 1u << 5;

    /// <summary>SLSF1 bit 6, Use_Falloff.</summary>
    public const uint UseFalloff = 1u << 6;

    /// <summary>SLSF1 bit 7, Environment_Mapping.</summary>
    public const uint EnvironmentMapping = 1u << 7;

    /// <summary>SLSF1 bit 10, Facegen.</summary>
    public const uint Facegen = 1u << 10;

    /// <summary>SLSF1 bit 11, Parallax.</summary>
    public const uint Parallax = 1u << 11;

    /// <summary>SLSF1 bit 12, Model_Space_Normals.</summary>
    public const uint ModelSpaceNormals = 1u << 12;

    /// <summary>SLSF1 bit 14, Landscape.</summary>
    public const uint Landscape = 1u << 14;

    /// <summary>SLSF1 bit 15, Refraction.</summary>
    public const uint Refraction = 1u << 15;

    /// <summary>SLSF1 bit 16, Fire_Refraction.</summary>
    public const uint FireRefraction = 1u << 16;

    /// <summary>SLSF1 bit 17, Eye_Environment_Mapping.</summary>
    public const uint EyeEnvironmentMapping = 1u << 17;

    /// <summary>SLSF1 bit 18, Hair_Tint.</summary>
    public const uint HairTint = 1u << 18;

    /// <summary>SLSF1 bit 19, Screendoor_Alpha_Fade.</summary>
    public const uint ScreendoorAlphaFade = 1u << 19;

    /// <summary>SLSF1 bit 20, Localmap_Hide_Secret.</summary>
    public const uint LocalmapHideSecret = 1u << 20;

    /// <summary>SLSF1 bit 21, Skin_Tint (nif.xml's name; the FacegenRGBTint technique).</summary>
    public const uint SkinTint = 1u << 21;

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

    /// <summary>SLSF2 bit 1, LOD_Landscape.</summary>
    public const uint LodLandscape = 1u << 1;

    /// <summary>SLSF2 bit 2, LOD_Objects.</summary>
    public const uint LodObjects = 1u << 2;

    /// <summary>SLSF2 bit 4, Double_Sided.</summary>
    public const uint DoubleSided = 1u << 4;

    /// <summary>SLSF2 bit 5, Vertex_Colors.</summary>
    public const uint VertexColors = 1u << 5;

    /// <summary>SLSF2 bit 6, Glow_Map.</summary>
    public const uint GlowMap = 1u << 6;

    /// <summary>SLSF2 bit 8 (nif.xml Character_Lighting; TESV.exe's Pt packed-tangent technique bit).</summary>
    public const uint PackedTangent = 1u << 8;

    /// <summary>SLSF2 bit 9, Multi_Index_Snow.</summary>
    public const uint MultiIndexSnow = 1u << 9;

    /// <summary>SLSF2 bit 13, Billboard.</summary>
    public const uint Billboard = 1u << 13;

    /// <summary>SLSF2 bit 14, No_LOD_Land_Blend.</summary>
    public const uint NoLodLandBlend = 1u << 14;

    /// <summary>SLSF2 bit 16, Wireframe.</summary>
    public const uint Wireframe = 1u << 16;

    /// <summary>SLSF2 bit 17, Weapon_Blood.</summary>
    public const uint WeaponBlood = 1u << 17;

    /// <summary>SLSF2 bit 19, Premult_Alpha.</summary>
    public const uint PremultAlpha = 1u << 19;

    /// <summary>SLSF2 bit 21, Anisotropic_Lighting.</summary>
    public const uint AnisotropicLighting = 1u << 21;

    /// <summary>SLSF2 bit 22, No_Transparency_Multisampling.</summary>
    public const uint NoTransparencyMultisampling = 1u << 22;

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

    /// <summary>SLSF2 bit 31, HD_LOD_Objects.</summary>
    public const uint HdLodObjects = 1u << 31;

    /// <summary>
    ///     The SLSF1 bits of either shader whose engine effect is visible on the shaded surface and has no Shared carrier,
    ///     each with the name and reason of its uncarried fidelity row. A set bit of this list is reported; the other bits
    ///     stay raw native state only. Parallax_Occlusion is not among them: no ParallaxOcc pixel shader ships, so the
    ///     plain technique draws (investigator row 8c, verifier 4c).
    /// </summary>
    public static IReadOnlyList<(uint Mask, string Name, string Reason)> UncarriedFlags1 { get; } =
    [
        (Refraction, "Refraction", "refracts the scene behind the surface; no Shared carrier"),
        (FireRefraction, "Fire_Refraction", "refracts the scene behind the surface; no Shared carrier"),
        (ScreendoorAlphaFade, "Screendoor_Alpha_Fade", "a screen-door fade; no Shared carrier"),
        (LocalmapHideSecret, "Localmap_Hide_Secret",
            "MakeValidForRendering replaces the diffuse with the run-time hide-secret map (0 retail); no Shared carrier"),
        (ProjectedUv, "Projected_UV", "the Projuv technique bit: a projected run-time texture; no Shared carrier"),
        (Decal, "Decal",
            "a decal: TESV.exe drops its depth writes (carried) and adds a depth bias (fDepthBiasUnit when " +
            "bUseDepthBias, 0x00e6ef74..0x00e6efe3), which has no Shared carrier"),
        (DynamicDecal, "Dynamic_Decal",
            "a decal: TESV.exe drops its depth writes (carried) and adds a depth bias (fDepthBiasUnit when " +
            "bUseDepthBias, 0x00e6ef74..0x00e6efe3), which has no Shared carrier"),
        (ExternalEmittance, "External_Emittance", "the reference's emittance color replaces the emission at run time"),
        (SoftEffect, "Soft_Effect", "a soft-particle depth fade; no Shared carrier")
    ];

    /// <summary>
    ///     The SLSF2 bits a lighting shader reports whatever its technique (the technique-gated ones, Soft, Rim and Back
    ///     lighting, Anisotropic_Lighting, Multi_Layer_Parallax, Multi_Index_Snow and Tree_Anim, are reported by
    ///     <see cref="NifSkyrimShaderMaterial" /> only when the loaded technique keeps them).
    /// </summary>
    public static IReadOnlyList<(uint Mask, string Name, string Reason)> LightingFlags2 { get; } =
    [
        (Billboard, "Billboard", "no Shared carrier"),
        (Wireframe, "Wireframe", "no Shared carrier"),
        (PremultAlpha, "Premult_Alpha", "no Shared carrier")
    ];

    /// <summary>The SLSF2 bits an effect shader reports when set.</summary>
    public static IReadOnlyList<(uint Mask, string Name, string Reason)> EffectFlags2 { get; } =
    [
        (MultiIndexSnow, "Multi_Index_Snow", "no Shared carrier"),
        (Billboard, "Billboard", "no Shared carrier"),
        (Wireframe, "Wireframe", "no Shared carrier"),
        (WeaponBlood, "Weapon_Blood",
            "selects the Blood technique (0x00e47df9), which rebuilds color and alpha from an alpha ramp against " +
            "AlphaTestRef, fFalloffThreshold and fAlphaToRGBScale and blends source ZERO, destination SRCCOLOR; no " +
            "Shared carrier"),
        (PremultAlpha, "Premult_Alpha", "no Shared carrier"),
        (AnisotropicLighting, "Anisotropic_Lighting", "no Shared carrier"),
        (MultiLayerParallax, "Multi_Layer_Parallax", "no Shared carrier"),
        (SoftLighting, "Soft_Lighting", "no Shared carrier"),
        (RimLighting, "Rim_Lighting", "no Shared carrier"),
        (BackLighting, "Back_Lighting", "no Shared carrier"),
        (TreeAnim, "Tree_Anim", "no Shared carrier")
    ];
}
