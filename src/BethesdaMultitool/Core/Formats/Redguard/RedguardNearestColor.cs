namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's nearest-color search, which remaps an image whose palette differs from the world palette when it is opened
///     (docs/formats/redguard-rg-exe-sky-20261015.md section 2): 0x4C09FA with its fallback 0x4C080E, called by 0xB5C90
///     for every entry of the image's palette. Read and emulated by the 2026-10-15 verifier ([V] A4): this transcription
///     matched RG.EXE's own code on 400 random and 400 near-duplicate palettes and on all 256 entries of necrosky.gxa's
///     table, where a plain nearest-RGB search misses entry 255.
/// </summary>
/// <remarks>
///     <para>
///         The search scans world entries 1 to 255 (the count is 0x300 / 3, set by OpenSkySystem) against the target's
///         channels masked to 6 bits. An entry equal to the target returns at once, so the earliest exact match wins. An
///         entry whose three channels sum, in a byte, to 0xBD (only 63, 63, 63 in a 6-bit palette) is skipped. An entry
///         within the window, every channel difference t - c of at most 8 with a negative difference counted as its ones'
///         complement (so -9 to +8), is ranked by the absolute difference of its luma from the target's, ties going to the
///         LATER entry. When the best difference exceeds 0x18, or nothing was in the window, the fallback ranks every
///         non-white entry by the sum of the three ones'-complement differences, ties again to the later entry.
///     </para>
///     <para>
///         The luma is three 64-entry tables at 0x370679 + 0x100 t + 4 i. Measured 2026-10-19 from RG.EXE's image (sha256
///         43450fb0...255097; object 3, no fixup inside the tables): all 192 entries equal 19661 i, 38666 i and 7209 i
///         (0.30, 0.59 and 0.11 in 16.16 fixed point), so <see cref="Luma" /> computes them. Every channel the search
///         sees is 6-bit (the world palette is the COL's bytes shifted right 2, 0x18C64), inside the tables.
///     </para>
/// </remarks>
internal static class RedguardNearestColor
{
    /// <summary>The red luma weight: entry i of the first table is 19661 i.</summary>
    public const int RedWeight = 19661;

    /// <summary>The green luma weight: entry i of the second table is 38666 i.</summary>
    public const int GreenWeight = 38666;

    /// <summary>The blue luma weight: entry i of the third table is 7209 i.</summary>
    public const int BlueWeight = 7209;

    /// <summary>The largest ones'-complement channel difference the luma pass admits (0x4C0A9B and its two twins).</summary>
    public const int Window = 8;

    /// <summary>The largest luma difference the luma pass accepts before the fallback runs (0x4C0AFE).</summary>
    public const int LumaTolerance = 0x18;

    /// <summary>The byte sum of the skipped white entry (0x4C0A87).</summary>
    public const int WhiteSum = 0xBD;

    /// <summary>The entries a 768-byte palette holds.</summary>
    public const int EntryCount = 256;

    /// <summary>The bytes of a palette.</summary>
    public const int PaletteLength = EntryCount * 3;

    private const int NoLumaCandidate = 0x270F;
    private const int NoFallbackCandidate = 0x3E7;

    /// <summary>The luma RG.EXE's tables give a 6-bit color.</summary>
    /// <param name="red">The red channel, 0 to 63.</param>
    /// <param name="green">The green channel, 0 to 63.</param>
    /// <param name="blue">The blue channel, 0 to 63.</param>
    /// <returns>19661 red + 38666 green + 7209 blue.</returns>
    public static int Luma(int red, int green, int blue)
    {
        return RedWeight * red + GreenWeight * green + BlueWeight * blue;
    }

    /// <summary>The index 0x4C09FA returns for a target color over a 6-bit palette (see the type remarks).</summary>
    /// <param name="palette">The world palette: 768 bytes, 6 bits a channel.</param>
    /// <param name="red">The target's red byte (masked to 6 bits).</param>
    /// <param name="green">The target's green byte (masked to 6 bits).</param>
    /// <param name="blue">The target's blue byte (masked to 6 bits).</param>
    /// <returns>The palette index, 1 to 255 for any palette with an entry that is not white.</returns>
    /// <exception cref="ArgumentException">The palette is not 768 bytes.</exception>
    public static byte Nearest(ReadOnlySpan<byte> palette, byte red, byte green, byte blue)
    {
        if (palette.Length != PaletteLength)
        {
            throw new ArgumentException("A palette is 768 bytes.", nameof(palette));
        }

        int r = red & 63, g = green & 63, b = blue & 63;
        var targetLuma = Luma(r, g, b);
        var best = NoLumaCandidate;
        var bestIndex = NoLumaCandidate;
        for (var entry = 1; entry < EntryCount; entry++)
        {
            int cr = palette[3 * entry], cg = palette[3 * entry + 1], cb = palette[3 * entry + 2];
            if (cr == r && cg == g && cb == b)
            {
                return (byte)entry;
            }

            if (IsWhite(cr, cg, cb) || OnesComplementAbs(r - cr) > Window || OnesComplementAbs(g - cg) > Window ||
                OnesComplementAbs(b - cb) > Window)
            {
                continue;
            }

            var difference = Math.Abs(Luma(cr, cg, cb) - targetLuma);
            if (difference <= best)
            {
                best = difference;
                bestIndex = entry;
            }
        }

        return best <= LumaTolerance && bestIndex != NoLumaCandidate
            ? unchecked((byte)bestIndex)
            : Fallback(palette, r, g, b);
    }

    /// <summary>
    ///     The table 0xB5C90 builds for an image whose palette differs from the world's: entry i is
    ///     <see cref="Nearest" /> of the image palette's entry i over the world palette.
    /// </summary>
    /// <param name="imagePalette">The image's stored 768 palette bytes.</param>
    /// <param name="worldPalette">The world palette: 768 bytes, 6 bits a channel.</param>
    /// <returns>The 256-entry table.</returns>
    /// <exception cref="ArgumentException">A palette is not 768 bytes.</exception>
    public static byte[] RemapTable(ReadOnlySpan<byte> imagePalette, ReadOnlySpan<byte> worldPalette)
    {
        if (imagePalette.Length != PaletteLength)
        {
            throw new ArgumentException("A palette is 768 bytes.", nameof(imagePalette));
        }

        var table = new byte[EntryCount];
        for (var entry = 0; entry < EntryCount; entry++)
        {
            table[entry] = Nearest(worldPalette, imagePalette[3 * entry], imagePalette[3 * entry + 1],
                imagePalette[3 * entry + 2]);
        }

        return table;
    }

    /// <summary>0x4C080E: the smallest ones'-complement L1 distance, white skipped, ties to the later entry.</summary>
    private static byte Fallback(ReadOnlySpan<byte> palette, int r, int g, int b)
    {
        var best = NoFallbackCandidate;
        var bestIndex = NoFallbackCandidate;
        for (var entry = 1; entry < EntryCount; entry++)
        {
            int cr = palette[3 * entry], cg = palette[3 * entry + 1], cb = palette[3 * entry + 2];
            if (cr == r && cg == g && cb == b)
            {
                return (byte)entry;
            }

            if (IsWhite(cr, cg, cb))
            {
                continue;
            }

            var distance = OnesComplementAbs(r - cr) + OnesComplementAbs(g - cg) + OnesComplementAbs(b - cb);
            if (distance <= best)
            {
                best = distance;
                bestIndex = entry;
            }
        }

        return unchecked((byte)bestIndex);
    }

    /// <summary>The entry the search skips: its channels' sum in a byte is 0xBD.</summary>
    private static bool IsWhite(int red, int green, int blue)
    {
        return ((red + green + blue) & 0xFF) == WhiteSum;
    }

    /// <summary>The engine's absolute value (<c>sub ax, ...; jns; not ax</c>): a negative difference counts one less.</summary>
    private static int OnesComplementAbs(int difference)
    {
        return difference >= 0 ? difference : ~difference;
    }
}
