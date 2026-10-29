using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Which fog-by-blend-class rule a draw takes. Rides bits 2-3 of the per-draw fog code
///     (<see cref="ClassicFogRule" />).
/// </summary>
internal enum ClassicFogFamily : byte
{
    /// <summary>BMT's own rule for every game this rule was not read for: the code is the blend equation alone.</summary>
    Generic = 0,

    /// <summary>
    ///     A Fallout 3 / New Vegas shape whose shader property is <c>BSShaderNoLightingProperty</c>: BSShaderNoLighting's
    ///     destination-blend toggles (B1), with the 1.5 multiplicative scale.
    /// </summary>
    FalloutNoLighting = 1,

    /// <summary>
    ///     Every other Fallout 3 / New Vegas draw: the Lighting30 SM3000-023 form with the <c>_Opt</c> blend-enable gate
    ///     (B2; stated approximation SA-F1).
    /// </summary>
    FalloutStandard = 2
}

/// <summary>
///     The fog term by blend class, as the reference pixel shader's <c>ApplyFog</c> decodes it from the per-draw code
///     carried in <c>vEnvMap.w</c> (an exact small integer in a float, as <c>TextureState.z</c> already is). Bits 0-1 are
///     <see cref="NifD3D12BlendOperation" /> (unchanged meaning: the blend equation, which also keys the
///     multiplicative output clamp and the soft-particle neutral), bits 2-3 the <see cref="ClassicFogFamily" />, bit 4
///     the engine's Toggles.x / c3.z (destination ONE) and bit 5 its Toggles.y / c3.w (destination SRC_COLOR). The
///     largest code is 2 + 8 + 32 = 42.
///     <para>
///         Read for Fallout 3 and New Vegas (FNV-SKYFX, docs/formats/fnv-moon-and-fog-by-blend-class-20261028.md):
///         BSShaderNoLighting::SetupGeometryConstants_FogToggles (X360 2010-8-22 MemDebug 0x82ABDE08, PC 1.4
///         0xBC9C0B, Fallout3_PC.exe 0xBE927C) zeroes Toggles, then sets x when the NiAlphaProperty destination nibble
///         is ONE (0) and y when it is SRC_COLOR (2), with NO blend-enable test; its fogged pixel shaders give
///         c(1 - f) under x, lerp(c, 1, saturate(1.5 f)) under y and lerp(c, F, f) otherwise (B1, emulated in 48
///         shader packages). Lighting30Shader's MaterialAlpha setter (X360 0x82AB0930, PC 0xBBEC60, FO3 0xBDB1DB) writes
///         the same toggles to c3.z / c3.w; its <c>_Opt</c> twin (X360 0x82AB1974) writes them only under blend-enable
///         bit 0; the SM3000-023 pixel group gives c(1 - f), lerp(c, 1, f) and lerp(c, F, f), with no 1.5 (B2). On the
///         additive path the arithmetic is lerp(c, 0, f) = c(1 - f), computed <c>mad f, -c, c</c>: fog is not disabled
///         there (B4).
///     </para>
///     <para>
///         Stated approximations. SA-F0: the family key, "a BSShaderNoLightingProperty shape is drawn by
///         BSShaderNoLighting", is Inferred (which shader a property binds is the open B5); shapes without shader metadata
///         (particle clouds) take <see cref="ClassicFogFamily.FalloutStandard" />. SA-F1: every other Fallout 3 / New Vegas
///         draw takes the Lighting30 form with the <c>_Opt</c> gate, where the engine may instead draw it with
///         ShadowLightShader, whose 107 fogged pixel shaders a package lerp toward their fog input for every class (B3),
///         or with Lighting30's non-opt setter, which has no blend-enable test in the designer's reading of the
///         investigator's listing (confirmed by the design review's read, not by the verifier). SA-F2: SM3037 / SM3042 /
///         SM3043 lerp for every class; shapes they draw get the toggles anyway. SA-F5: the multiplicative equation's clamp before fog is BMT's output-range rule, kept.
///         <see cref="ClassicFogFamily.Generic" /> is BMT's own rule for the other games (nothing here reads their
///         engines): additive c(1 - f), multiplicative lerp(c, 1, f), otherwise lerp(c, F, f).
///     </para>
/// </summary>
internal static class ClassicFogRule
{
    /// <summary>Bits 0-1: the <see cref="NifD3D12BlendOperation" /> blend equation.</summary>
    internal const uint EquationMask = 3u;

    /// <summary>The <see cref="ClassicFogFamily" /> starts at bit 2.</summary>
    internal const int FamilyShift = 2;

    /// <summary>The <see cref="ClassicFogFamily" /> occupies bits 2-3.</summary>
    internal const uint FamilyMask = 3u;

    /// <summary>Bit 4: Toggles.x / c3.z, destination ONE (B1, B2): the color fades toward black, c(1 - f).</summary>
    internal const uint ToggleOne = 16u;

    /// <summary>Bit 5: Toggles.y / c3.w, destination SRC_COLOR (B1, B2): the color fades toward white.</summary>
    internal const uint ToggleSourceColor = 32u;

    /// <summary>BSShaderNoLighting's multiplicative fog scale: lerp(c, 1, saturate(1.5 f)) (B1).</summary>
    internal const float NoLightingMultiplicativeScale = 1.5f;

    /// <summary>The FO3/FNV shader property block type the NoLighting family is keyed on (SA-F0).</summary>
    internal const string NoLightingPropertyType = "BSShaderNoLightingProperty";

    /// <summary>NiAlphaProperty destination nibble ONE.</summary>
    private const byte DestinationOne = 0;

    /// <summary>NiAlphaProperty destination nibble SRC_COLOR.</summary>
    private const byte DestinationSourceColor = 2;

    /// <summary>
    ///     True when the shape's shader property is <c>BSShaderNoLightingProperty</c>. Deliberately not derived from
    ///     IsEmissive, which an animated emissive controller and TES4 lighting mode 0 also set.
    /// </summary>
    /// <param name="metadata">The shape's shader metadata, or null when it has none.</param>
    /// <returns>Whether the NoLighting family applies to the shape (in Fallout 3 and New Vegas).</returns>
    internal static bool IsNoLightingShaderProperty(NifShaderTextureMetadata? metadata)
    {
        return string.Equals(metadata?.PropertyType, NoLightingPropertyType, StringComparison.Ordinal);
    }

    /// <summary>Selects the fog family: the read rule only for Fallout 3 and New Vegas.</summary>
    /// <param name="game">The scene's game.</param>
    /// <param name="isNoLightingShader">Whether the shape's shader property is BSShaderNoLightingProperty.</param>
    /// <returns>The family the per-draw code carries.</returns>
    internal static ClassicFogFamily ResolveFamily(BethesdaGame game, bool isNoLightingShader)
    {
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return ClassicFogFamily.Generic;
        }

        return isNoLightingShader ? ClassicFogFamily.FalloutNoLighting : ClassicFogFamily.FalloutStandard;
    }

    /// <summary>
    ///     Encodes the per-draw fog code. A <see cref="ClassicFogFamily.Generic" /> draw carries the blend equation alone,
    ///     the exact value the world renderer carried before this rule, so every other game keeps its result bit for bit.
    ///     A <see cref="ClassicFogFamily.FalloutNoLighting" /> draw takes its toggles from the destination nibble whether
    ///     or not blending is enabled (B1); a <see cref="ClassicFogFamily.FalloutStandard" /> draw only under blend enable
    ///     (B2's <c>_Opt</c> form, SA-F1).
    /// </summary>
    /// <param name="equation">The blend equation (<see cref="NifD3D12BlendMapper.ClassifyOperation" />).</param>
    /// <param name="family">The draw's fog family.</param>
    /// <param name="alphaBlend">Whether the shape's NiAlphaProperty enables blending.</param>
    /// <param name="destinationMode">The shape's NiAlphaProperty destination nibble (7 without a property).</param>
    /// <returns>The code, an exact integer from 0 to 42.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The equation or the family is not a defined value.</exception>
    internal static float EncodeShaderCode(
        NifD3D12BlendOperation equation,
        ClassicFogFamily family,
        bool alphaBlend,
        byte destinationMode)
    {
        if (!Enum.IsDefined(equation))
        {
            throw new ArgumentOutOfRangeException(nameof(equation), equation, "Undefined blend equation.");
        }

        if (!Enum.IsDefined(family))
        {
            throw new ArgumentOutOfRangeException(nameof(family), family, "Undefined fog family.");
        }

        var code = (uint)equation;
        if (family == ClassicFogFamily.Generic)
        {
            return code;
        }

        code |= (uint)family << FamilyShift;
        if (family == ClassicFogFamily.FalloutNoLighting || alphaBlend)
        {
            var destination = (byte)(destinationMode & 0x0F);
            if (destination == DestinationOne)
            {
                code |= ToggleOne;
            }
            else if (destination == DestinationSourceColor)
            {
                code |= ToggleSourceColor;
            }
        }

        return code;
    }

    /// <summary>
    ///     The CPU statement of the rule <c>ApplyFog</c> implements, decoded exactly as the shader decodes it (the role
    ///     SkyBlendWeights plays for the sky shader). The color is clamped to [0, 1] first when the equation is
    ///     multiplicative (BMT's output-range clamp, SA-F5), then the family branch applies. Fog enable is the caller's:
    ///     an amount of 0 returns the (clamped) color.
    /// </summary>
    /// <param name="color">The shaded color before fog.</param>
    /// <param name="fogColor">The fog color at this amount.</param>
    /// <param name="amount">The fog amount f.</param>
    /// <param name="shaderCode">The per-draw code from <see cref="EncodeShaderCode" />.</param>
    /// <returns>The fogged color.</returns>
    internal static Vector3 Composite(Vector3 color, Vector3 fogColor, float amount, float shaderCode)
    {
        var code = (uint)MathF.Round(shaderCode);
        var equation = code & EquationMask;
        if (equation == (uint)NifD3D12BlendOperation.Multiplicative)
        {
            color = Vector3.Clamp(color, Vector3.Zero, Vector3.One);
        }

        var family = (code >> FamilyShift) & FamilyMask;
        if (family == (uint)ClassicFogFamily.Generic)
        {
            return equation switch
            {
                (uint)NifD3D12BlendOperation.Additive => color * (1f - amount),
                (uint)NifD3D12BlendOperation.Multiplicative => Vector3.Lerp(color, Vector3.One, amount),
                _ => Vector3.Lerp(color, fogColor, amount)
            };
        }

        if ((code & ToggleOne) != 0)
        {
            return color * (1f - amount);
        }

        if ((code & ToggleSourceColor) != 0)
        {
            var weight = family == (uint)ClassicFogFamily.FalloutNoLighting
                ? Math.Clamp(NoLightingMultiplicativeScale * amount, 0f, 1f)
                : amount;
            return Vector3.Lerp(color, Vector3.One, weight);
        }

        return Vector3.Lerp(color, fogColor, amount);
    }
}
