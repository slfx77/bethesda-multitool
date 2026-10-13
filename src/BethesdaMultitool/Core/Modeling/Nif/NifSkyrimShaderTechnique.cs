using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The BSLightingShader technique TESV.exe draws a BSLightingShaderProperty with (cut-2 package K4b), implemented only
///     as far as the material mapping needs it: which feature bits and which unique feature survive, because they decide
///     whether vertex alpha is opacity, whether vertex RGB is applied, the specular term, the soft, rim and back-light
///     maps and which texture-set slots the technique samples.
/// </summary>
/// <remarks>
///     <para>
///         Read from TESV.exe (symbol build, COFF 0x51e657ad) and its shipped shaders, and independently verified:
///         TestOutput/skyrim-shader-re-20261012/REPORT.md section 3 and TestOutput/skyrim-shader-re-verify-20261012/
///         REPORT.md section 3 (the verifier wins where they differ). Four steps:
///     </para>
///     <list type="number">
///         <item>
///             BSLightingShaderProperty::MakeValidForRendering (0x00e31260): Glossiness at or below 0 becomes 1.0 when
///             SLSF1 Specular is set (0x00e313b5..0x00e31406, before the next rule); Tree_Anim is cleared without
///             Vertex_Colors; Eye_Environment_Mapping is cleared on a geometry with no skin instance (0x00e3146a..
///             0x00e314bd); Specular is cleared when Specular Color times Specular Strength is black (0x00e314c2..
///             0x00e314f9).
///         </item>
///         <item>
///             DetermineBaseTechnique (0x00e315d0, emulated for every bit): the feature bits (Vc 0x1 from SLSF2 5, Sk 0x2
///             from SLSF1 1, Msn 0x4 from SLSF1 12, Pt 0x8 from SLSF2 8, Spc 0x400 from SLSF1 0 or SLSF2 9, Sss, Rim and
///             Bk 0x800, 0x1000 and 0x2000 from SLSF2 25, 26 and 27, Projuv 0x10000 from SLSF1 23, anisotropic 0x20000
///             from SLSF2 21) and the unique feature in bits 21 to 26, a later rule overriding an earlier one.
///         </item>
///         <item>
///             GetPixelShaderID (0x00e641d0): Vc forced on, Pt cleared, Sk cleared unless Msn; the light bits 0xC3F0 are
///             not part of a package name.
///         </item>
///         <item>
///             FindLoadedTechniqueID (0x00e59fa0): the technique itself, then each of the ten masks at 0x01484eec
///             stripped independently from it, then the unique feature stripped (never for MultiIndexTriShapeSnow, 14)
///             and the same search again.
///         </item>
///     </list>
///     <para>
///         The loaded set is the 120 lighting pixel-shader packages Skyrim - Shaders.bsa ships
///         (shadersfx/lighting/059/p&lt;technique&gt;.fxp, as the verifier's census lists them). The vertex-shader map
///         FindLoadedTechniqueID also requires is NOT modeled: its id list was never extracted. Measured over the
///         verifier's 82,563 retail drawables (TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/receipts/
///         k4b-technique-check.json), this pixel-shader model reproduces every loaded-technique figure the verifier
///         reported except one drawable, an unskinned Eye_Environment_Mapping shader, which step 1 clears before
///         selection anyway.
///     </para>
/// </remarks>
internal sealed class NifSkyrimShaderTechnique
{
    /// <summary>Vc: vertex colors reach the shaders.</summary>
    public const uint VertexColorFeature = 0x1;

    /// <summary>Sk: skinned vertex shader.</summary>
    public const uint SkinnedFeature = 0x2;

    /// <summary>Msn: model-space normal map.</summary>
    public const uint ModelSpaceNormalFeature = 0x4;

    /// <summary>Pt: packed-tangent vertex format.</summary>
    public const uint PackedTangentFeature = 0x8;

    /// <summary>Spc: specular term.</summary>
    public const uint SpecularFeature = 0x400;

    /// <summary>Sss: soft (subsurface) lighting.</summary>
    public const uint SoftLightingFeature = 0x800;

    /// <summary>Rim: rim lighting.</summary>
    public const uint RimLightingFeature = 0x1000;

    /// <summary>Bk: back lighting.</summary>
    public const uint BackLightingFeature = 0x2000;

    /// <summary>Projuv: projected UV.</summary>
    public const uint ProjectedUvFeature = 0x10000;

    /// <summary>Anisotropic lighting.</summary>
    public const uint AnisotropicFeature = 0x20000;

    /// <summary>Msnspu: the model-space specular variant no NIF flag sets.</summary>
    public const uint ModelSpaceSpecularFeature = 0x100000;

    /// <summary>The unique-feature field, bits 21 to 26.</summary>
    public const uint UniqueMask = 0x7E00000;

    /// <summary>No unique feature (the plain technique).</summary>
    public const int NoUnique = 0;

    /// <summary>Unique feature 1, Envmap.</summary>
    public const int Envmap = 1;

    /// <summary>Unique feature 2, Glowmap.</summary>
    public const int Glowmap = 2;

    /// <summary>Unique feature 3, Parallax.</summary>
    public const int ParallaxUnique = 3;

    /// <summary>Unique feature 4, Facegen.</summary>
    public const int Facegen = 4;

    /// <summary>Unique feature 5, FacegenRGBTint.</summary>
    public const int FacegenRgbTint = 5;

    /// <summary>Unique feature 6, Hair.</summary>
    public const int Hair = 6;

    /// <summary>Unique feature 7, ParallaxOcc (no pixel shader ships).</summary>
    public const int ParallaxOcclusion = 7;

    /// <summary>Unique feature 8, MTLand.</summary>
    public const int MultiTextureLandscape = 8;

    /// <summary>Unique feature 9, LODLand.</summary>
    public const int LodLandscape = 9;

    /// <summary>Unique feature 11, MultiLayerParallax.</summary>
    public const int MultiLayerParallax = 11;

    /// <summary>Unique feature 12, Tree.</summary>
    public const int Tree = 12;

    /// <summary>Unique feature 13, LODObj.</summary>
    public const int LodObjects = 13;

    /// <summary>Unique feature 14, MultiIndexTriShapeSnow.</summary>
    public const int MultiIndexSnow = 14;

    /// <summary>Unique feature 15, LODObjHD.</summary>
    public const int LodObjectsHd = 15;

    /// <summary>Unique feature 16, Eye.</summary>
    public const int Eye = 16;

    /// <summary>Unique feature 18, LODLandNoise.</summary>
    public const int LodLandscapeNoise = 18;

    /// <summary>Unique feature 19, MTLandLODBlend.</summary>
    public const int MultiTextureLandscapeLodBlend = 19;

    /// <summary>The ten masks FindLoadedTechniqueID strips, each from the original technique (0x01484eec).</summary>
    private static readonly uint[] StripMasks =
        [0x800, 0x1000, 0x2000, 0x3800, 0x20000, 0x400, 0x40000, 0x40400, 0x3c00, 0x23c00];

    /// <summary>
    ///     The 120 lighting pixel-shader packages Skyrim - Shaders.bsa ships, by technique id with the light bits clear
    ///     (TestOutput/skyrim-shader-re-verify-20261012/out/v05_lighting_ps_rows.json).
    /// </summary>
    private static readonly HashSet<uint> ShippedPixelShaders =
    [
        0x1, 0x5, 0x7, 0x401, 0x405, 0x407, 0x801, 0x805, 0x807, 0xc01, 0xc05, 0xc07, 0x1001, 0x1401, 0x1801, 0x1c01,
        0x2001, 0x2401, 0x3001, 0x3401, 0x3801, 0x3c01, 0x10001, 0x10401, 0x10801, 0x10c01, 0x12001, 0x12401,
        0x20001, 0x20401, 0x20801, 0x20c01, 0x21801, 0x21c01, 0x23001, 0x23401, 0x30801, 0x30c01,
        0x200001, 0x200401, 0x200801, 0x200c01, 0x201001, 0x201401, 0x201801, 0x201c01, 0x202001, 0x202401,
        0x203001, 0x203401, 0x210001, 0x210401, 0x220001, 0x220401, 0x223001, 0x223401,
        0x400001, 0x400401, 0x400801, 0x400c01, 0x401001, 0x401401, 0x402001, 0x402401, 0x410001, 0x410401,
        0x600001, 0x600401,
        0x800001, 0x800401, 0x800807, 0x800c07,
        0xa00001, 0xa00401, 0xa00801, 0xa00805, 0xa00807, 0xa00c01, 0xa00c07,
        0xc00001, 0xc00401, 0xc00801, 0xc00c01, 0xc20001, 0xc20401,
        0x1000001,
        0x1200005, 0x1280005,
        0x1600001, 0x1600401, 0x1600801, 0x1600c01, 0x1601001, 0x1601401, 0x1602001, 0x1602401, 0x1603001, 0x1603401,
        0x1800001, 0x1800401, 0x1800801, 0x1800c01, 0x1810801, 0x1810c01,
        0x1a00001, 0x1a10001, 0x1a80001, 0x1a90001,
        0x1c10001, 0x1c10401,
        0x1e00001, 0x1e10001, 0x1e80001, 0x1e90001,
        0x2000001, 0x2000801, 0x2000c01,
        0x2400005, 0x2480005,
        0x2600001
    ];

    private NifSkyrimShaderTechnique(uint flags1, uint flags2, float glossiness, IReadOnlyList<string> adjustments,
        uint baseTechnique, uint? loaded)
    {
        Flags1 = flags1;
        Flags2 = flags2;
        Glossiness = glossiness;
        Adjustments = adjustments;
        Base = baseTechnique;
        Loaded = loaded;
    }

    /// <summary>Shader Flags 1 after MakeValidForRendering.</summary>
    public uint Flags1 { get; }

    /// <summary>Shader Flags 2 after MakeValidForRendering.</summary>
    public uint Flags2 { get; }

    /// <summary>The Glossiness after MakeValidForRendering (the stored value, or 1.0 when it clamped).</summary>
    public float Glossiness { get; }

    /// <summary>The MakeValidForRendering rules that changed something, by name.</summary>
    public IReadOnlyList<string> Adjustments { get; }

    /// <summary>DetermineBaseTechnique's technique.</summary>
    public uint Base { get; }

    /// <summary>FindLoadedTechniqueID's technique, or null when no shipped pixel shader matches.</summary>
    public uint? Loaded { get; }

    /// <summary>The technique the material follows: the loaded one, else the base one without its unique feature.</summary>
    public uint Features => Loaded ?? (Base & ~UniqueMask);

    /// <summary>The unique feature of <see cref="Features" />.</summary>
    public int UniqueFeature => (int)((Features & UniqueMask) >> 21);

    /// <summary>The unique feature DetermineBaseTechnique chose, before any fallback.</summary>
    public int BaseUniqueFeature => (int)((Base & UniqueMask) >> 21);

    /// <summary>
    ///     Whether the pixel shader multiplies its output alpha by vertex alpha: whenever Vc is on, except the Tree,
    ///     LODObj, LODObjHD and MTLand families (investigator row 6; verifier row 1b: 8,084 of the 8,652 lighting pixel
    ///     shaders multiply, the 480 + 4 + 4 + 80 of those four families do not; vertex shader 0x0 writes COLOR = 1).
    /// </summary>
    public bool VertexAlphaIsOpacity => Has(VertexColorFeature) && UniqueFeature is not (MultiTextureLandscape or Tree
        or LodObjects or LodObjectsHd);

    /// <summary>True when the feature bit survives in <see cref="Features" />.</summary>
    public bool Has(uint feature)
    {
        return (Features & feature) != 0;
    }

    /// <summary>Selects the technique for one shader on one geometry.</summary>
    /// <param name="flags1">Shader Flags 1 as stored.</param>
    /// <param name="flags2">Shader Flags 2 as stored.</param>
    /// <param name="glossiness">Glossiness as stored.</param>
    /// <param name="specularColor">Specular Color as stored.</param>
    /// <param name="specularStrength">Specular Strength as stored.</param>
    /// <param name="skinned">True when the geometry links a skin instance.</param>
    public static NifSkyrimShaderTechnique Select(uint flags1, uint flags2, float glossiness, Vector3 specularColor,
        float specularStrength, bool skinned)
    {
        var adjustments = new List<string>();
        if ((flags1 & NifSkyrimShaderFlags.Specular) != 0 && glossiness <= 0f)
        {
            glossiness = 1f;
            adjustments.Add("Glossiness at or below 0 with SLSF1 Specular set became 1.0");
        }

        if ((flags2 & NifSkyrimShaderFlags.TreeAnim) != 0 && (flags2 & NifSkyrimShaderFlags.VertexColors) == 0)
        {
            flags2 &= ~NifSkyrimShaderFlags.TreeAnim;
            adjustments.Add("Tree_Anim without Vertex_Colors was cleared");
        }

        if ((flags1 & NifSkyrimShaderFlags.EyeEnvironmentMapping) != 0 && !skinned)
        {
            flags1 &= ~NifSkyrimShaderFlags.EyeEnvironmentMapping;
            adjustments.Add("Eye_Environment_Mapping on a geometry with no skin instance was cleared");
        }

        if ((flags1 & NifSkyrimShaderFlags.Specular) != 0 && specularColor * specularStrength == Vector3.Zero)
        {
            flags1 &= ~NifSkyrimShaderFlags.Specular;
            adjustments.Add("Specular with a black Specular Color x Specular Strength was cleared");
        }

        var baseTechnique = DetermineBase(flags1, flags2);
        return new NifSkyrimShaderTechnique(flags1, flags2, glossiness, adjustments.AsReadOnly(), baseTechnique,
            FindLoaded(baseTechnique));
    }

    /// <summary>DetermineBaseTechnique: the feature bits and the unique feature of a flag pair.</summary>
    public static uint DetermineBase(uint flags1, uint flags2)
    {
        var technique = 0u;
        technique |= Bit(flags2, NifSkyrimShaderFlags.VertexColors, VertexColorFeature);
        technique |= Bit(flags1, NifSkyrimShaderFlags.Skinned, SkinnedFeature);
        technique |= Bit(flags1, NifSkyrimShaderFlags.ModelSpaceNormals, ModelSpaceNormalFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.PackedTangent, PackedTangentFeature);
        technique |= Bit(flags1, NifSkyrimShaderFlags.Specular, SpecularFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.MultiIndexSnow, SpecularFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.SoftLighting, SoftLightingFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.RimLighting, RimLightingFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.BackLighting, BackLightingFeature);
        technique |= Bit(flags1, NifSkyrimShaderFlags.ProjectedUv, ProjectedUvFeature);
        technique |= Bit(flags2, NifSkyrimShaderFlags.AnisotropicLighting, AnisotropicFeature);
        var unique = NoUnique;
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.EnvironmentMapping) != 0, Envmap);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.GlowMap) != 0, Glowmap);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.Parallax) != 0 &&
                                (flags1 & NifSkyrimShaderFlags.ParallaxOcclusion) == 0, ParallaxUnique);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.Facegen) != 0, Facegen);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.SkinTint) != 0, FacegenRgbTint);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.HairTint) != 0, Hair);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.ParallaxOcclusion) != 0, ParallaxOcclusion);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.Landscape) != 0, MultiTextureLandscape);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.NoLodLandBlend) != 0, MultiTextureLandscapeLodBlend);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.LodLandscape) != 0, LodLandscapeNoise);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.MultiLayerParallax) != 0, MultiLayerParallax);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.TreeAnim) != 0, Tree);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.LodObjects) != 0, LodObjects);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.HdLodObjects) != 0, LodObjectsHd);
        unique = Unique(unique, (flags2 & NifSkyrimShaderFlags.MultiIndexSnow) != 0 &&
                                (flags1 & NifSkyrimShaderFlags.ProjectedUv) != 0, MultiIndexSnow);
        unique = Unique(unique, (flags1 & NifSkyrimShaderFlags.EyeEnvironmentMapping) != 0, Eye);
        return technique | ((uint)unique << 21);
    }

    /// <summary>
    ///     FindLoadedTechniqueID over the shipped pixel shaders: the technique, then each strip mask from it, then the
    ///     same with the unique feature stripped (never for MultiIndexTriShapeSnow); null when nothing ships.
    /// </summary>
    public static uint? FindLoaded(uint technique)
    {
        if (Search(technique) is { } found)
        {
            return found;
        }

        return ((technique & UniqueMask) >> 21) == MultiIndexSnow ? null : Search(technique & ~UniqueMask);
    }

    /// <summary>GetPixelShaderID's package key: Vc forced, Pt cleared, Sk cleared unless Msn, light bits clear.</summary>
    public static uint PixelShaderKey(uint technique)
    {
        var key = (technique | VertexColorFeature) & ~PackedTangentFeature;
        if ((key & ModelSpaceNormalFeature) == 0)
        {
            key &= ~SkinnedFeature;
        }

        return key & ~0xC3F0u;
    }

    /// <summary>TESV.exe's name of a unique feature (GetTechniqueName 0x00e5c2b0).</summary>
    public static string UniqueName(int feature)
    {
        return feature switch
        {
            NoUnique => "None",
            Envmap => "Envmap",
            Glowmap => "Glowmap",
            ParallaxUnique => "Parallax",
            Facegen => "Facegen",
            FacegenRgbTint => "FacegenRGBTint",
            Hair => "Hair",
            ParallaxOcclusion => "ParallaxOcc",
            MultiTextureLandscape => "MTLand",
            LodLandscape => "LODLand",
            MultiLayerParallax => "MultiLayerParallax",
            Tree => "Tree",
            LodObjects => "LODObj",
            MultiIndexSnow => "MultiIndexTriShapeSnow",
            LodObjectsHd => "LODObjHD",
            Eye => "Eye",
            LodLandscapeNoise => "LODLandNoise",
            MultiTextureLandscapeLodBlend => "MTLandLODBlend",
            _ => string.Create(CultureInfo.InvariantCulture, $"unique feature {feature}")
        };
    }

    /// <summary>The selection for native state.</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["base"] = Hex(Base),
            ["baseUniqueFeature"] = UniqueName(BaseUniqueFeature),
            ["loaded"] = Loaded is { } loaded ? Hex(loaded) : null,
            ["uniqueFeature"] = UniqueName(UniqueFeature),
            ["pixelShaderPackage"] = Loaded is { } package
                ? string.Create(CultureInfo.InvariantCulture, $"p{PixelShaderKey(package):x}.fxp")
                : null,
            ["adjustments"] = new JsonArray(Adjustments.Select(adjustment => (JsonNode?)adjustment).ToArray()),
            ["model"] = "pixel-shader packages only; the vertex-shader map is not modeled"
        };
    }

    private static uint? Search(uint technique)
    {
        if (ShippedPixelShaders.Contains(PixelShaderKey(technique)))
        {
            return technique;
        }

        foreach (var mask in StripMasks)
        {
            var candidate = technique & ~mask;
            if (ShippedPixelShaders.Contains(PixelShaderKey(candidate)))
            {
                return candidate;
            }
        }

        return null;
    }

    private static uint Bit(uint flags, uint flag, uint feature)
    {
        return (flags & flag) != 0 ? feature : 0u;
    }

    private static int Unique(int current, bool applies, int feature)
    {
        return applies ? feature : current;
    }

    private static string Hex(uint value)
    {
        return "0x" + value.ToString("x", CultureInfo.InvariantCulture);
    }
}
