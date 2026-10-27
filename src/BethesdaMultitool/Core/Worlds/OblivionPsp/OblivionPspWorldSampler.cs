using System.Globalization;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The sampler the PSP GE draws an Oblivion PSP world texture with: the GE filter and wrap the game's immediate world
///     path derives from the BOUND RASTER's filter/addressing word, and the levels it samples.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source word</b> (materials verifier REPORT.md section 3.3, rows 10, 12, 14 and 15 CONFIRMED): the GE gets the
///         texture's word from its dictionary raster header (+0x68), never the material's texture word, which
///         <c>RwTextureStreamRead</c> applies only to a texture whose reference count is 1, and a texture found in a
///         dictionary is at 2 or more. The material word differs on 2,029 of 16,495 bound 2007-1-31 materials and samples
///         differently on 10. The raster is the one bound by name (ASCII a..z folded, as the game's 0x218DE0 compares)
///         through the zone's texture chain (<see cref="OblivionPspTextureChain" />: the game's default find, read for
///         2006-11-21 and 2007-1-11; the zone's own dictionaries, then the loose NAME.txd, Assumed, for the builds whose
///         persistent streams are not read; <see cref="OblivionPspWorldTextures" />). Placed objects sample the same way
///         (placed-objects verifier claim 15: their bound words are only 0x1102 and 0x2102, one level each).
///     </para>
///     <para>
///         <b>Mapping</b> (read; identical at the immediate path 0x001EB454, the display-list builder and the cached-state
///         flush; row 16 CONFIRMED): for the filter byte f, GE min = f - 1 below 3, else f + 1, and GE mag = linear iff f is
///         even; a U or V address nibble u clamps iff <c>((u &gt;&gt; 1) &amp; u &amp; 1) | ((u &gt;&gt; 2) &amp; 1)</c>, so
///         RenderWare's clamp (3) and border (4) clamp and wrap (1) and MIRROR (2) repeat: the GE has no mirror. GE min
///         codes: 0 nearest, 1 linear, 4 nearest in the nearest level, 5 linear in the nearest level, 6 nearest between
///         levels, 7 linear between levels. ⚠ Section 3.3's table names 0x1104 "Linear, mip linear", RenderWare's name for
///         filter 4 (MIPLINEAR); the confirmed formula gives GE min 5, linear within the nearest level (TFLT 0xC6000105,
///         row 17). A filter byte outside 1 to 6 has no GE code under this mapping and is reported, never guessed.
///     </para>
///     <para>
///         <b>Levels</b> (0x001EB50C, row 19 CONFIRMED): a raster whose format carries the mipmap bit gets a GE level count
///         from its WIDTH (512 six, 256 five, 128 four, 64 three, 32 two, any other one) and TMODE's maximum level is that
///         count less one; every other raster has one level. Only a mip min filter samples below level 0, so a texture's
///         sampled levels are its GE levels when its min code is 4 to 7 and level 0 otherwise. With one sampled level a mip
///         code samples as its in-level filter, exactly. Mip selection itself (TBIAS) is not read.
///     </para>
/// </remarks>
internal static class OblivionPspWorldSampler
{
    /// <summary>The GE TFLT command byte.</summary>
    public const uint TextureFilterCommand = 0xC6;

    /// <summary>The GE TWRAP command byte.</summary>
    public const uint TextureWrapCommand = 0xC7;

    /// <summary>The GE min filter code of a RenderWare filter byte (see the type remarks).</summary>
    /// <param name="filter">The filter byte.</param>
    /// <returns>The code; outside 0, 1 and 4 to 7 for a byte outside 1 to 6.</returns>
    public static int GeMinFilter(int filter)
    {
        return filter < 3 ? filter - 1 : filter + 1;
    }

    /// <summary>The GE mag filter code of a RenderWare filter byte: 1 (linear) iff the byte is even.</summary>
    /// <param name="filter">The filter byte.</param>
    /// <returns>0 nearest or 1 linear.</returns>
    public static int GeMagFilter(int filter)
    {
        return ~filter & 1;
    }

    /// <summary>Whether the GE clamps an address nibble (see the type remarks).</summary>
    /// <param name="mode">The U or V nibble.</param>
    /// <returns>True to clamp, false to repeat.</returns>
    public static bool GeClamps(int mode)
    {
        return (((mode >> 1) & mode & 1) | ((mode >> 2) & 1)) != 0;
    }

    /// <summary>The GE level count of a raster (see the type remarks).</summary>
    /// <param name="width">The raster's width.</param>
    /// <param name="mipmapped">Whether its format carries the mipmap bit.</param>
    /// <returns>1 to 6.</returns>
    public static int GeLevels(int width, bool mipmapped)
    {
        if (!mipmapped)
        {
            return 1;
        }

        return width switch
        {
            512 => 6,
            256 => 5,
            128 => 4,
            64 => 3,
            32 => 2,
            _ => 1
        };
    }

    /// <summary>Whether a word's min filter samples between levels (GE min code 4 to 7).</summary>
    /// <param name="word">The raster's filter/addressing word.</param>
    /// <returns>True for a mip min filter.</returns>
    public static bool UsesLevels(uint word)
    {
        return GeMinFilter((int)(word & 0xFF)) is >= 4 and <= 7;
    }

    /// <summary>The GE TFLT command word of a filter/addressing word, or null for a filter byte outside 1 to 6.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The command word.</returns>
    public static uint? TextureFilterWord(uint word)
    {
        var filter = (int)(word & 0xFF);
        var min = GeMinFilter(filter);
        return min is 0 or 1 or (>= 4 and <= 7)
            ? (TextureFilterCommand << 24) | ((uint)GeMagFilter(filter) << 8) | (uint)min
            : null;
    }

    /// <summary>The GE TWRAP command word of a filter/addressing word.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The command word.</returns>
    public static uint TextureWrapWord(uint word)
    {
        var clampU = GeClamps((int)((word >> 8) & 0xF)) ? 1u : 0u;
        var clampV = GeClamps((int)((word >> 12) & 0xF)) ? 1u : 0u;
        return (TextureWrapCommand << 24) | (clampV << 8) | clampU;
    }

    /// <summary>The sampler of a bound raster's word (see the type remarks).</summary>
    /// <param name="word">The raster's filter/addressing word.</param>
    /// <param name="sampledLevels">The levels the GE samples (1 unless a mip min filter samples the raster's chain).</param>
    /// <param name="defined">False for a filter byte outside 1 to 6, whose filters stay the viewer's default.</param>
    /// <returns>The sampler.</returns>
    public static SceneSampler Sampler(uint word, int sampledLevels, out bool defined)
    {
        var filter = (int)(word & 0xFF);
        var wrapU = GeClamps((int)((word >> 8) & 0xF)) ? SceneTextureWrap.ClampToEdge : SceneTextureWrap.Repeat;
        var wrapV = GeClamps((int)((word >> 12) & 0xF)) ? SceneTextureWrap.ClampToEdge : SceneTextureWrap.Repeat;
        var levels = sampledLevels > 1;
        SceneTextureFilter? min = GeMinFilter(filter) switch
        {
            0 => SceneTextureFilter.Nearest,
            1 => SceneTextureFilter.Linear,
            4 => levels ? SceneTextureFilter.NearestMipmapNearest : SceneTextureFilter.Nearest,
            5 => levels ? SceneTextureFilter.LinearMipmapNearest : SceneTextureFilter.Linear,
            6 => levels ? SceneTextureFilter.NearestMipmapLinear : SceneTextureFilter.Nearest,
            7 => levels ? SceneTextureFilter.LinearMipmapLinear : SceneTextureFilter.Linear,
            _ => null
        };
        defined = min is not null;
        if (min is not { } minFilter)
        {
            return new SceneSampler(wrapU, wrapV);
        }

        var mag = GeMagFilter(filter) == 1 ? SceneTextureFilter.Linear : SceneTextureFilter.Nearest;
        return new SceneSampler(wrapU, wrapV, minFilter, mag);
    }

    /// <summary>A short text of a word for diagnostics and native rows: the word and its GE commands.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The text.</returns>
    public static string Describe(uint word)
    {
        var filter = TextureFilterWord(word) is { } tflt
            ? string.Create(CultureInfo.InvariantCulture, $"TFLT 0x{tflt:X8}")
            : "no TFLT (filter byte outside 1 to 6)";
        return string.Create(CultureInfo.InvariantCulture, $"0x{word:X} ({filter}, TWRAP 0x{TextureWrapWord(word):X8})");
    }
}
