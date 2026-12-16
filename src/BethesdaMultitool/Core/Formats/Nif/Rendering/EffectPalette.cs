// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>What a surface takes from its color strip.</summary>
[Flags]
internal enum EffectPaletteUse
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The color: the green of the texture picks the column, the red of base and vertex color the row.</summary>
    Color = 1,

    /// <summary>The opacity: the alpha of the texture picks the column, every other opacity together the row.</summary>
    Opacity = 2
}

/// <summary>The Greyscale Texture of a Skyrim effect surface: fire, leaves and glows keep a gray picture and their colors here.</summary>
/// <param name="Path">The stored texture path.</param>
/// <param name="Use">SLSF1 bits 4 and 5, Greyscale_To_PaletteColor and Greyscale_To_PaletteAlpha.</param>
internal sealed record EffectPalette(string Path, EffectPaletteUse Use);
