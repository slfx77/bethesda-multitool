namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 155 BSLightingShaderProperty that <see cref="NifK7Fallout76Fixtures" /> writes, in
///     nif.xml order at BS 155: NiObjectNET (no Shader Type before the Name: nif.xml stores it at BS 83 to 139 only; the
///     Name, a header string, then Num Extra Data List and Controller), then, only when the Name holds no string
///     (<c>cond="!$Name"</c>), BSLightingShaderPropertyDataGTEFO76: Shader Type, Num SF1, Num SF2, the SF1 and SF2
///     lists, UV Offset, UV Scale, the Texture Set link, Emissive Color, Emissive Multiple, Root Material (a header
///     string), Texture Clamp Mode, Alpha, Refraction Strength, Smoothness, Specular Color, Specular Strength, Grayscale
///     to Palette Scale, Fresnel Power, the seven BS 155 Wetness floats (Spec Scale, Spec Power, Min Var, Fresnel Power,
///     Metalness, Unknown 1, Unknown 2), the four Luminance floats, Do Translucency (a byte), Has Texture Arrays (a
///     byte), then the shader type's own fields (<see cref="TypeFloats" />: for type 4 the Skin Tint Color's four
///     floats, for type 5 the Hair Tint Color's three).
/// </summary>
internal sealed record NifK7Lighting
{
    /// <summary>The default diffuse path (texture set slot 0).</summary>
    public const string BasePath = @"textures\k7\base_d.dds";

    /// <summary>The default normal path (texture set slot 1).</summary>
    public const string NormalPath = @"textures\k7\base_n.dds";

    /// <summary>
    ///     The Name: a material path (the block then stores no data), the empty string (data stored, the string written),
    ///     or null (data stored, the Name index -1).
    /// </summary>
    public string? Name { get; init; }

    /// <summary>Shader Type (BSShaderType155).</summary>
    public uint ShaderType { get; init; }

    /// <summary>SF1: ZBUFFER_TEST and CAST_SHADOWS by default.</summary>
    public uint[] Flags1 { get; init; } = [1740048692u, 1563274220u];

    /// <summary>SF2: ZBUFFER_WRITE by default.</summary>
    public uint[] Flags2 { get; init; } = [3166356979u];

    /// <summary>UV Offset.</summary>
    public (float U, float V) UvOffset { get; init; }

    /// <summary>UV Scale.</summary>
    public (float U, float V) UvScale { get; init; } = (1f, 1f);

    /// <summary>Emissive Color.</summary>
    public (float R, float G, float B) EmissiveColor { get; init; } = (0.125f, 0.25f, 0.5f);

    /// <summary>Emissive Multiple.</summary>
    public float EmissiveMultiple { get; init; } = 1.5f;

    /// <summary>The Root Material (a header string; empty for none).</summary>
    public string RootMaterial { get; init; } = "";

    /// <summary>Texture Clamp Mode (3 = WRAP_S_WRAP_T).</summary>
    public uint ClampMode { get; init; } = 3;

    /// <summary>Alpha.</summary>
    public float Alpha { get; init; } = 0.75f;

    /// <summary>Refraction Strength.</summary>
    public float RefractionStrength { get; init; }

    /// <summary>Smoothness.</summary>
    public float Smoothness { get; init; } = 0.5f;

    /// <summary>Specular Color.</summary>
    public (float R, float G, float B) SpecularColor { get; init; } = (0.5f, 0.25f, 1f);

    /// <summary>Specular Strength.</summary>
    public float SpecularStrength { get; init; } = 2.5f;

    /// <summary>Grayscale to Palette Scale.</summary>
    public float GrayscaleToPaletteScale { get; init; } = 1f;

    /// <summary>Fresnel Power.</summary>
    public float FresnelPower { get; init; } = 5f;

    /// <summary>The seven BS 155 Wetness floats.</summary>
    public float[] Wetness { get; init; } = [-1f, -1f, -1f, -1f, -1f, -1f, -1f];

    /// <summary>The four Luminance floats (Lum Emittance, Exposure Offset, Final Exposure Min and Max).</summary>
    public float[] Luminance { get; init; } = [100f, 13.5f, 2f, 3f];

    /// <summary>The floats the shader type adds after Has Texture Arrays, in nif.xml order.</summary>
    public float[] TypeFloats { get; init; } = [];

    /// <summary>
    ///     The texture-set paths: fifteen, as every retail BS 155 texture set a lighting shader's data links stores (slot
    ///     0 diffuse and slot 1 normal by default).
    /// </summary>
    public string[] Slots { get; init; } = [BasePath, NormalPath, "", "", "", "", "", "", "", "", "", "", "", "", ""];
}
