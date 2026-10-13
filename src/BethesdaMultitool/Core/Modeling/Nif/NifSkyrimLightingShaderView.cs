using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of BSLightingShaderProperty at the Skyrim LE key (cut-2 package K4; nif.xml:9052-9056 and
///     15519-15700 below BS 130): the Shader Type NiObjectNET stores before the Name (onlyT BSLightingShaderProperty),
///     Shader Flags 1 and 2, UV Offset and UV Scale, the Texture Set link, Emissive Color and Emissive Multiple, Texture
///     Clamp Mode, Alpha, Refraction Strength, Glossiness, Specular Color and Specular Strength, Lighting Effect 1 and 2,
///     and the fields the shader type adds (Environment Map Scale at type 1, Skin Tint Color at 5, Hair Tint Color at 6,
///     Max Passes and Scale at 7, the four multilayer-parallax fields at 11, Sparkle Parameters at 14, Eye Cubemap Scale
///     and the two eye reflection centers at 16).
/// </summary>
/// <remarks>
///     Views interpret decoded values and never compute offsets. The field order is retail-measured: every one of the
///     82,455 BSLightingShaderProperty blocks the placed drawable geometry of the five Skyrim LE mesh archives links
///     tiles exactly under it, and none tiles without the leading Shader Type
///     (<c>TestOutput/cut2-k4-skyrim-le-reader-20261012/receipts/k4-census.json</c>, control C1).
/// </remarks>
internal sealed class NifSkyrimLightingShaderView
{
    /// <summary>The block type.</summary>
    public const string Type = "BSLightingShaderProperty";

    /// <summary>Shader Type 1, Environment Map.</summary>
    public const uint EnvironmentMapType = 1;

    /// <summary>Shader Type 2, Glow Shader.</summary>
    public const uint GlowType = 2;

    /// <summary>Shader Type 3, Parallax.</summary>
    public const uint ParallaxType = 3;

    /// <summary>Shader Type 4, Facegen.</summary>
    public const uint FacegenType = 4;

    /// <summary>Shader Type 5, Skin Tint.</summary>
    public const uint SkinTintType = 5;

    /// <summary>Shader Type 6, Hair Tint.</summary>
    public const uint HairTintType = 6;

    /// <summary>Shader Type 7, Parallax Occ (nif.xml: unimplemented).</summary>
    public const uint ParallaxOcclusionType = 7;

    /// <summary>Shader Type 11, MultiLayer Parallax.</summary>
    public const uint MultiLayerParallaxType = 11;

    /// <summary>Shader Type 14, Sparkle Snow.</summary>
    public const uint SparkleSnowType = 14;

    /// <summary>Shader Type 16, Eye Envmap.</summary>
    public const uint EyeEnvironmentMapType = 16;

    /// <summary>The type-specific field names nif.xml conditions on Shader Type, kept raw in native state.</summary>
    private static readonly string[] TypeFields =
    [
        "Environment Map Scale", "Skin Tint Color", "Hair Tint Color", "Max Passes", "Scale",
        "Parallax Inner Layer Thickness", "Parallax Refraction Scale", "Parallax Inner Layer Texture Scale",
        "Parallax Envmap Strength", "Sparkle Parameters", "Eye Cubemap Scale", "Left Eye Reflection Center",
        "Right Eye Reflection Center"
    ];

    private NifSkyrimLightingShaderView(NifDecodedBlock block)
    {
        Block = block;
    }

    /// <summary>The decoded block.</summary>
    public NifDecodedBlock Block { get; }

    /// <summary>Shader Type (BSLightingShaderType).</summary>
    public uint ShaderType { get; private init; }

    /// <summary>Shader Flags 1 (SLSF1).</summary>
    public uint ShaderFlags1 { get; private init; }

    /// <summary>Shader Flags 2 (SLSF2).</summary>
    public uint ShaderFlags2 { get; private init; }

    /// <summary>UV Offset, exactly as stored.</summary>
    public Vector2 UvOffset { get; private init; }

    /// <summary>UV Scale, exactly as stored.</summary>
    public Vector2 UvScale { get; private init; }

    /// <summary>The Texture Set link (-1 for none).</summary>
    public int TextureSet { get; private init; }

    /// <summary>Emissive Color.</summary>
    public Vector3 EmissiveColor { get; private init; }

    /// <summary>Emissive Multiple.</summary>
    public float EmissiveMultiple { get; private init; }

    /// <summary>Texture Clamp Mode (TexClampMode).</summary>
    public uint TextureClampMode { get; private init; }

    /// <summary>Alpha (the material opacity).</summary>
    public float Alpha { get; private init; }

    /// <summary>Refraction Strength.</summary>
    public float RefractionStrength { get; private init; }

    /// <summary>Glossiness (the specular power).</summary>
    public float Glossiness { get; private init; }

    /// <summary>Specular Color.</summary>
    public Vector3 SpecularColor { get; private init; }

    /// <summary>Specular Strength.</summary>
    public float SpecularStrength { get; private init; }

    /// <summary>Lighting Effect 1.</summary>
    public float LightingEffect1 { get; private init; }

    /// <summary>Lighting Effect 2.</summary>
    public float LightingEffect2 { get; private init; }

    /// <summary>Environment Map Scale (Shader Type 1), or null.</summary>
    public float? EnvironmentMapScale { get; private init; }

    /// <summary>Skin Tint Color (Shader Type 5), or null.</summary>
    public Vector3? SkinTintColor { get; private init; }

    /// <summary>Hair Tint Color (Shader Type 6), or null.</summary>
    public Vector3? HairTintColor { get; private init; }

    /// <summary>Eye Cubemap Scale (Shader Type 16), or null.</summary>
    public float? EyeCubemapScale { get; private init; }

    /// <summary>
    ///     Parallax Envmap Strength (Shader Type 11), or null: the fifth multilayer-parallax float, which SetupMaterial's
    ///     MultiLayerParallax case uploads as EnvmapData.x (material +0x8c, 0x00e5ab04..0x00e5ab13; cut-2 package K4b).
    /// </summary>
    public float? ParallaxEnvmapStrength { get; private init; }

    /// <summary>True when every bit of <paramref name="mask" /> is set in Shader Flags 1.</summary>
    public bool Has1(uint mask)
    {
        return (ShaderFlags1 & mask) == mask;
    }

    /// <summary>True when every bit of <paramref name="mask" /> is set in Shader Flags 2.</summary>
    public bool Has2(uint mask)
    {
        return (ShaderFlags2 & mask) == mask;
    }

    /// <summary>Reads the view of a decoded BSLightingShaderProperty.</summary>
    /// <exception cref="InvalidDataException">A needed field did not decode, or decoded with another shape.</exception>
    public static NifSkyrimLightingShaderView Read(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var root = block.Root;
        return new NifSkyrimLightingShaderView(block)
        {
            ShaderType = (uint)NifModelPropertyFields.Integer(block, root, "Shader Type").RawBits,
            ShaderFlags1 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 1").RawBits,
            ShaderFlags2 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 2").RawBits,
            UvOffset = NifModelPropertyFields.TexCoord(block, root, "UV Offset"),
            UvScale = NifModelPropertyFields.TexCoord(block, root, "UV Scale"),
            TextureSet = NifModelPropertyFields.Ref(block, root, "Texture Set"),
            EmissiveColor = NifModelPropertyFields.Color3(block, root, "Emissive Color"),
            EmissiveMultiple = NifModelPropertyFields.Float(block, root, "Emissive Multiple"),
            TextureClampMode = (uint)NifModelPropertyFields.Integer(block, root, "Texture Clamp Mode").RawBits,
            Alpha = NifModelPropertyFields.Float(block, root, "Alpha"),
            RefractionStrength = NifModelPropertyFields.Float(block, root, "Refraction Strength"),
            Glossiness = NifModelPropertyFields.Float(block, root, "Glossiness"),
            SpecularColor = NifModelPropertyFields.Color3(block, root, "Specular Color"),
            SpecularStrength = NifModelPropertyFields.Float(block, root, "Specular Strength"),
            LightingEffect1 = NifModelPropertyFields.Float(block, root, "Lighting Effect 1"),
            LightingEffect2 = NifModelPropertyFields.Float(block, root, "Lighting Effect 2"),
            EnvironmentMapScale = NifModelPropertyFields.OptionalFloat(block, root, "Environment Map Scale"),
            SkinTintColor = NifModelPropertyFields.OptionalColor3(block, root, "Skin Tint Color"),
            HairTintColor = NifModelPropertyFields.OptionalColor3(block, root, "Hair Tint Color"),
            EyeCubemapScale = NifModelPropertyFields.OptionalFloat(block, root, "Eye Cubemap Scale"),
            ParallaxEnvmapStrength = NifModelPropertyFields.OptionalFloat(block, root, "Parallax Envmap Strength")
        };
    }

    /// <summary>The decoded members for native state: every value exactly as stored.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["type"] = Type,
            ["shaderType"] = ShaderType,
            ["shaderFlags1"] = ShaderFlags1,
            ["shaderFlags2"] = ShaderFlags2,
            ["uvOffset"] = new JsonArray(NifModelNativeValues.Float(UvOffset.X), NifModelNativeValues.Float(UvOffset.Y)),
            ["uvScale"] = new JsonArray(NifModelNativeValues.Float(UvScale.X), NifModelNativeValues.Float(UvScale.Y)),
            ["textureSet"] = TextureSet,
            ["emissiveColor"] = Color(EmissiveColor),
            ["emissiveMultiple"] = NifModelNativeValues.Float(EmissiveMultiple),
            ["textureClampMode"] = TextureClampMode,
            ["alpha"] = NifModelNativeValues.Float(Alpha),
            ["refractionStrength"] = NifModelNativeValues.Float(RefractionStrength),
            ["glossiness"] = NifModelNativeValues.Float(Glossiness),
            ["specularColor"] = Color(SpecularColor),
            ["specularStrength"] = NifModelNativeValues.Float(SpecularStrength),
            ["lightingEffect1"] = NifModelNativeValues.Float(LightingEffect1),
            ["lightingEffect2"] = NifModelNativeValues.Float(LightingEffect2)
        };
        foreach (var field in TypeFields)
        {
            if (Block.Root.TryGet(field, out var value))
            {
                json[field] = NifModelNativeValues.ToJson(value);
            }
        }

        return json;
    }

    private static JsonArray Color(Vector3 value)
    {
        return new JsonArray(NifModelNativeValues.Float(value.X), NifModelNativeValues.Float(value.Y),
            NifModelNativeValues.Float(value.Z));
    }
}
