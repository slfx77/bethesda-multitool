using BethesdaMultitool.Core.Formats.Dds;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>The texel alpha of a bound raster over the levels the GE samples.</summary>
internal enum OblivionPspTexelAlpha
{
    /// <summary>Every texel 255.</summary>
    Opaque,

    /// <summary>Only 0 and 255, at least one 0.</summary>
    Binary,

    /// <summary>At least one texel between 0 and 255.</summary>
    Partial
}

/// <summary>
///     The portable alpha mode of an Oblivion PSP world material: Blend, Mask or Opaque by which of the alpha sources the GE
///     multiplies can make a fragment partly transparent.
/// </summary>
/// <remarks>
///     <para>
///         <b>The GE's alpha</b> (materials verifier REPORT.md sections 3.4 and 3.5; rows 9, 21, 24, 31 and 45 CONFIRMED):
///         fragment alpha = texel alpha x vertex alpha (TFUNC modulate RGBA), the vertex alpha the material alpha (unlit:
///         always; lit: only when the world modulates, flag 0x40) times the prelit alpha (prelit worlds); the alpha test
///         GREATER 0 discards a zero and source-alpha blending draws the rest.
///     </para>
///     <para>
///         <b>Classes</b> (section 3.4): Blend when any applied source can give 0 &lt; a &lt; 255 (a partial texel over the
///         sampled levels, a material alpha 1 to 254 that applies, a prelit corner below 255 on a triangle of the material);
///         Mask when only the texel varies and it is binary; Opaque otherwise. Counting the 0x1103 and 0x1104 rasters over
///         their GE levels (not level 0 alone, the near miss) gives Blend / Mask / Opaque 65 / 77 / 900, 525 / 429 / 11,321,
///         831 / 506 / 15,201, 835 / 506 / 15,341 (twice) and 16 / 34 / 881 over the used materials of the six builds;
///         level 0 alone moves the four Hub_1 plants (Plant_01, plant_03, plant_05, plant_05_F) from Blend to Mask.
///     </para>
///     <para>
///         A material alpha of exactly 0 that applies makes every fragment fail the GREATER 0 test, which Mask reproduces
///         (no retail material has one; Assumed for that case, which the verifier's classes do not name).
///     </para>
/// </remarks>
internal static class OblivionPspWorldAlpha
{
    /// <summary>The texel alpha of the levels the GE samples.</summary>
    /// <param name="levels">The sampled levels, RGBA.</param>
    /// <returns>The class.</returns>
    public static OblivionPspTexelAlpha Classify(IEnumerable<DecodedTextureMipLevel> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var zero = false;
        foreach (var level in levels)
        {
            var pixels = level.Pixels;
            for (var alpha = 3; alpha < pixels.Length; alpha += 4)
            {
                if (pixels[alpha] is > 0 and < byte.MaxValue)
                {
                    return OblivionPspTexelAlpha.Partial;
                }

                zero |= pixels[alpha] == 0;
            }
        }

        return zero ? OblivionPspTexelAlpha.Binary : OblivionPspTexelAlpha.Opaque;
    }

    /// <summary>A material's alpha mode (see the type remarks).</summary>
    /// <param name="texel">The bound raster's texel alpha, Opaque when nothing binds.</param>
    /// <param name="materialAlpha">The material color's alpha byte.</param>
    /// <param name="materialAlphaApplies">Whether the GE multiplies it in (unlit, or lit in a modulating world).</param>
    /// <param name="prelitBelowOpaque">Whether a prelit corner of the material's triangles is below 255.</param>
    /// <returns>The mode.</returns>
    public static SceneAlphaMode Mode(OblivionPspTexelAlpha texel, byte materialAlpha, bool materialAlphaApplies,
        bool prelitBelowOpaque)
    {
        if (texel == OblivionPspTexelAlpha.Partial || prelitBelowOpaque ||
            (materialAlphaApplies && materialAlpha is > 0 and < byte.MaxValue))
        {
            return SceneAlphaMode.Blend;
        }

        return texel == OblivionPspTexelAlpha.Binary || (materialAlphaApplies && materialAlpha == 0)
            ? SceneAlphaMode.Mask
            : SceneAlphaMode.Opaque;
    }
}
