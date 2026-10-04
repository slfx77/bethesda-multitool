using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The NIF enum and flag names the census tags carry, transcribed from nif.xml
///     (<c>src/BethesdaMultitool/Core/Formats/Nif/nif.xml</c>) exactly as the independent probe
///     (<c>tools/scripts/nif_feature_probe.py</c>, its enumeration block) spells them, so a census tag and a probe tag
///     are the same string. Two spellings are corrected from nif.xml, as the probe corrects them: bit 28 of
///     <see cref="ShaderFlags1" /> is <c>Parallax_Occlusion</c> (nif.xml <c>Parallax_Occulsion</c>) and bit 22 of
///     <see cref="ShaderFlags2" /> is <c>No_Transparency_Multisampling</c> (nif.xml <c>No_Transparecny_Multisampling</c>).
/// </summary>
internal static class NifCensusVocabulary
{
    /// <summary>nif.xml enum <c>AlphaFunction</c> (line 4353), the NiAlphaProperty blend factors in value order.</summary>
    public static readonly string[] AlphaFunction =
    [
        "ONE", "ZERO", "SRC_COLOR", "INV_SRC_COLOR", "DEST_COLOR", "INV_DEST_COLOR", "SRC_ALPHA", "INV_SRC_ALPHA",
        "DEST_ALPHA", "INV_DEST_ALPHA", "SRC_ALPHA_SATURATE"
    ];

    /// <summary>nif.xml enum <c>TestFunction</c> (line 4322), the alpha-test and z-buffer compare functions.</summary>
    public static readonly string[] TestFunction =
        ["ALWAYS", "LESS", "EQUAL", "LESS_EQUAL", "GREATER", "NOT_EQUAL", "GREATER_EQUAL", "NEVER"];

    /// <summary>nif.xml enum <c>StencilTestFunc</c> (line 4247), the stencil compare functions.</summary>
    public static readonly string[] StencilTest =
        ["NEVER", "LESS", "EQUAL", "LESS_EQUAL", "GREATER", "NOT_EQUAL", "GREATER_EQUAL", "ALWAYS"];

    /// <summary>nif.xml enum <c>StencilDrawMode</c> (line 4300).</summary>
    public static readonly string[] StencilDraw = ["CCW_OR_BOTH", "CCW", "CW", "BOTH"];

    /// <summary>nif.xml enum <c>TexClampMode</c> (line 4066).</summary>
    public static readonly string[] ClampMode = ["CLAMP_S_CLAMP_T", "CLAMP_S_WRAP_T", "WRAP_S_CLAMP_T", "WRAP_S_WRAP_T"];

    /// <summary>nif.xml enum <c>ApplyMode</c> (line 604).</summary>
    public static readonly string[] ApplyMode = ["REPLACE", "DECAL", "MODULATE", "HILIGHT", "HILIGHT2"];

    /// <summary>nif.xml enum <c>SourceVertexMode</c> (line 4142).</summary>
    public static readonly string[] SourceVertexMode = ["SRC_IGNORE", "SRC_EMISSIVE", "SRC_AMB_DIF"];

    /// <summary>nif.xml enum <c>LightingMode</c> (line 4161).</summary>
    public static readonly string[] LightingMode = ["E", "E_A_D"];

    /// <summary>nif.xml enum <c>CycleType</c> (line 4173).</summary>
    public static readonly string[] CycleType = ["LOOP", "REVERSE", "CLAMP"];

    /// <summary>nif.xml enum <c>TransformMember</c> (line 4532), NiTextureTransformController's Operation.</summary>
    public static readonly string[] TransformMember = ["TRANSLATE_U", "TRANSLATE_V", "ROTATE", "SCALE_U", "SCALE_V"];

    /// <summary>nif.xml enum <c>MaterialColor</c> (line 4685), NiMaterialColorController's Target Color.</summary>
    public static readonly string[] MaterialColor = ["AMBIENT", "DIFFUSE", "SPECULAR", "SELF_ILLUM"];

    /// <summary>nif.xml bitflags <c>BSShaderFlags</c> (line 13767), bit order, with bit 28 corrected.</summary>
    public static readonly string[] ShaderFlags1 =
    [
        "Specular", "Skinned", "LowDetail", "Vertex_Alpha", "Unknown_1", "Single_Pass", "Empty", "Environment_Mapping",
        "Alpha_Texture", "Unknown_2", "FaceGen", "Parallax_Shader_Index_15", "Unknown_3", "Non_Projective_Shadows",
        "Unknown_4", "Refraction", "Fire_Refraction", "Eye_Environment_Mapping", "Hair", "Dynamic_Alpha",
        "Localmap_Hide_Secret", "Window_Environment_Mapping", "Tree_Billboard", "Shadow_Frustum", "Multiple_Textures",
        "Remappable_Textures", "Decal_Single_Pass", "Dynamic_Decal_Single_Pass", "Parallax_Occlusion",
        "External_Emittance", "Shadow_Map", "ZBuffer_Test"
    ];

    /// <summary>nif.xml bitflags <c>BSShaderFlags2</c> (line 13873), bit order, with bit 22 corrected.</summary>
    public static readonly string[] ShaderFlags2 =
    [
        "ZBuffer_Write", "LOD_Landscape", "LOD_Building", "No_Fade", "Refraction_Tint", "Vertex_Colors", "Unknown1",
        "First_Light_is_Point_Light", "Second_Light", "Third_Light", "Vertex_Lighting", "Uniform_Scale", "Fit_Slope",
        "Billboard_and_Envmap_Light_Fade", "No_LOD_Land_Blend", "Envmap_Light_Fade", "Wireframe", "VATS_Selection",
        "Show_in_Local_Map", "Premult_Alpha", "Skip_Normal_Maps", "Alpha_Decal", "No_Transparency_Multisampling",
        "Unknown2", "Unknown3", "Unknown4", "Unknown5", "Unknown6", "Unknown7", "Unknown8", "Unknown9", "Unknown10"
    ];

    /// <summary>
    ///     The <c>clamp=</c> tag's family per shader-lighting property type (the probe's <c>SHADER_FAMILY</c>); any other
    ///     type is its own family.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ShaderFamily = new Dictionary<string, string>(
        StringComparer.Ordinal)
    {
        ["BSShaderPPLightingProperty"] = "PP",
        ["Lighting30ShaderProperty"] = "L30",
        ["BSShaderNoLightingProperty"] = "No",
        ["SkyShaderProperty"] = "Sky",
        ["TileShaderProperty"] = "Tile"
    };

    /// <summary>The shader property types that make a geometry unlit for <c>additive+lit=1</c> (the probe's <c>UNLIT_SHADERS</c>).</summary>
    public static readonly IReadOnlySet<string> UnlitShaders = new HashSet<string>(StringComparer.Ordinal)
    {
        "BSShaderNoLightingProperty", "SkyShaderProperty", "TileShaderProperty"
    };

    /// <summary>The name of a value in a table, or its decimal value when outside it (the probe's <c>name_of</c>).</summary>
    /// <param name="table">The value-ordered names.</param>
    /// <param name="value">The stored value.</param>
    /// <returns>The name, or the value as invariant decimal text.</returns>
    public static string NameOf(IReadOnlyList<string> table, long value)
    {
        ArgumentNullException.ThrowIfNull(table);
        return value >= 0 && value < table.Count
            ? table[(int)value]
            : value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     nif.xml enum <c>KeyType</c> (line 678) as the probe names it (<c>LINEAR_KEY</c> ... <c>CONST_KEY</c>); a value
    ///     outside 1 to 5 is its decimal value.
    /// </summary>
    /// <param name="value">The stored key type.</param>
    /// <returns>The name.</returns>
    public static string KeyTypeName(long value)
    {
        return value switch
        {
            1 => "LINEAR_KEY",
            2 => "QUADRATIC_KEY",
            3 => "TBC_KEY",
            4 => "XYZ_ROTATION_KEY",
            5 => "CONST_KEY",
            _ => value.ToString(CultureInfo.InvariantCulture)
        };
    }
}
