using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     ARENA2\FMAP_PAL.COL as FALL.EXE's travel map shows it: the palette of the region pictures (FMAP*.IMG) and of the
///     location dots the travel map plots into them. The travel map loads the file into the buffer at [0x195C44]
///     (0x9AB9E..0x9ABA9; 0x9ABA5 is the one reference to its name) and passes buffer + 8, the 768 components, to sub_CD367
///     (0x9ABAE..0x9ABB6), which shifts every component right by 2 (0xCD36E) and jumps to the DAC writer 0x12D851, so the
///     game drops each component's low two bits (FALL.EXE 1.07, read by the map-marker investigation and its verifier,
///     2026-10-21, TestOutput/owner-notes-20261021/daggerfall-markers).
/// </summary>
/// <remarks>
///     <para>
///         The file is an ordinary COL palette (<see cref="Palette.LoadDaggerfallCol" />: 776 bytes, the header's length and
///         its 0xB123 magic, then 768 full-range components). A shown entry is each stored component shifted right by 2 and
///         promoted as every BMT palette is, <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c> (<see cref="Palette.FromVga6Bit" />). On
///         retail FMAP_PAL.COL the shown color differs from the stored bytes on all 14 location dot colors: the cities' entry
///         0x31 stores (220, 177, 177) and shows (223, 178, 178).
///     </para>
///     <para>
///         This is the one decoder of FMAP_PAL.COL: the world map's dot colors (<c>DaggerfallTravelMapColors</c>) and the
///         sprite route's FMAP*.IMG pictures (<c>SpriteRenderPipeline</c>, Assets and <c>sprite render</c>) both read it here.
///         FMAP_PAL.COL is the one 8-bit source sub_CD367 receives: its four other callers shift their 6-bit sources left by
///         2 first (map.pal at 0x3A73D, 0x3AB00 and 0x3ACE4; the palette after a 64,000-byte picture at 0x51109), so those
///         reach the DAC unchanged, as BMT promotes them. BMT draws every other .COL as stored.
///     </para>
/// </remarks>
internal static class DaggerfallTravelMapPalette
{
    /// <summary>The file's name in ARENA2.</summary>
    public const string FileName = "FMAP_PAL.COL";

    /// <summary>Reads FMAP_PAL.COL as the travel map shows it (see the type remarks).</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The shown palette, every entry opaque.</returns>
    /// <exception cref="InvalidDataException">The file is not a COL palette.</exception>
    public static Palette Parse(ReadOnlySpan<byte> file)
    {
        var stored = Palette.LoadDaggerfallCol(file);
        var dac = new byte[Palette.RgbByteCount];
        for (var index = 0; index < Palette.EntryCount; index++)
        {
            var (red, green, blue, _) = stored.GetEntry(index);
            dac[index * 3] = (byte)(red >> 2);
            dac[index * 3 + 1] = (byte)(green >> 2);
            dac[index * 3 + 2] = (byte)(blue >> 2);
        }

        return Palette.FromVga6Bit(dac);
    }
}
