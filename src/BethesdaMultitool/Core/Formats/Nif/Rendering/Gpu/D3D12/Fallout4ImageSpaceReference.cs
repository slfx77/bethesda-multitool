using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Pure CPU reference for Fallout 4's HDR image-space stage, <c>ImageSpaceEffectHDR</c> (FO4-NIGHT, read in the
///     1.10.155 symbol exe with its PDB and confirmed in the Steam 1.11.240 exe by vtable slot 9: UpdateParams
///     0x142869A50 / 0x14220A730), and the shipped <c>Shaders011.fxp</c> HDR groups (tonemap PS group 44 at 0xBD5A9C,
///     the luminance reduction group 49 at 0xBD7A68, the adaptation groups 50 and 52). Every function keeps the shader's
///     float32 operation order, so the tests pin it bit for bit against an independent transcription.
///     <para>
///         The rules: the scene is reduced to an arithmetic box mean of luma (0.2125, 0.7154, 0.0721) with NaN and
///         Inf zeroed (C16, not a log average); the adapted luminance moves by
///         <c>k = 1 - powf(1 - 0.01 HDR[0], 30 dt)</c> a frame and keeps its previous value when the current one is
///         NaN (C4, C16), a cleared history snapping to the current mean (C7); the exposure
///         <c>X = HDR[8] / (La + 0.001)</c> is raised to HDR[5] first, then lowered to HDR[4] (C15; HDR[4] is the
///         upper bound despite its TARGET_LUMINANCE_MIN enum name, C2); Hable's curve runs at <c>x = 2c</c> with
///         E = HDR[1] (0.02 when HDR[1] &gt; 1, C4) over F(11.2); then saturation, the tint with its RGB premultiplied
///         by its amount (ImageSpaceData::SetBaseData 0x14284CB50, C9), and contrast (brightness c - La) + La.
///         The shader has no saturate and no gamma.
///     </para>
///     <para>
///         Stated approximations (docs/formats/fallout4-hdr-imagespace-20261029.md): BMT's Fallout 4 scene is
///         gamma-encoded, so the reduction and the composite decode it by 2.2 first (SA-1); the reduction's level
///         sizes, first source and samplers are BMT's ceil(/4) chain of 16 point taps (SA-2); the display encode is
///         <c>pow(1/2.2)</c> (SA-5, the target format is unread).
///     </para>
/// </summary>
internal static class Fallout4ImageSpaceReference
{
    /// <summary>The tonemap and reduction luma, as the shaders store it (not the 0.2126 Rec. 709 rounding).</summary>
    internal static readonly Vector3 Luma = new(0.2125f, 0.7154f, 0.0721f);

    /// <summary>The 16-tap reduction weight: fDownSample1024NoFiltering's payload 0x3D800000 (C16).</summary>
    internal const float ReductionWeight = 0.0625f;

    /// <summary>
    ///     UpdateParams' light-adapt factor (C4): <c>k = 1 - powf(1 - 0.01 x speed, 30 x dt)</c>, dt the frame's
    ///     seconds (fTimerValues[1]; seconds per frame is Inferred, SA-8). Inputs pass literally: speed 0 gives 0
    ///     (the history holds), and a speed above 100 gives NaN as powf would (no retail IMGS exceeds 45).
    /// </summary>
    internal static float ResolveAdaptationFactor(float eyeAdaptSpeed, float deltaSeconds)
    {
        return 1f - MathF.Pow(1f - 0.01f * eyeAdaptSpeed, 30f * deltaSeconds);
    }

    /// <summary>
    ///     One adaptation step of groups 50 and 52 (C16): <c>prev + (cur - prev) x k</c>, keeping
    ///     <paramref name="previous" /> when <paramref name="current" /> is NaN. There is no minimum step (Skyrim's
    ///     1/256 is a different engine). A cleared history is the caller's snap (C7), not this step.
    /// </summary>
    internal static float StepAdaptedLuminance(float previous, float current, float factor)
    {
        return float.IsNaN(current) ? previous : previous + (current - previous) * factor;
    }

    /// <summary>
    ///     The tonemap PS's exposure (C15): <c>X = middleGray / (adapted + 0.001)</c>, raised to the lower bound
    ///     (HDR[5], AutoExposureMin) first, then lowered to the upper bound (HDR[4], AutoExposureMax). When the upper
    ///     bound is below the lower one the result is always the upper bound; a NaN stays NaN.
    /// </summary>
    internal static float ResolveExposure(float adapted, float autoExposureMin, float autoExposureMax, float middleGray)
    {
        var exposure = middleGray / (adapted + 0.001f);
        if (exposure < autoExposureMin)
        {
            exposure = autoExposureMin;
        }

        if (autoExposureMax < exposure)
        {
            exposure = autoExposureMax;
        }

        return exposure;
    }

    /// <summary>UpdateParams' curve parameter (C4): HDR[1], replaced by 0.02 (0x142C66A40) when it exceeds 1; NaN stays.</summary>
    internal static float ResolveCurveToe(float tonemapE)
    {
        return tonemapE > 1f ? 0.02f : tonemapE;
    }

    /// <summary>
    ///     Hable's curve at <c>x = 2v</c> divided by F(11.2), with the shader's literal constants (C15):
    ///     <c>(x(0.3v + 0.05) + 0.2e) / (x(0.3v + 0.5) + 0.06) - 3.333333e</c>, times
    ///     <c>1 / ((0.2e + 19.375999) x 0.040856 - 3.333333e)</c>.
    /// </summary>
    internal static float ApplyCurve(float value, float toe)
    {
        var x = value + value;
        var numerator = x * (value * 0.3f + 0.05f) + toe * 0.2f;
        var denominator = x * (value * 0.3f + 0.5f) + 0.06f;
        var white = (toe * 0.2f + 19.375999f) * 0.040856f - toe * 3.333333f;
        return (numerator / denominator - toe * 3.333333f) * (1f / white);
    }

    /// <summary>
    ///     The tonemap PS from the scaled linear scene to its linear output, before BMT's display encode (C15, C9):
    ///     exposure, the curve per channel, then saturation, the premultiplied tint and the contrast pivoting on the
    ///     adapted luminance. Bloom (t1) is 0 (SA-3) and the alpha-4 pass-through mask is not modeled (SA-7).
    /// </summary>
    internal static Vector3 ApplyTonemapCinematic(Vector3 linearScene, float adapted, in GpuTonemapSettings settings)
    {
        var exposure = ResolveExposure(
            adapted, settings.AutoExposureMin, settings.AutoExposureMax, settings.MiddleGray);
        var toe = ResolveCurveToe(settings.TonemapE);
        var r = ApplyCurve(linearScene.X * exposure, toe);
        var g = ApplyCurve(linearScene.Y * exposure, toe);
        var b = ApplyCurve(linearScene.Z * exposure, toe);

        var luminance = Luma.X * r + Luma.Y * g + Luma.Z * b;
        var saturation = settings.Saturation;
        r = saturation * (r - luminance) + luminance;
        g = saturation * (g - luminance) + luminance;
        b = saturation * (b - luminance) + luminance;

        var amount = settings.TintAmount;
        var tintR = settings.TintR * amount;
        var tintG = settings.TintG * amount;
        var tintB = settings.TintB * amount;
        r = amount * (luminance * tintR - r) + r;
        g = amount * (luminance * tintG - g) + g;
        b = amount * (luminance * tintB - b) + b;

        var contrast = settings.Contrast;
        var brightness = settings.Brightness;
        r = contrast * (brightness * r - adapted) + adapted;
        g = contrast * (brightness * g - adapted) + adapted;
        b = contrast * (brightness * b - adapted) + adapted;
        return new Vector3(r, g, b);
    }

    /// <summary>
    ///     BMT's first reduction level over 16 gamma-encoded texels (R2; <c>mainFallout4Luminance16</c>): each tap
    ///     decoded by 2.2 (SA-1), each component zeroed unless finite (the shader's exponent mask, C16), projected to
    ///     luma and weighted 1/16. The engine's own first level reads four bilinear taps at +-1 over a linear source;
    ///     the two agree on a uniform image (SA-2).
    /// </summary>
    internal static float ReduceLuminance16(ReadOnlySpan<Vector3> gammaTexels)
    {
        if (gammaTexels.Length != 16)
        {
            throw new ArgumentException("The Fallout 4 reduction reads exactly 16 taps.", nameof(gammaTexels));
        }

        var luminance = 0f;
        foreach (var texel in gammaTexels)
        {
            var r = DecodeComponent(texel.X);
            var g = DecodeComponent(texel.Y);
            var b = DecodeComponent(texel.Z);
            luminance += (Luma.X * r + Luma.Y * g + Luma.Z * b) * ReductionWeight;
        }

        return luminance;
    }

    /// <summary>BMT's display encode of the tonemap output (SA-5): <c>pow(saturate(c), 1/2.2)</c>.</summary>
    internal static Vector3 EncodeForDisplay(Vector3 linear)
    {
        return new Vector3(
            MathF.Pow(Math.Clamp(linear.X, 0f, 1f), 1f / 2.2f),
            MathF.Pow(Math.Clamp(linear.Y, 0f, 1f), 1f / 2.2f),
            MathF.Pow(Math.Clamp(linear.Z, 0f, 1f), 1f / 2.2f));
    }

    private static float DecodeComponent(float gamma)
    {
        var linear = MathF.Pow(MathF.Max(gamma, 0f), 2.2f);
        return float.IsFinite(linear) ? linear : 0f;
    }
}
