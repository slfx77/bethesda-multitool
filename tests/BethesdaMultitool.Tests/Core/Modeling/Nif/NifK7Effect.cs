namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 155 BSEffectShaderProperty that <see cref="NifK7Fallout76Fixtures" /> writes, in
///     nif.xml order at BS 155: NiObjectNET (Name, Num Extra Data List, Controller), then, only when the Name holds no
///     string, BSEffectShaderPropertyDataGTEFO76: Num SF1, Num SF2, the SF1 and SF2 lists, UV Offset, UV Scale, Source
///     Texture, Shader Misc Params, Falloff Start and Stop Angle, Falloff Start and Stop Opacity, Refraction Power (BS
///     155 only), Base Color, Base Color Scale, Soft Falloff Depth, Greyscale Texture, Env Map Texture, Normal Texture,
///     Env Mask Texture, Environment Map Scale, Reflectance Texture, Lighting Texture, Emittance Color, Emit Gradient
///     Texture and the four Luminance floats.
/// </summary>
internal sealed record NifK7Effect
{
    /// <summary>The default Source Texture.</summary>
    public const string SourcePath = @"textures\k7\fx_d.dds";

    /// <summary>The default Normal Texture.</summary>
    public const string NormalPath = @"textures\k7\fx_n.dds";

    /// <summary>The Name: a material path (no data stored), the empty string, or null (index -1).</summary>
    public string? Name { get; init; }

    /// <summary>SF1: ZBUFFER_TEST and FALLOFF.</summary>
    public uint[] Flags1 { get; init; } = [1740048692u, 3980660124u];

    /// <summary>SF2: none (no depth write, unlit, no vertex colors).</summary>
    public uint[] Flags2 { get; init; } = [];

    /// <summary>UV Offset.</summary>
    public (float U, float V) UvOffset { get; init; }

    /// <summary>UV Scale.</summary>
    public (float U, float V) UvScale { get; init; } = (1f, 1f);

    /// <summary>Source Texture.</summary>
    public string SourceTexture { get; init; } = SourcePath;

    /// <summary>Shader Misc Params: clamp mode 3 (WRAP_S_WRAP_T), lighting influence 255.</summary>
    public uint MiscParams { get; init; } = 0x0000FF03;

    /// <summary>Falloff Start Angle, Stop Angle, Start Opacity, Stop Opacity.</summary>
    public float[] Falloff { get; init; } = [0.875f, 0.25f, 1f, 0f];

    /// <summary>Refraction Power.</summary>
    public float RefractionPower { get; init; }

    /// <summary>Base Color (RGBA).</summary>
    public float[] BaseColor { get; init; } = [1f, 0.5f, 0.25f, 0.75f];

    /// <summary>Base Color Scale.</summary>
    public float BaseColorScale { get; init; } = 2f;

    /// <summary>Soft Falloff Depth.</summary>
    public float SoftFalloffDepth { get; init; } = 100f;

    /// <summary>Greyscale Texture.</summary>
    public string GreyscaleTexture { get; init; } = "";

    /// <summary>Env Map Texture.</summary>
    public string EnvMapTexture { get; init; } = "";

    /// <summary>Normal Texture.</summary>
    public string NormalTexture { get; init; } = NormalPath;

    /// <summary>Env Mask Texture.</summary>
    public string EnvMaskTexture { get; init; } = "";

    /// <summary>Environment Map Scale.</summary>
    public float EnvironmentMapScale { get; init; } = 1f;

    /// <summary>Reflectance Texture.</summary>
    public string ReflectanceTexture { get; init; } = "";

    /// <summary>Lighting Texture.</summary>
    public string LightingTexture { get; init; } = "";

    /// <summary>Emittance Color.</summary>
    public (float R, float G, float B) EmittanceColor { get; init; }

    /// <summary>Emit Gradient Texture.</summary>
    public string EmitGradientTexture { get; init; } = "";

    /// <summary>The four Luminance floats.</summary>
    public float[] Luminance { get; init; } = [100f, 13.5f, 2f, 3f];
}
