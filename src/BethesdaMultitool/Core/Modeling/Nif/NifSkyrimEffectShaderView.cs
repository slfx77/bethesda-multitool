using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of BSEffectShaderProperty at the Skyrim LE key (cut-2 package K4; nif.xml:15911-16001 below BS 130):
///     Shader Flags 1 and 2, UV Offset and UV Scale, the inline Source Texture, the Shader Misc Params bitfield (Texture
///     Clamp Mode bits 0-7, Lighting Influence bits 8-15, Env Map Min LOD bits 16-23, nif.xml:6917-6925), the four
///     falloff values, Base Color, Base Color Scale, Soft Falloff Depth and the inline Greyscale Texture.
/// </summary>
/// <remarks>
///     The field order is retail-measured: all 6,267 BSEffectShaderProperty blocks the placed drawable geometry of the five
///     Skyrim LE mesh archives links tile exactly under it
///     (<c>TestOutput/cut2-k4-skyrim-le-reader-20261012/receipts/k4-census.json</c>).
/// </remarks>
internal sealed class NifSkyrimEffectShaderView
{
    /// <summary>The block type.</summary>
    public const string Type = "BSEffectShaderProperty";

    private NifSkyrimEffectShaderView(NifSizedStringValue sourceTexture, NifSizedStringValue greyscaleTexture)
    {
        SourceTexture = sourceTexture;
        GreyscaleTexture = greyscaleTexture;
    }

    /// <summary>Shader Flags 1 (SLSF1).</summary>
    public uint ShaderFlags1 { get; private init; }

    /// <summary>Shader Flags 2 (SLSF2).</summary>
    public uint ShaderFlags2 { get; private init; }

    /// <summary>UV Offset, exactly as stored.</summary>
    public Vector2 UvOffset { get; private init; }

    /// <summary>UV Scale, exactly as stored.</summary>
    public Vector2 UvScale { get; private init; }

    /// <summary>The inline Source Texture path.</summary>
    public NifSizedStringValue SourceTexture { get; }

    /// <summary>The Shader Misc Params bitfield, exactly as stored.</summary>
    public uint MiscParams { get; private init; }

    /// <summary>Texture Clamp Mode (TexClampModeB, Shader Misc Params bits 0-7).</summary>
    public uint TextureClampMode => MiscParams & 0xFF;

    /// <summary>Lighting Influence (Shader Misc Params bits 8-15).</summary>
    public uint LightingInfluence => (MiscParams >> 8) & 0xFF;

    /// <summary>Env Map Min LOD (Shader Misc Params bits 16-23).</summary>
    public uint EnvironmentMapMinLod => (MiscParams >> 16) & 0xFF;

    /// <summary>Falloff Start Angle (a cosine).</summary>
    public float FalloffStartAngle { get; private init; }

    /// <summary>Falloff Stop Angle (a cosine).</summary>
    public float FalloffStopAngle { get; private init; }

    /// <summary>Falloff Start Opacity.</summary>
    public float FalloffStartOpacity { get; private init; }

    /// <summary>Falloff Stop Opacity.</summary>
    public float FalloffStopOpacity { get; private init; }

    /// <summary>Base Color (RGBA), exactly as stored.</summary>
    public Vector4 BaseColor { get; private init; }

    /// <summary>Base Color Scale, exactly as stored.</summary>
    public float BaseColorScale { get; private init; }

    /// <summary>Soft Falloff Depth.</summary>
    public float SoftFalloffDepth { get; private init; }

    /// <summary>The inline Greyscale Texture (the palette path).</summary>
    public NifSizedStringValue GreyscaleTexture { get; }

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

    /// <summary>Reads the view of a decoded BSEffectShaderProperty.</summary>
    /// <exception cref="InvalidDataException">A needed field did not decode, or decoded with another shape.</exception>
    public static NifSkyrimEffectShaderView Read(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var root = block.Root;
        return new NifSkyrimEffectShaderView(Required(block, root, "Source Texture"),
            Required(block, root, "Greyscale Texture"))
        {
            ShaderFlags1 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 1").RawBits,
            ShaderFlags2 = (uint)NifModelPropertyFields.Integer(block, root, "Shader Flags 2").RawBits,
            UvOffset = NifModelPropertyFields.TexCoord(block, root, "UV Offset"),
            UvScale = NifModelPropertyFields.TexCoord(block, root, "UV Scale"),
            MiscParams = (uint)NifModelPropertyFields.Integer(block, root, "Shader Misc Params").RawBits,
            FalloffStartAngle = NifModelPropertyFields.Float(block, root, "Falloff Start Angle"),
            FalloffStopAngle = NifModelPropertyFields.Float(block, root, "Falloff Stop Angle"),
            FalloffStartOpacity = NifModelPropertyFields.Float(block, root, "Falloff Start Opacity"),
            FalloffStopOpacity = NifModelPropertyFields.Float(block, root, "Falloff Stop Opacity"),
            BaseColor = NifModelPropertyFields.Color4(block, root, "Base Color"),
            BaseColorScale = NifModelPropertyFields.Float(block, root, "Base Color Scale"),
            SoftFalloffDepth = NifModelPropertyFields.Float(block, root, "Soft Falloff Depth")
        };
    }

    /// <summary>The decoded members for native state: every value exactly as stored.</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["type"] = Type,
            ["shaderFlags1"] = ShaderFlags1,
            ["shaderFlags2"] = ShaderFlags2,
            ["uvOffset"] = new JsonArray(NifModelNativeValues.Float(UvOffset.X), NifModelNativeValues.Float(UvOffset.Y)),
            ["uvScale"] = new JsonArray(NifModelNativeValues.Float(UvScale.X), NifModelNativeValues.Float(UvScale.Y)),
            ["sourceTexture"] = NifModelNativeValues.Text(SourceTexture.RawBytes.Span),
            ["shaderMiscParams"] = MiscParams,
            ["textureClampMode"] = TextureClampMode,
            ["lightingInfluence"] = LightingInfluence,
            ["environmentMapMinLod"] = EnvironmentMapMinLod,
            ["falloff"] = new JsonArray(NifModelNativeValues.Float(FalloffStartAngle),
                NifModelNativeValues.Float(FalloffStopAngle), NifModelNativeValues.Float(FalloffStartOpacity),
                NifModelNativeValues.Float(FalloffStopOpacity)),
            ["baseColor"] = new JsonArray(NifModelNativeValues.Float(BaseColor.X), NifModelNativeValues.Float(BaseColor.Y),
                NifModelNativeValues.Float(BaseColor.Z), NifModelNativeValues.Float(BaseColor.W)),
            ["baseColorScale"] = NifModelNativeValues.Float(BaseColorScale),
            ["softFalloffDepth"] = NifModelNativeValues.Float(SoftFalloffDepth),
            ["greyscaleTexture"] = NifModelNativeValues.Text(GreyscaleTexture.RawBytes.Span)
        };
    }

    private static NifSizedStringValue Required(NifDecodedBlock block, NifStructValue root, string field)
    {
        return NifModelPropertyFields.OptionalSizedString(block, root, field) ?? throw new InvalidDataException(
            $"NIF block {block.Index} ({block.Type}) did not decode the field '{field}' a typed view needs.");
    }
}
