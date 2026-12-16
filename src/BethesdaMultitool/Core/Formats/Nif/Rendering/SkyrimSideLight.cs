namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     The sunlight that a Skyrim surface takes where the sun does not face it (BSLightingShader): soft light reaches past
///     the edge of the light, rim light marks the outline with the sun behind it, back light comes through the surface. All
///     join the other light before the surface's color takes it, and the sun's shadow covers none of them.
/// </summary>
/// <param name="Rolloff">How far the soft light reaches (Lighting Effect 1), or 0 for none.</param>
/// <param name="RimPower">The exponent of the rim light (Lighting Effect 2), or null for none.</param>
/// <param name="MaskTexturePath">The color of soft and rim light: the texture in slot 2.</param>
/// <param name="BackTexturePath">The color of the back light: the texture in slot 7, or null for none.</param>
internal sealed record SkyrimSideLight(float Rolloff, float? RimPower, string? MaskTexturePath, string? BackTexturePath)
{
    private const int StepsPerUnit = 100;
    private const int MaximumSteps = 4000;

    /// <summary>
    ///     The TextureState.w of the reference shader: -16 - rolloff - 4096 * (rim power + 1), both in hundredths and the
    ///     second 0 without a rim light.
    /// </summary>
    public float Lane => -16f - Steps(Rolloff) - (RimPower is { } power ? 4096f * (Steps(power) + 1f) : 0f);

    private static float Steps(float value) => Math.Clamp(MathF.Round(value * StepsPerUnit), 0f, MaximumSteps);
}
