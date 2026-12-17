using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     What a placed Starfield decal shows. Every material that Starfield.esm places so has one layer. Its color and bumps
///     are drawn as on any other surface; its opacity comes from the red of a texture with a scale of its own.
/// </summary>
/// <param name="Color">What the material does to the color texture, or the whole color when there is none.</param>
/// <param name="OpacityTexturePath">The texture whose red is the opacity, or null.</param>
/// <param name="Opacity">How strongly the decal shows, from 0 to 1.</param>
/// <param name="Threshold">Opacities up to this are left out; 0 for none.</param>
/// <param name="SurfaceUv">Where the color and bumps are in their textures.</param>
/// <param name="OpacityUv">Where the opacity is in its texture.</param>
internal sealed record StarfieldDecalMaterial(
    StarfieldMaterialColorRenderState Color,
    string? OpacityTexturePath,
    float Opacity,
    float Threshold,
    StarfieldMaterialUvStream SurfaceUv,
    StarfieldMaterialUvStream OpacityUv)
{
    /// <summary>Makes the material, or returns null when nothing of it can be seen here.</summary>
    /// <param name="stack">The material's layers.</param>
    /// <param name="alpha">Its opacity settings.</param>
    /// <param name="opacityUv">Where the opacity is in its texture.</param>
    /// <param name="settings">Its decal settings.</param>
    internal static StarfieldDecalMaterial? Create(
        StarfieldLayerStack stack,
        StarfieldMaterialAlphaPolicy alpha,
        StarfieldMaterialUvStream opacityUv,
        StarfieldDecalSettings.Fields settings)
    {
        // Decals that only change the shine of the surface below are not drawn: the picture has no such buffer.
        if (!stack.IsResolved || stack.Layers is not [var surface, ..] || !settings.WritesColor)
        {
            return null;
        }

        var opacity = settings.Opacity ?? 1f;
        string? opacityPath = null;
        if (alpha.HasOpacity)
        {
            opacityPath = alpha.OpacitySlot.TexturePath;
            if (alpha.OpacitySlot.ReplacementRgba is { } flat)
            {
                opacity *= (flat & 0xFF) / 255f;
            }
        }

        return opacity <= 0f
            ? null
            : new StarfieldDecalMaterial(
                ColorOf(surface),
                opacityPath,
                opacity,
                alpha.HasOpacity && alpha.AlphaTestThreshold is > 0f and < 1f ? alpha.AlphaTestThreshold : 0f,
                surface.Uv,
                opacityUv);
    }

    private static StarfieldMaterialColorRenderState ColorOf(StarfieldStackLayer surface)
    {
        var tint = surface.Tint.ResolveLayerStackFallbackState(1, false);
        if (surface.Color.IsResolved || !surface.HasTextureSet)
        {
            return tint;
        }

        // The game takes black for a color texture that a texture set leaves out, and the tint goes over that.
        var weight = tint.IsConstantLerp ? tint.LinearTint.W : 0f;
        return new StarfieldMaterialColorRenderState(
            StarfieldMaterialColorRenderMode.ConstantLerp,
            new Vector4(tint.LinearTint.X * weight, tint.LinearTint.Y * weight, tint.LinearTint.Z * weight, 1f));
    }
}
