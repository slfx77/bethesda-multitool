namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 130 BSEffectShaderProperty that <see cref="NifK6Fallout4Fixtures" /> writes, in
///     nif.xml order at BS 130 (BSEffectShaderProperty 15911-16000): NiObjectNET (Name, Num Extra Data List,
///     Controller), then (no stored 'Material': it is abstract) Shader Flags 1 and 2, UV Offset, UV Scale, Source
///     Texture, Shader Misc Params (clamp mode byte, lighting influence byte, env map min LOD byte, unused byte),
///     Falloff Start and Stop Angle, Falloff Start and Stop Opacity, Base Color, Base Color Scale, Soft Falloff Depth,
///     Greyscale Texture, then the four BS 130 fields: Env Map Texture, Normal Texture, Env Mask Texture and
///     Environment Map Scale.
/// </summary>
internal sealed record NifK6Effect
{
    /// <summary>The default Source Texture.</summary>
    public const string SourcePath = @"textures\k6\fx_d.dds";

    /// <summary>The default Normal Texture.</summary>
    public const string NormalPath = @"textures\k6\fx_n.dds";

    /// <summary>The Name (written as a header string; empty for none).</summary>
    public string Name { get; init; } = "";

    /// <summary>Shader Flags 1: F4SF1 31 ZBuffer_Test and 6 Use_Falloff.</summary>
    public uint Flags1 { get; init; } = 0x80000040;

    /// <summary>Shader Flags 2: nothing set (no depth write, unlit, no vertex colors).</summary>
    public uint Flags2 { get; init; }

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
}
