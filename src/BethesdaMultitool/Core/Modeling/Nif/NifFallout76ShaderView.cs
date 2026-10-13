using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of BSLightingShaderProperty or BSEffectShaderProperty at the Fallout 76 key (cut-2 package K7;
///     nif.xml at BS 155). The block stores its NiObjectNET fields (no Shader Type before the Name: nif.xml gives that
///     field to BS 83 to 139 only) and then, only when the Name holds no string (nif.xml <c>cond="!$Name"</c>), its
///     'Shader Property Data': BSLightingShaderPropertyDataGTEFO76 or BSEffectShaderPropertyDataGTEFO76. A shader whose
///     Name holds a string (on retail a .bgsm or .bgem path) stores nothing else: its material is the file. Every field
///     of the data struct is read here exactly as stored.
/// </summary>
/// <remarks>
///     Views interpret decoded values and never compute offsets. The layout is retail-measured: every Fallout 76 shader
///     block tiles exactly under it, with the data present exactly when the Name is empty
///     (<c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-census-*.json</c>, control D1). The two flag lists
///     replace Fallout 4's flag words: each entry is a BSShaderCRC32 identifier (<see cref="NifFallout76ShaderFlags" />).
/// </remarks>
internal sealed class NifFallout76ShaderView
{
    /// <summary>The lighting shader block type.</summary>
    public const string LightingType = "BSLightingShaderProperty";

    /// <summary>The effect shader block type.</summary>
    public const string EffectType = "BSEffectShaderProperty";

    /// <summary>The field that holds the shader data when the Name is empty.</summary>
    public const string DataField = "Shader Property Data";

    private static readonly string[] LightingOptionalFields =
    [
        "Translucency", "Num Texture Arrays", "Texture Arrays", "Skin Tint Color", "Hair Tint Color", "Max Passes",
        "Scale", "Parallax Inner Layer Thickness", "Parallax Refraction Scale", "Parallax Inner Layer Texture Scale",
        "Parallax Envmap Strength", "Sparkle Parameters", "Eye Cubemap Scale", "Left Eye Reflection Center",
        "Right Eye Reflection Center"
    ];

    private NifFallout76ShaderView(NifDecodedBlock block, NifStructValue? data, uint[] flags1, uint[] flags2)
    {
        Block = block;
        Data = data;
        Flags1 = flags1;
        Flags2 = flags2;
    }

    /// <summary>The decoded block.</summary>
    public NifDecodedBlock Block { get; }

    /// <summary>True for BSLightingShaderProperty, false for BSEffectShaderProperty.</summary>
    public bool IsLighting => string.Equals(Block.Type, LightingType, StringComparison.Ordinal);

    /// <summary>The Name exactly as stored (the material file path, or empty).</summary>
    public string Name { get; private init; } = "";

    /// <summary>The 'Shader Property Data' struct, or null when the Name holds a string (the block stores none).</summary>
    public NifStructValue? Data { get; }

    /// <summary>True when the block stores its 'Shader Property Data'.</summary>
    public bool HasData => Data is not null;

    /// <summary>SF1: the first flag list, exactly as stored (empty without data).</summary>
    public IReadOnlyList<uint> Flags1 { get; }

    /// <summary>SF2: the second flag list, exactly as stored (empty without data).</summary>
    public IReadOnlyList<uint> Flags2 { get; }

    /// <summary>Shader Type (BSShaderType155; lighting data only, else 0).</summary>
    public uint ShaderType { get; private init; }

    /// <summary>UV Offset, exactly as stored.</summary>
    public Vector2 UvOffset { get; private init; }

    /// <summary>UV Scale, exactly as stored.</summary>
    public Vector2 UvScale { get; private init; } = Vector2.One;

    /// <summary>The Texture Set link (lighting data; -1 for none).</summary>
    public int TextureSet { get; private init; } = -1;

    /// <summary>Emissive Color (lighting data).</summary>
    public Vector3 EmissiveColor { get; private init; }

    /// <summary>Emissive Multiple (lighting data).</summary>
    public float EmissiveMultiple { get; private init; }

    /// <summary>The Root Material (lighting data; a header string, empty for none).</summary>
    public string RootMaterial { get; private init; } = "";

    /// <summary>
    ///     Texture Clamp Mode: the lighting data's TexClampMode, or the effect data's Shader Misc Params bits 0-7.
    /// </summary>
    public uint TextureClampMode { get; private init; }

    /// <summary>Alpha (lighting data: the material opacity).</summary>
    public float Alpha { get; private init; } = 1f;

    /// <summary>Refraction Strength (lighting data).</summary>
    public float RefractionStrength { get; private init; }

    /// <summary>Smoothness (lighting data).</summary>
    public float Smoothness { get; private init; }

    /// <summary>Specular Color (lighting data).</summary>
    public Vector3 SpecularColor { get; private init; }

    /// <summary>Specular Strength (lighting data).</summary>
    public float SpecularStrength { get; private init; }

    /// <summary>Grayscale to Palette Scale (lighting data).</summary>
    public float GrayscaleToPaletteScale { get; private init; }

    /// <summary>The effect data's Source Texture (empty otherwise).</summary>
    public NifSizedStringValue? SourceTexture { get; private init; }

    /// <summary>The effect data's Shader Misc Params bitfield, exactly as stored.</summary>
    public uint MiscParams { get; private init; }

    /// <summary>The effect falloff: start angle, stop angle, start opacity, stop opacity (effect data).</summary>
    public Vector4 Falloff { get; private init; }

    /// <summary>The effect Base Color, exactly as stored (effect data; white otherwise).</summary>
    public Vector4 BaseColor { get; private init; } = Vector4.One;

    /// <summary>The effect Base Color Scale (effect data).</summary>
    public float BaseColorScale { get; private init; } = 1f;

    /// <summary>The effect Soft Falloff Depth (effect data).</summary>
    public float SoftFalloffDepth { get; private init; }

    /// <summary>True when <paramref name="flag" /> occurs in SF1 or SF2.</summary>
    public bool Has(uint flag)
    {
        return Flags1.Contains(flag) || Flags2.Contains(flag);
    }

    /// <summary>An inline string of the effect data (null when absent or without data).</summary>
    public NifSizedStringValue? EffectString(string field)
    {
        return Data is { } data ? NifModelPropertyFields.OptionalSizedString(Block, data, field) : null;
    }

    /// <summary>Reads the view of a decoded BS 155 lighting or effect shader.</summary>
    /// <exception cref="InvalidDataException">A needed field did not decode, or decoded with another shape.</exception>
    public static NifFallout76ShaderView Read(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var name = block.Root.TryGet("Name", out var stored) && stored is NifStringValue { Text: { } text } ? text : "";
        if (!block.Root.TryGet(DataField, out var value))
        {
            return new NifFallout76ShaderView(block, null, [], []) { Name = name };
        }

        if (value is not NifStructValue data)
        {
            throw new InvalidDataException(
                $"NIF block {block.Index} ({block.Type}) did not decode its '{DataField}' as a struct.");
        }

        var flags1 = FlagList(block, data, "SF1");
        var flags2 = FlagList(block, data, "SF2");
        if (string.Equals(block.Type, LightingType, StringComparison.Ordinal))
        {
            return new NifFallout76ShaderView(block, data, flags1, flags2)
            {
                Name = name,
                ShaderType = (uint)NifModelPropertyFields.Integer(block, data, "Shader Type").RawBits,
                UvOffset = NifModelPropertyFields.TexCoord(block, data, "UV Offset"),
                UvScale = NifModelPropertyFields.TexCoord(block, data, "UV Scale"),
                TextureSet = NifModelPropertyFields.Ref(block, data, "Texture Set"),
                EmissiveColor = NifModelPropertyFields.Color3(block, data, "Emissive Color"),
                EmissiveMultiple = NifModelPropertyFields.Float(block, data, "Emissive Multiple"),
                RootMaterial = NifModelPropertyFields.String(block, data, "Root Material").Text ?? "",
                TextureClampMode = (uint)NifModelPropertyFields.Integer(block, data, "Texture Clamp Mode").RawBits,
                Alpha = NifModelPropertyFields.Float(block, data, "Alpha"),
                RefractionStrength = NifModelPropertyFields.Float(block, data, "Refraction Strength"),
                Smoothness = NifModelPropertyFields.Float(block, data, "Smoothness"),
                SpecularColor = NifModelPropertyFields.Color3(block, data, "Specular Color"),
                SpecularStrength = NifModelPropertyFields.Float(block, data, "Specular Strength"),
                GrayscaleToPaletteScale = NifModelPropertyFields.Float(block, data, "Grayscale to Palette Scale")
            };
        }

        var misc = (uint)NifModelPropertyFields.Integer(block, data, "Shader Misc Params").RawBits;
        return new NifFallout76ShaderView(block, data, flags1, flags2)
        {
            Name = name,
            UvOffset = NifModelPropertyFields.TexCoord(block, data, "UV Offset"),
            UvScale = NifModelPropertyFields.TexCoord(block, data, "UV Scale"),
            SourceTexture = NifModelPropertyFields.OptionalSizedString(block, data, "Source Texture"),
            MiscParams = misc,
            TextureClampMode = misc & 0xFF,
            Falloff = new Vector4(NifModelPropertyFields.Float(block, data, "Falloff Start Angle"),
                NifModelPropertyFields.Float(block, data, "Falloff Stop Angle"),
                NifModelPropertyFields.Float(block, data, "Falloff Start Opacity"),
                NifModelPropertyFields.Float(block, data, "Falloff Stop Opacity")),
            BaseColor = NifModelPropertyFields.Color4(block, data, "Base Color"),
            BaseColorScale = NifModelPropertyFields.Float(block, data, "Base Color Scale"),
            SoftFalloffDepth = NifModelPropertyFields.Float(block, data, "Soft Falloff Depth")
        };
    }

    /// <summary>The decoded members for native state: every value exactly as stored, the flags by their nif.xml names.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["type"] = Block.Type,
            ["name"] = Name,
            ["shaderPropertyData"] = HasData
                ? "stored (the Name holds no string)"
                : "not stored: the Name holds a string, so nif.xml's cond '!$Name' is false"
        };
        if (Data is not { } data)
        {
            return json;
        }

        json["sf1"] = FlagNames(Flags1);
        json["sf2"] = FlagNames(Flags2);
        foreach (var field in data.Fields)
        {
            if (field.Name is "SF1" or "SF2" || json.ContainsKey(field.Name))
            {
                continue;
            }

            json[field.Name] = NifModelNativeValues.ToJson(field.Value);
        }

        return json;
    }

    /// <summary>The lighting data's type-dependent fields present in this block (for the uncarried rows).</summary>
    public IEnumerable<(string Field, NifValue Value)> LightingOptionals()
    {
        if (Data is not { } data)
        {
            yield break;
        }

        foreach (var field in LightingOptionalFields)
        {
            if (data.TryGet(field, out var value))
            {
                yield return (field, value);
            }
        }
    }

    private static uint[] FlagList(NifDecodedBlock block, NifStructValue data, string field)
    {
        if (!data.TryGet(field, out var value))
        {
            return [];
        }

        if (value is not NifArrayValue { IsRows: false } list)
        {
            throw new InvalidDataException(
                $"NIF block {block.Index} ({block.Type}) did not decode '{field}' as a list of BSShaderCRC32 values.");
        }

        var result = new uint[list.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = list.Items[i] is NifIntegerValue { ByteWidth: 4 } entry
                ? (uint)entry.RawBits
                : throw new InvalidDataException(
                    $"NIF block {block.Index} ({block.Type}) did not decode '{field}' entry {i} as a 32-bit value.");
        }

        return result;
    }

    private static JsonArray FlagNames(IReadOnlyList<uint> flags)
    {
        return new JsonArray(flags.Select(flag => (JsonNode?)NifFallout76ShaderFlags.NameOf(flag)).ToArray());
    }
}
