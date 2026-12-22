using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Recovered Creation-era water technique bits. Only the two empirically proven feature bits
///     are named: <c>+0x40</c> selects the depth LUT and <c>+0x100</c> samples a cubemap. The other
///     shipped technique bits remain intentionally uninterpreted until SetupTechnique is recovered.
/// </summary>
[Flags]
internal enum ModernWaterTechnique : uint
{
    Baseline = 0x001,
    DepthLut = 0x040,
    Cubemap = 0x100
}

/// <summary>
///     The modern-water tail of the shared water constant buffer and the stand-in telemetry name.
///     The FO4/FO76 architectural water that read the tail's first three registers was removed at
///     renderer step 0a; the tail keeps its layout and the values it always carried on the stand-in
///     path, and its last register still feeds FO76 optics.
/// </summary>
internal static class ModernWaterPipeline
{
    internal const uint MaxPointLights = 20;
    internal const uint FrameUniformByteSize = 26 * 16;

    internal static ModernWaterTechnique SelectTechnique(bool hasDepthLut, bool hasCubemap)
    {
        var technique = ModernWaterTechnique.Baseline;
        if (hasDepthLut) technique |= ModernWaterTechnique.DepthLut;
        if (hasCubemap) technique |= ModernWaterTechnique.Cubemap;
        return technique;
    }

    internal static string TelemetryName(BethesdaGame game)
    {
        var prefix = game switch
        {
            BethesdaGame.Fallout76 => "fo76",
            BethesdaGame.Fallout4 => "fo4",
            _ => "legacy"
        };
        return $"{prefix}-standin";
    }

    /// <summary>
    ///     With a neutral gloss-map sample of one, these scales preserve the authored WATR
    ///     SunPower and SunSpecularMagnitude through the recovered shader equations:
    ///     <c>exp(10*y*A+1)</c> and <c>x*B*pi</c>. They are mappings, not tuned constants.
    /// </summary>
    internal static float GlossPowerScale(float authoredSunPower)
    {
        return (MathF.Log(MathF.Max(authoredSunPower, 1e-6f)) - 1f) / 10f;
    }

    internal static float GlossAmplitudeScale(float authoredMagnitude)
    {
        return authoredMagnitude / MathF.PI;
    }
}

/// <summary>Four-register tail appended to the shared water b0 constant buffer.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ModernWaterFrameUniforms
{
    internal uint BodyIndex;
    internal uint NormalIndex;
    internal uint GlossIndex;
    internal uint DepthLutIndex;
    internal uint TechniqueId;
    internal uint CubeIndex;
    internal uint MaxPointLights;
    internal uint Reserved;
    internal Vector4 Params;
    internal Vector4 LightSilt;
}
