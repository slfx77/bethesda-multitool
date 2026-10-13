using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of BSLightingShaderProperty at the Fallout 4 key (cut-2 package K6; nif.xml at BS 130): the Shader
///     Type NiObjectNET stores before the Name, the Name (the .bgsm material path), the Fallout 4 Shader Flags 1 and 2,
///     UV Offset and UV Scale, the Texture Set link, Emissive Color and Emissive Multiple, Root Material, Texture Clamp
///     Mode, Alpha, Refraction Strength, Smoothness, Specular Color and Specular Strength, Subsurface Rolloff, Rimlight
///     Power, Backlight Power (stored only when Rimlight Power is float32 max), Grayscale to Palette Scale, Fresnel
///     Power, the Wetness parameters and the fields the shader type adds. The abstract 'Material' field is not stored.
/// </summary>
/// <remarks>
///     Views interpret decoded values and never compute offsets. The field order is retail-measured: every
///     BSLightingShaderProperty block in the Fallout 4 archives tiles exactly under it, and none tiles with the
///     abstract 'Material' read or with Backlight Power read as the fail-open evaluator would
///     (<c>TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-census.json</c>, controls A1 and A2).
/// </remarks>
internal sealed class NifFallout4LightingShaderView
{
    /// <summary>The block type.</summary>
    public const string Type = "BSLightingShaderProperty";

    /// <summary>The type-specific and optional field names, kept raw in native state.</summary>
    private static readonly string[] OptionalFields =
    [
        "Backlight Power", "Environment Map Scale", "Use Screen Space Reflections", "Wetness Control: Use SSR",
        "Skin Tint Color", "Skin Tint Alpha", "Hair Tint Color", "Max Passes", "Scale", "Parallax Inner Layer Thickness",
        "Parallax Refraction Scale", "Parallax Inner Layer Texture Scale", "Parallax Envmap Strength",
        "Sparkle Parameters", "Eye Cubemap Scale", "Left Eye Reflection Center", "Right Eye Reflection Center"
    ];

    private NifFallout4LightingShaderView(NifDecodedBlock block)
    {
        Block = block;
    }

    /// <summary>The decoded block.</summary>
    public NifDecodedBlock Block { get; }

    /// <summary>Shader Type (BSLightingShaderType).</summary>
    public uint ShaderType { get; private init; }

    /// <summary>The Name: the material file path, or empty.</summary>
    public string MaterialPath { get; private init; } = "";

    /// <summary>Shader Flags 1 (Fallout4ShaderPropertyFlags1).</summary>
    public uint ShaderFlags1 { get; private init; }

    /// <summary>Shader Flags 2 (Fallout4ShaderPropertyFlags2).</summary>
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

    /// <summary>The Root Material (a header string; empty for none).</summary>
    public string RootMaterial { get; private init; } = "";

    /// <summary>Texture Clamp Mode (TexClampMode).</summary>
    public uint TextureClampMode { get; private init; }

    /// <summary>Alpha (the material opacity).</summary>
    public float Alpha { get; private init; }

    /// <summary>Refraction Strength.</summary>
    public float RefractionStrength { get; private init; }

    /// <summary>Smoothness.</summary>
    public float Smoothness { get; private init; }

    /// <summary>Specular Color.</summary>
    public Vector3 SpecularColor { get; private init; }

    /// <summary>Specular Strength.</summary>
    public float SpecularStrength { get; private init; }

    /// <summary>Grayscale to Palette Scale.</summary>
    public float GrayscaleToPaletteScale { get; private init; }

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

    /// <summary>Reads the view of a decoded BS 130 BSLightingShaderProperty.</summary>
    /// <exception cref="InvalidDataException">A needed field did not decode, or decoded with another shape.</exception>
    public static NifFallout4LightingShaderView Read(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var root = block.Root;
        return new NifFallout4LightingShaderView(block)
        {
            ShaderType = (uint)NifModelPropertyFields.Integer(block, root, "Shader Type").RawBits,
            MaterialPath = NifModelPropertyFields.Name(block) ?? "",
            ShaderFlags1 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 1").RawBits,
            ShaderFlags2 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 2").RawBits,
            UvOffset = NifModelPropertyFields.TexCoord(block, root, "UV Offset"),
            UvScale = NifModelPropertyFields.TexCoord(block, root, "UV Scale"),
            TextureSet = NifModelPropertyFields.Ref(block, root, "Texture Set"),
            EmissiveColor = NifModelPropertyFields.Color3(block, root, "Emissive Color"),
            EmissiveMultiple = NifModelPropertyFields.Float(block, root, "Emissive Multiple"),
            RootMaterial = NifModelPropertyFields.String(block, root, "Root Material").Text ?? "",
            TextureClampMode = (uint)NifModelPropertyFields.Integer(block, root, "Texture Clamp Mode").RawBits,
            Alpha = NifModelPropertyFields.Float(block, root, "Alpha"),
            RefractionStrength = NifModelPropertyFields.Float(block, root, "Refraction Strength"),
            Smoothness = NifModelPropertyFields.Float(block, root, "Smoothness"),
            SpecularColor = NifModelPropertyFields.Color3(block, root, "Specular Color"),
            SpecularStrength = NifModelPropertyFields.Float(block, root, "Specular Strength"),
            GrayscaleToPaletteScale = NifModelPropertyFields.Float(block, root, "Grayscale to Palette Scale")
        };
    }

    /// <summary>The decoded members for native state: every value exactly as stored.</summary>
    public JsonObject ToJson()
    {
        var root = Block.Root;
        var json = new JsonObject
        {
            ["type"] = Type,
            ["shaderType"] = ShaderType,
            ["name"] = MaterialPath,
            ["shaderFlags1"] = ShaderFlags1,
            ["shaderFlags2"] = ShaderFlags2,
            ["uvOffset"] = new JsonArray(NifModelNativeValues.Float(UvOffset.X), NifModelNativeValues.Float(UvOffset.Y)),
            ["uvScale"] = new JsonArray(NifModelNativeValues.Float(UvScale.X), NifModelNativeValues.Float(UvScale.Y)),
            ["textureSet"] = TextureSet,
            ["emissiveColor"] = Color(EmissiveColor),
            ["emissiveMultiple"] = NifModelNativeValues.Float(EmissiveMultiple),
            ["rootMaterial"] = RootMaterial,
            ["textureClampMode"] = TextureClampMode,
            ["alpha"] = NifModelNativeValues.Float(Alpha),
            ["refractionStrength"] = NifModelNativeValues.Float(RefractionStrength),
            ["smoothness"] = NifModelNativeValues.Float(Smoothness),
            ["specularColor"] = Color(SpecularColor),
            ["specularStrength"] = NifModelNativeValues.Float(SpecularStrength),
            ["subsurfaceRolloff"] = Raw(root, "Subsurface Rolloff"),
            ["rimlightPower"] = Raw(root, "Rimlight Power"),
            ["grayscaleToPaletteScale"] = NifModelNativeValues.Float(GrayscaleToPaletteScale),
            ["fresnelPower"] = Raw(root, "Fresnel Power"),
            ["wetness"] = Raw(root, "Wetness")
        };
        foreach (var field in OptionalFields)
        {
            if (root.TryGet(field, out var value))
            {
                json[field] = NifModelNativeValues.ToJson(value);
            }
        }

        return json;
    }

    private static JsonNode? Raw(NifStructValue root, string field)
    {
        return root.TryGet(field, out var value) ? NifModelNativeValues.ToJson(value) : null;
    }

    private static JsonArray Color(Vector3 value)
    {
        return new JsonArray(NifModelNativeValues.Float(value.X), NifModelNativeValues.Float(value.Y),
            NifModelNativeValues.Float(value.Z));
    }
}
