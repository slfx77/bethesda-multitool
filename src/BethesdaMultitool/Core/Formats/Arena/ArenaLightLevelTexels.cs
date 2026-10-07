using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     Arena's translucent creatures. The ghost and wraith animations (<c>GHOST1-6.CFA</c>,
///     <c>WRAITH1-6.CFA</c>) are not drawn through a palette at all: their texels 1..13 are LIGHT
///     LEVELS that darken whatever is already on screen behind the creature, and texels 14 and 15
///     stand for the fixed palette entries 158 and 159 (the red eyes). Through <c>PAL.COL</c>
///     indices 1..15 are the reserved EGA-style interface colours, which is why a plain decode
///     shows a ghost as a blue/green/magenta collage.
///     <para>
///         The renderer rule, from OpenTESArena (MIT; <c>ArenaRenderUtils.h</c>
///         <c>PALETTE_INDEX_LIGHT_LEVEL_LOWEST = 1</c>, <c>_HIGHEST = 13</c>, <c>_SRC1/_SRC2 =
///         14/15</c>, <c>_DST1/_DST2 = 158/159</c>, and the <c>SoftwareRenderer</c> light-table
///         branch): a light-level texel t replaces the frame-buffer pixel p with
///         <c>lightTable[t - 1][p]</c>, and texel 14/15 is drawn as 158/159.
///     </para>
///     <para>
///         Which files: those whose every non-zero index lies in 1..15. Measured over GLOBAL.BSA
///         2026-10-07, that is exactly the twelve <c>GHOST*</c>/<c>WRAITH*</c> CFAs and nothing
///         else among the 340 CFAs and 79 DFAs (the moon DFAs use light-level texels too, but
///         beside ordinary colours, so they are not claimed here).
///     </para>
///     <para>
///         ⚠ APPROXIMATION, stated rather than hidden: a static image has no frame buffer behind
///         it, so the darkening is expressed as black at a per-level opacity. Row r of the
///         retail <c>NORMAL.LGT</c> keeps 1 - a(r) of the luminance of <c>PAL.COL</c> entries
///         16..255 on average, and <see cref="ShadeAlpha" /> is that a(r) in 0..255 (measured
///         0, 14, 26, 39, 51, 64, 78, 90, 104, 117, 130, 144, 156; the Bucket-B suite re-measures
///         it from the retail files). Composited over any background this darkens by the table's
///         average factor; the table's per-colour hue shifts are not reproduced.
///     </para>
/// </summary>
internal static class ArenaLightLevelTexels
{
    /// <summary>The lowest light-level texel; it selects light-table row 0.</summary>
    public const byte LowestLightLevelTexel = 1;

    /// <summary>The highest light-level texel; it selects light-table row 12.</summary>
    public const byte HighestLightLevelTexel = 13;

    /// <summary>Texel drawn as <see cref="FirstSubstitute" /> instead of as itself.</summary>
    public const byte FirstSubstitutedTexel = 14;

    /// <summary>Texel drawn as <see cref="SecondSubstitute" /> instead of as itself.</summary>
    public const byte SecondSubstitutedTexel = 15;

    /// <summary>The palette entry texel 14 is drawn as.</summary>
    public const byte FirstSubstitute = 158;

    /// <summary>The palette entry texel 15 is drawn as.</summary>
    public const byte SecondSubstitute = 159;

    /// <summary>
    ///     Opacity of black that reproduces light-table row r's average darkening, indexed by row
    ///     (texel - 1). Measured from retail <c>NORMAL.LGT</c> over <c>PAL.COL</c> entries 16..255.
    /// </summary>
    public static ReadOnlySpan<byte> ShadeAlpha => [0, 14, 26, 39, 51, 64, 78, 90, 104, 117, 130, 144, 156];

    /// <summary>
    ///     True when every non-zero index in every frame lies in 1..15 and at least one is a
    ///     light-level texel (1..13): the shape of a ghost or wraith animation.
    /// </summary>
    public static bool UsesOnlyLightLevelTexels(IReadOnlyList<IndexedBitmap> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);

        var sawLightLevel = false;
        foreach (var frame in frames)
        {
            foreach (var index in frame.Indices)
            {
                if (index == 0)
                {
                    continue;
                }

                if (index > SecondSubstitutedTexel)
                {
                    return false;
                }

                sawLightLevel |= index <= HighestLightLevelTexel;
            }
        }

        return sawLightLevel;
    }

    /// <summary>
    ///     A copy of <paramref name="palette" /> that draws light-level texels 1..13 as black at
    ///     <see cref="ShadeAlpha" /> opacity and texels 14/15 as entries 158/159. Index 0 keeps
    ///     whatever alpha the caller gave it (transparent for every Arena sprite).
    /// </summary>
    public static Palette Shade(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        var shaded = palette;
        var alpha = ShadeAlpha;
        for (var texel = LowestLightLevelTexel; texel <= HighestLightLevelTexel; texel++)
        {
            shaded = shaded.WithEntry(texel, 0, 0, 0, alpha[texel - LowestLightLevelTexel]);
        }

        var first = palette.GetEntry(FirstSubstitute);
        var second = palette.GetEntry(SecondSubstitute);
        shaded = shaded.WithEntry(FirstSubstitutedTexel, first.R, first.G, first.B, 255);
        return shaded.WithEntry(SecondSubstitutedTexel, second.R, second.G, second.B, 255);
    }
}
