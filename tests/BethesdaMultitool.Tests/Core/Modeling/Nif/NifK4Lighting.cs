namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 83 BSLightingShaderProperty that <see cref="NifK4SkyrimFixtures" /> writes, in nif.xml
///     order (nif.xml:9052-9056 and 15519-15700): Shader Type before the Name, then Shader Flags 1 and 2, UV Offset, UV
///     Scale, the Texture Set link (the fixture's), Emissive Color, Emissive Multiple, Texture Clamp Mode, Alpha, Refraction
///     Strength, Glossiness, Specular Color, Specular Strength, Lighting Effect 1 and 2, then the shader type's own floats
///     (<see cref="TypeFields" />, which the test supplies to match the type: one for type 1, three for 5 and 6, two for 7,
///     five for 11, four for 14, seven for 16, none otherwise).
/// </summary>
internal sealed record NifK4Lighting
{
    /// <summary>Shader Type.</summary>
    public uint ShaderType { get; init; }

    /// <summary>Shader Flags 1.</summary>
    public uint Flags1 { get; init; } = NifK4SkyrimFixtures.DefaultFlags1;

    /// <summary>Shader Flags 2.</summary>
    public uint Flags2 { get; init; } = NifK4SkyrimFixtures.DefaultFlags2;

    /// <summary>UV Offset.</summary>
    public (float U, float V) UvOffset { get; init; }

    /// <summary>UV Scale.</summary>
    public (float U, float V) UvScale { get; init; } = (1f, 1f);

    /// <summary>Emissive Color.</summary>
    public (float R, float G, float B) EmissiveColor { get; init; } = (0.125f, 0.25f, 0.5f);

    /// <summary>Emissive Multiple.</summary>
    public float EmissiveMultiple { get; init; } = 1.5f;

    /// <summary>Texture Clamp Mode (3 = WRAP_S_WRAP_T).</summary>
    public uint ClampMode { get; init; } = 3;

    /// <summary>Alpha.</summary>
    public float Alpha { get; init; } = 1f;

    /// <summary>Refraction Strength.</summary>
    public float RefractionStrength { get; init; } = 0.375f;

    /// <summary>Glossiness.</summary>
    public float Glossiness { get; init; } = 40f;

    /// <summary>Specular Color.</summary>
    public (float R, float G, float B) SpecularColor { get; init; } = (0.5f, 0.25f, 1f);

    /// <summary>Specular Strength.</summary>
    public float SpecularStrength { get; init; } = 2.5f;

    /// <summary>Lighting Effect 1.</summary>
    public float LightingEffect1 { get; init; } = 0.3f;

    /// <summary>Lighting Effect 2.</summary>
    public float LightingEffect2 { get; init; } = 2f;

    /// <summary>The floats the shader type adds after Lighting Effect 2, in nif.xml order.</summary>
    public float[] TypeFields { get; init; } = [];

    /// <summary>The nine texture-set paths (slot 0 base, slot 1 tangent-space normal by default).</summary>
    public string[] Slots { get; init; } =
        [NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", "", "", "", "", ""];
}
