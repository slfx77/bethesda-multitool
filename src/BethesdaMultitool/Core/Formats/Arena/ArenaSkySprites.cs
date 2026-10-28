using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     Arena's sky objects: <c>SUN.IMG</c>, <c>MOON01.DFA</c>, <c>MOON02.DFA</c> and
///     <c>STAR1-8.IMG</c>. ACD.EXE v1.07 names them (DGROUP:D869 sun.img, D871 moon01.dfa, D87C
///     moon02.dfa, D890 star1.img with its digit patched '1'..'8' at 0000:E681..E6A2), loads them
///     in exteriors (0000:E5C9) and draws them from the sky pass 0000:E41A, which returns at once
///     unless the weather byte [BB09] is 0 (clear): the sun by day (0000:E4D2), moon 1 when its
///     top-left x is not negative (0000:E4A4 / E4BD; a frame chosen by the date), moon 2 never from
///     its own frame (0000:E6CB decodes it to 0xCCAE, the pointer's address, while the blit reads the
///     buffer the pointer names; all three builds; docs/formats/arena-acd-exe-exterior-sky-20261026.md),
///     the stars only over a dark sky (the hooks 2294:03A1 and 2294:03D7). Each is a plain blit (0000:5A6A /
///     5A66, index 0 transparent) with no light row and no night remap
///     (<c>TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt</c> section 3.3, binding;
///     it refutes the investigator's "never named").
///     <para>
///         The moons put 62% (MOON01, 17,305 of 27,873 pixels) and 70% (MOON02, 18,594 of 26,663)
///         of their pixels on index 4. Outdoors, palette entries 1..8 are not PAL.COL's: the
///         exterior schedule rewrites them from DAYTIME.COL (clear) or DREARY.COL (2294:0341), entry
///         k from file entry k - 1 at the window 3 * ((CCFE - 0x100) &gt;&gt; 1) between 0x100 and
///         0x300 and at window 0, the night, otherwise. So a moon's dark side shows the sky; through
///         PAL.COL it draws red (170, 0, 0).
///     </para>
///     <para>
///         <see cref="WithNightSky" /> shows the default, night: DAYTIME.COL window 0, file entry
///         3, which the DAC holds as the 6-bit (0, 0, 8). BMT draws every Arena .COL at its stored
///         8-bit values (<see cref="Palette.LoadArenaCol" />), which for that entry are (0, 0, 34)
///         (PAL.COL's 0x70 likewise draws (15, 15, 27) for the DAC's (3, 3, 6)); the verifier,
///         promoting the DAC value, quotes (0, 0, 32). The color is a constant that the Bucket-B
///         suite pins against the retail file; nothing reads DAYTIME.COL at decode time. File
///         entries 0..8 are all that one blue, so the night window holds no other color. The moons
///         are drawn in clear weather only, so DREARY.COL never applies to them. The sun (indices
///         14, 15, 96 and 97) uses fixed entries; STAR7.IMG's one pixel on 0x71, the window color
///         the schedule also rewrites, is not adjusted.
///     </para>
/// </summary>
internal static class ArenaSkySprites
{
    /// <summary>The sky palette entry a moon's dark side is drawn with.</summary>
    public const byte MoonSkyEntry = 4;

    /// <summary>Red of DAYTIME.COL's night-window color for <see cref="MoonSkyEntry" /> (file entry 3), as stored.</summary>
    public const byte NightSkyRed = 0;

    /// <summary>Green of the night-window color, as stored.</summary>
    public const byte NightSkyGreen = 0;

    /// <summary>Blue of the night-window color, as stored (8 in the 6-bit DAC).</summary>
    public const byte NightSkyBlue = 34;

    /// <summary>True for <c>MOON01.DFA</c> and <c>MOON02.DFA</c>, with any path prefix, in any case.</summary>
    public static bool IsMoon(string logicalName)
    {
        ArgumentNullException.ThrowIfNull(logicalName);

        var name = Path.GetFileName(logicalName.Replace('\\', '/'));
        return name.Equals("MOON01.DFA", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("MOON02.DFA", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     A copy of <paramref name="palette" /> whose <see cref="MoonSkyEntry" /> is the night sky,
    ///     opaque. Every other entry, index 0's transparency included, is untouched.
    /// </summary>
    public static Palette WithNightSky(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        return palette.WithEntry(MoonSkyEntry, NightSkyRed, NightSkyGreen, NightSkyBlue, 255);
    }
}
