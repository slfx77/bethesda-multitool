namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The stored fields of one BS 83 BSEffectShaderProperty that <see cref="NifK4SkyrimFixtures" /> writes, in nif.xml
///     order (nif.xml:15911-16001): Shader Flags 1 and 2, UV Offset, UV Scale, Source Texture, Shader Misc Params (clamp
///     byte 0, lighting influence byte 1, env map min LOD byte 2), the four falloff floats, Base Color, Base Color Scale,
///     Soft Falloff Depth and Greyscale Texture.
/// </summary>
internal sealed record NifK4Effect
{
    /// <summary>The effect's own source path.</summary>
    public const string SourcePath = @"textures\k4\effect.dds";

    /// <summary>Shader Flags 1 (ZBuffer_Test and Use_Falloff by default).</summary>
    public uint Flags1 { get; init; } = 0x8000_0040;

    /// <summary>Shader Flags 2 (none by default).</summary>
    public uint Flags2 { get; init; }

    /// <summary>UV Offset.</summary>
    public (float U, float V) UvOffset { get; init; }

    /// <summary>UV Scale.</summary>
    public (float U, float V) UvScale { get; init; } = (1f, 1f);

    /// <summary>Source Texture.</summary>
    public string SourceTexture { get; init; } = SourcePath;

    /// <summary>Shader Misc Params: clamp 3 (WRAP_S_WRAP_T), lighting influence 255, env map min LOD 0.</summary>
    public uint MiscParams { get; init; } = 0x0000_FF03;

    /// <summary>Falloff Start Angle, Stop Angle, Start Opacity and Stop Opacity.</summary>
    public float[] Falloff { get; init; } = [0.875f, 0.25f, 1f, 0f];

    /// <summary>Base Color (RGBA).</summary>
    public float[] BaseColor { get; init; } = [0.5f, 0.25f, 1f, 0.75f];

    /// <summary>Base Color Scale.</summary>
    public float BaseColorScale { get; init; } = 2f;

    /// <summary>Soft Falloff Depth.</summary>
    public float SoftFalloffDepth { get; init; } = 100f;

    /// <summary>Greyscale Texture.</summary>
    public string GreyscaleTexture { get; init; } = "";
}
