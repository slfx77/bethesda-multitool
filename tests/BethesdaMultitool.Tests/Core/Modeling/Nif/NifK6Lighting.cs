namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 130 BSLightingShaderProperty that <see cref="NifK6Fallout4Fixtures" /> writes, in
///     nif.xml order at BS 130 (nif.xml NiObjectNET 9049-9075 and BSLightingShaderProperty 15519-15700,
///     BSSPWetnessParams 14629-14638): Shader Type before the Name, the Name (a header string: the material path or
///     empty), Num Extra Data List and Controller, then (no stored 'Material': it is abstract) Shader Flags 1 and 2, UV
///     Offset, UV Scale, the Texture Set link (the fixture's), Emissive Color, Emissive Multiple, Root Material (a
///     header string), Texture Clamp Mode, Alpha, Refraction Strength, Smoothness, Specular Color, Specular Strength,
///     Subsurface Rolloff, Rimlight Power, Backlight Power (written only when Rimlight Power is float32 max, as
///     nif.xml's condition says), Grayscale to Palette Scale, Fresnel Power, the six BS 130 Wetness floats, then the
///     shader type's own fields (<see cref="TypeFloats" /> and <see cref="TypeBytes" />, which the test supplies to
///     match the type: for type 1 the Environment Map Scale float and the two SSR bools).
/// </summary>
internal sealed record NifK6Lighting
{
    /// <summary>F4SF1 31 ZBuffer_Test, 22 Own_Emit and 0 Specular: a retail lighting block's usual first
    /// word.</summary>
    public const uint DefaultFlags1 = 0x80400001;

    /// <summary>F4SF2 0 ZBuffer_Write.</summary>
    public const uint DefaultFlags2 = 0x00000001;

    /// <summary>The default diffuse path (texture set slot 0).</summary>
    public const string BasePath = @"textures\k6\base_d.dds";

    /// <summary>The default normal path (texture set slot 1).</summary>
    public const string NormalPath = @"textures\k6\base_n.dds";

    /// <summary>Shader Type.</summary>
    public uint ShaderType { get; init; }

    /// <summary>The Name (written as a header string; empty for none).</summary>
    public string Name { get; init; } = "";

    /// <summary>Shader Flags 1.</summary>
    public uint Flags1 { get; init; } = DefaultFlags1;

    /// <summary>Shader Flags 2.</summary>
    public uint Flags2 { get; init; } = DefaultFlags2;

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
    public float Alpha { get; init; } = 1f;

    /// <summary>Refraction Strength.</summary>
    public float RefractionStrength { get; init; }

    /// <summary>Smoothness.</summary>
    public float Smoothness { get; init; } = 0.5f;

    /// <summary>Specular Color.</summary>
    public (float R, float G, float B) SpecularColor { get; init; } = (0.5f, 0.25f, 1f);

    /// <summary>Specular Strength.</summary>
    public float SpecularStrength { get; init; } = 2.5f;

    /// <summary>Subsurface Rolloff.</summary>
    public float SubsurfaceRolloff { get; init; }

    /// <summary>Rimlight Power (float32 max on every retail block, which stores Backlight Power after it).</summary>
    public float RimlightPower { get; init; } = float.MaxValue;

    /// <summary>Backlight Power (written only when <see cref="RimlightPower" /> is float32 max).</summary>
    public float BacklightPower { get; init; }

    /// <summary>Grayscale to Palette Scale.</summary>
    public float GrayscaleToPaletteScale { get; init; } = 1f;

    /// <summary>Fresnel Power.</summary>
    public float FresnelPower { get; init; } = 5f;

    /// <summary>The BS 130 Wetness parameters: Spec Scale, Spec Power, Min Var, Env Map Scale, Fresnel Power,
    /// Metalness.</summary>
    public float[] Wetness { get; init; } = [-1f, -1f, -1f, -1f, -1f, -1f];

    /// <summary>The floats the shader type adds after the Wetness parameters, in nif.xml order.</summary>
    public float[] TypeFloats { get; init; } = [];

    /// <summary>The bools (one byte each) the shader type adds after its floats, in nif.xml order.</summary>
    public byte[] TypeBytes { get; init; } = [];

    /// <summary>The ten texture-set paths (slot 0 diffuse, slot 1 normal by default).</summary>
    public string[] Slots { get; init; } = [BasePath, NormalPath, "", "", "", "", "", "", "", ""];
}
