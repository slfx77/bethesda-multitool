using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's two spectral creatures, the Ghost (<c>TEXTURE.273</c>, creature 18, <c>ENEMY018.CFG</c>) and the
///     Wraith (<c>TEXTURE.278</c>, creature 23, <c>ENEMY023.CFG</c>). Their frames hold no colors.
///     <para>
///         Measured 2026-11-30 over the Steam ARENA2 (every record and frame of the 42 creature and 22 class-enemy sets;
///         <c>TestOutput/foundation-actors-20261130/portrait-defects/scripts/df_census.py</c>): every non-zero texel of
///         the Ghost (106,850 of 106,850 over 45 frames) and of the Wraith (53,453 of 53,453 over 45 frames) lies in
///         1..17, and none of the other 62 sets uses an index in 1..31 at all. Those entries are not colors in the game
///         either: PAL.PAL holds magenta (255, 0, 255) in each of 1..31, DARKEN.LGT maps 0..16 to themselves in every
///         row, and in exteriors FALL.EXE loads the sky's colors into DAC 1..31 (docs/formats/reference/daggerfall.md,
///         the exterior sky read). Through ART_PAL.COL they are a yellow ramp, which is why a plain decode drew the
///         Ghost bright yellow.
///     </para>
///     <para>
///         The retail FALL.EXE path is unread. The classic game is described as drawing them "as a very
///         dark semi-transparent solid with red eyes" (the Daggerfall Unity 0.10.24 release notes), and Daggerfall
///         Unity's import treats texel 14 as the eyes (2 pixels in frame 0 of each creature). <see cref="Shade" /> is a
///         stated approximation for a picture with nothing behind it, as Arena's no-backdrop shade is
///         (<c>ArenaLightLevelTexels.Shade</c>): texel t is taken as SHADE.000 row t applied to the pixel behind
///         (FALL.EXE's image names <c>$shade.000</c>; row r of its 64 is light level r, so the low rows darken almost to
///         black, and a higher texel shows more of the background, the order Daggerfall Unity gives the bones over the
///         shroud), drawn as black at that row's average darkening. It does not draw the red eyes.
///     </para>
/// </summary>
internal static class DaggerfallSpectralTexels
{
    /// <summary>The shade table the approximation reads: 64 rows of 256 palette indices.</summary>
    public const string ShadeFileName = "SHADE.000";

    /// <summary>Rows in <see cref="ShadeFileName" />.</summary>
    public const int ShadeRowCount = 64;

    /// <summary>Entries in one shade row.</summary>
    public const int ShadeRowLength = Palette.EntryCount;

    /// <summary>The exact byte length of <see cref="ShadeFileName" />.</summary>
    public const int ShadeFileLength = ShadeRowCount * ShadeRowLength;

    /// <summary>The highest palette entry that is not a color in the game (PAL.PAL's magenta run ends here).</summary>
    public const byte HighestReservedEntry = 31;

    /// <summary>The Ghost's texture set.</summary>
    public const int GhostArchive = 273;

    /// <summary>The Wraith's texture set.</summary>
    public const int WraithArchive = 278;

    /// <summary>What a drawn spectral picture says about itself (a caveat in its status line).</summary>
    public const string Caveat =
        "texels 1-31 are not colors: drawn as a translucent shade approximating SHADE.000 rows 1-31 " +
        "(the retail FALL.EXE spectral draw is unread; this approximation omits the red eyes)";

    /// <summary>Stored PAL.RAW brown used as the destination for standalone October/November 1995 demo portraits.</summary>
    internal const byte DemoBackgroundIndex = 189;

    /// <summary>Explains the demo preview choices and the effect inputs the original scene supplies.</summary>
    internal const string DemoCaveat =
        "1995 demo spectral preview on PAL.RAW brown, background index 189: SHADE.000 rows 50 to 26 shade the " +
        "background for texels 1-13; texels 14-15 use palette index 245. Texel 0 is transparent. Undefined texels " +
        "(including 17) are shown transparent. The game uses the pixel behind the actor, current shade table and DAC.";

    /// <summary>
    ///     The two 1995 demos use a table indexed by (source, destination). Map its initialized source rows against
    ///     the named preview background. The actual framebuffer and current six-bit DAC can change during play.
    /// </summary>
    /// <param name="palette">The installed PAL.RAW widened to RGB8.</param>
    /// <param name="shadeTable">The demo's complete startup SHADE.000.</param>
    /// <returns>Transparent RGBA for source 0 (identity) and for undefined rows (16 and above).</returns>
    internal static Palette ShadeDemo(Palette palette, ReadOnlySpan<byte> shadeTable)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ValidateLength(shadeTable);
        Span<byte> entries = stackalloc byte[Palette.EntryCount * 4];
        entries.Clear();
        for (var source = 1; source <= 15; source++)
        {
            var output = source <= 13 ? shadeTable[(52 - 2 * source) * ShadeRowLength + DemoBackgroundIndex] : 245;
            var rgba = entries.Slice(source * 4, 4);
            palette.Rgba.Slice(output * 4, 3).CopyTo(rgba);
            rgba[3] = 255;
        }

        return Palette.FromRgba(entries);
    }

    /// <summary>Selects the compositor for the identified edition and returns its display note.</summary>
    internal static Palette Preview(Palette palette, ReadOnlySpan<byte> shadeTable, bool demo, out string note)
    {
        note = demo ? DemoCaveat : Caveat;
        return demo ? ShadeDemo(palette, shadeTable) : Shade(palette, shadeTable);
    }

    /// <summary>Whether the set is one of the two spectral creatures (the census in the type remarks).</summary>
    /// <param name="archive">The TEXTURE.nnn number.</param>
    /// <returns>True for <see cref="GhostArchive" /> and <see cref="WraithArchive" />.</returns>
    public static bool IsSpectralArchive(int archive) => archive is GhostArchive or WraithArchive;

    /// <summary>
    ///     True when every non-zero index lies in 1..<see cref="HighestReservedEntry" /> and at least one is non-zero:
    ///     the shape of a spectral frame, which the census finds in exactly the Ghost's and the Wraith's frames.
    /// </summary>
    /// <param name="indices">A decoded frame's palette indices.</param>
    /// <returns>Whether the frame stores only reserved entries.</returns>
    public static bool UsesOnlyReservedEntries(ReadOnlySpan<byte> indices)
    {
        var sawTexel = false;
        foreach (var index in indices)
        {
            if (index == 0)
            {
                continue;
            }

            if (index > HighestReservedEntry)
            {
                return false;
            }

            sawTexel = true;
        }

        return sawTexel;
    }

    /// <summary>
    ///     The opacity of black that reproduces each shade row's average darkening, indexed by texel 0..31 (entry 0 is
    ///     never read: index 0 stays transparent). Row t's darkening is 1 minus the ratio of the Rec. 601 luma sums of
    ///     <c>palette[row[i]]</c> and <c>palette[i]</c> over the color entries 32..255, rounded to the nearest of 0..255.
    /// </summary>
    /// <param name="shadeTable">The whole SHADE.000, <see cref="ShadeFileLength" /> bytes.</param>
    /// <param name="palette">The palette the creature is drawn in (ART_PAL.COL).</param>
    /// <returns>32 opacities.</returns>
    /// <exception cref="InvalidDataException">The table is not exactly <see cref="ShadeFileLength" /> bytes.</exception>
    public static byte[] ShadeAlpha(ReadOnlySpan<byte> shadeTable, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ValidateLength(shadeTable);
        var alpha = new byte[HighestReservedEntry + 1];
        var original = 0d;
        for (var entry = HighestReservedEntry + 1; entry < Palette.EntryCount; entry++)
        {
            original += Luma(palette, entry);
        }

        for (var texel = 1; texel <= HighestReservedEntry; texel++)
        {
            var row = shadeTable.Slice(texel * ShadeRowLength, ShadeRowLength);
            var shaded = 0d;
            for (var entry = HighestReservedEntry + 1; entry < Palette.EntryCount; entry++)
            {
                shaded += Luma(palette, row[entry]);
            }

            var darkening = original > 0 ? 1d - shaded / original : 0d;
            alpha[texel] = (byte)Math.Clamp(Math.Round(255d * darkening, MidpointRounding.AwayFromZero), 0d, 255d);
        }

        return alpha;
    }

    /// <summary>
    ///     The no-backdrop approximation: a copy of <paramref name="palette" /> that draws entries 1..31 as black at
    ///     <see cref="ShadeAlpha" />. Entry 0 and the color entries 32..255 keep what the caller gave them.
    /// </summary>
    /// <param name="palette">The creature's palette, index 0 already transparent.</param>
    /// <param name="shadeTable">The whole SHADE.000.</param>
    /// <returns>The shaded palette.</returns>
    /// <exception cref="InvalidDataException">The table is not exactly <see cref="ShadeFileLength" /> bytes.</exception>
    public static Palette Shade(Palette palette, ReadOnlySpan<byte> shadeTable)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var alpha = ShadeAlpha(shadeTable, palette);
        var shaded = palette;
        for (var texel = 1; texel <= HighestReservedEntry; texel++)
        {
            shaded = shaded.WithEntry(texel, 0, 0, 0, alpha[texel]);
        }

        return shaded;
    }

    private static void ValidateLength(ReadOnlySpan<byte> shadeTable)
    {
        if (shadeTable.Length != ShadeFileLength)
        {
            throw new InvalidDataException(
                $"{ShadeFileName} is {shadeTable.Length} bytes; a shade table is {ShadeRowCount} rows of {ShadeRowLength}.");
        }
    }

    private static double Luma(Palette palette, int entry)
    {
        var (red, green, blue, _) = palette.GetEntry(entry);
        return 0.299 * red + 0.587 * green + 0.114 * blue;
    }
}
