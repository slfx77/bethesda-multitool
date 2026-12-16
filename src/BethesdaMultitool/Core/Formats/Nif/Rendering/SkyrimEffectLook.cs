// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>What the inline values of a Skyrim effect surface (fire, glows, leaves) mean for drawing it.</summary>
/// <param name="Tint">The factor of the color: the base color and its scale, or the scale alone when a strip gives the color.</param>
/// <param name="Opacity">The alpha of the base color, an opacity of its own.</param>
/// <param name="Falloff">The fading by the view angle, or null without SLSF1 bit 6.</param>
/// <param name="Strip">The color strip, or null.</param>
/// <param name="StripRow">The row of the strip, before the vertex color's red.</param>
internal readonly record struct SkyrimEffectLook(
    (float R, float G, float B) Tint,
    float Opacity,
    (float StartAngle, float StopAngle, float StartOpacity, float StopOpacity)? Falloff,
    EffectPalette? Strip,
    float StripRow)
{
    private const uint UseFalloff = 1u << 6;

    /// <summary>
    ///     The effect pixel shaders of Skyrim SE, 0x80043 and 0x180043: color = strip(texture.g, BaseColor.r * vertex.r) *
    ///     BaseColorScale. The green and the blue of the base color are not used then.
    /// </summary>
    /// <param name="effect">The values of a BSEffectShaderProperty.</param>
    /// <returns>The look; a surface without inline values is left plain.</returns>
    internal static SkyrimEffectLook Of(NifShaderTextureMetadata effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var falloff = ((effect.ShaderFlags ?? 0u) & UseFalloff) != 0 ? effect.EffectFalloff : null;
        if (effect.EffectBaseColor is not { } color || effect.EffectBaseColorScale is not { } scale)
        {
            return new SkyrimEffectLook((1f, 1f, 1f), 1f, falloff, null, 0.5f);
        }

        var strip = effect.EffectPalette;
        var colored = strip is not null && (strip.Use & EffectPaletteUse.Color) != 0;
        return new SkyrimEffectLook(
            colored ? (scale, scale, scale) : (color.R * scale, color.G * scale, color.B * scale),
            Math.Clamp(color.A, 0f, 8f),
            falloff,
            strip,
            colored ? Math.Max(0f, color.R) : 0.5f);
    }

    /// <summary>Gives a part of an actor, which is read without them, its effect values and its stored texture offset and scale.</summary>
    /// <param name="part">An owned part; its texture coordinates are changed in place.</param>
    internal static void Apply(RenderableSubmesh part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (part.ShaderMetadata is not { } shader)
        {
            return;
        }

        if (part.UVs is { } places && (shader.UvOffset != Vector2.Zero || shader.UvScale != Vector2.One))
        {
            for (var i = 0; i + 1 < places.Length; i += 2)
            {
                places[i] = places[i] * shader.UvScale.X + shader.UvOffset.X;
                places[i + 1] = places[i + 1] * shader.UvScale.Y + shader.UvOffset.Y;
            }
        }

        if (shader.PropertyType != "BSEffectShaderProperty")
        {
            return;
        }

        var look = Of(shader);
        part.EffectTint = look.Tint;
        part.MaterialAlpha *= look.Opacity;
        part.EffectFalloff = look.Falloff;
        if (look.Strip is { } strip)
        {
            part.GradientMapTexturePath = strip.Path;
            part.GradientMapUse = strip.Use;
            part.GradientMapV = look.StripRow;
        }
    }
}
