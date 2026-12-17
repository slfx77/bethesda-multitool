using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     The palette Fallout 1 and 2 show a screen through: <c>COLOR.PAL</c> as the game program loads it, with the
///     colors its palette cycle gives entries 229 to 254 at the cycle's first step. Read in FALLOUTW.EXE and
///     fallout2.exe (Steam), December 17, 2026.
///     <list type="bullet">
///         <item>
///             The loader (FALLOUTW.EXE 0x4c046c) keeps an entry whose three parts are all 63 or less and makes any
///             other entry 0, 0, 0: the retail file's <c>FF FF FF</c> sentinels, index 0 and 229 to 255, show black
///             until the cycle fills 229 to 254. <see cref="FalloutPalette" />, which draws sprites, makes index 0
///             transparent and leaves the sentinels white instead.
///         </item>
///         <item>
///             The cycle (FALLOUTW.EXE 0x428f80) copies five tables into entries 229 to 253: slime 229 to 232,
///             monitors 233 to 237, slow fire 238 to 242, fast fire 243 to 247, shoreline 248 to 253. The tables
///             are stored as 8-bit bytes (FALLOUTW.EXE 0x504e40, fallout2.exe 0x518440, byte for byte the same,
///             as in both high-resolution patch builds) and kept as <c>v &gt;&gt; 2</c>. Every table starts at
///             phase 0, so the first step copies each table in order. Entry 254 is the alarm: its red starts at 0
///             with a step of -4, negated at 0, so the first step shows red 4 of 63, green and blue 0.
///         </item>
///     </list>
///     A still picture shows the cycled entries at that first step; the game moves them every few hundred
///     milliseconds. Every 6-bit part is shown as <see cref="Palette.FromVga6Bit" /> shows it, as BMT shows
///     Fallout's other pictures.
/// </summary>
internal static class FalloutScreenPalette
{
    /// <summary>The highest value a part of a 6-bit entry the loader keeps can hold.</summary>
    public const byte SixBitMaximum = 63;

    /// <summary>The 6-bit red of the alarm entry (254) at the cycle's first step.</summary>
    public const byte AlarmFirstRed = 4;

    /// <summary>The alarm entry the cycle pulses.</summary>
    public const int AlarmEntry = 254;

    /// <summary>
    ///     The cycle tables as the programs store them, 8-bit red, green, blue: slime (4 colors), shoreline (6), slow
    ///     fire (5), fast fire (5), monitors (5).
    /// </summary>
    private static ReadOnlySpan<byte> CycleTables =>
    [
        0x00, 0x6C, 0x00, 0x0B, 0x73, 0x07, 0x1B, 0x7B, 0x0F, 0x2B, 0x83, 0x1B,
        0x53, 0x3F, 0x2B, 0x4B, 0x3B, 0x2B, 0x43, 0x37, 0x27, 0x3F, 0x33, 0x27, 0x37, 0x2F, 0x23, 0x33, 0x2B, 0x23,
        0xFF, 0x00, 0x00, 0xD7, 0x00, 0x00, 0x93, 0x2B, 0x0B, 0xFF, 0x77, 0x00, 0xFF, 0x3B, 0x00,
        0x47, 0x00, 0x00, 0x7B, 0x00, 0x00, 0xB3, 0x00, 0x00, 0x7B, 0x00, 0x00, 0x47, 0x00, 0x00,
        0x6B, 0x6B, 0x6F, 0x63, 0x67, 0x7F, 0x57, 0x6B, 0x8F, 0x00, 0x93, 0xA3, 0x6B, 0xBB, 0xFF
    ];

    /// <summary>Each table's start in <see cref="CycleTables" />, its color count and its first entry.</summary>
    private static readonly (int Offset, int Count, int Entry)[] CycleRanges =
    [
        (0, 4, 229), (12, 6, 248), (30, 5, 238), (45, 5, 243), (60, 5, 233)
    ];

    /// <summary>The palette a screen of the game shows, from the install's <c>COLOR.PAL</c>.</summary>
    /// <param name="colorPal">The file's bytes; the first 768 are the palette.</param>
    /// <exception cref="InvalidDataException">The file is shorter than 768 bytes.</exception>
    public static Palette FromColorPal(ReadOnlySpan<byte> colorPal)
    {
        if (colorPal.Length < Palette.RgbByteCount)
        {
            throw new InvalidDataException(
                $"{FalloutPalette.FileName} holds {colorPal.Length} bytes; a palette needs {Palette.RgbByteCount}.");
        }

        var entries = colorPal[..Palette.RgbByteCount].ToArray();
        for (var at = 0; at < entries.Length; at += 3)
        {
            if (entries[at] > SixBitMaximum || entries[at + 1] > SixBitMaximum || entries[at + 2] > SixBitMaximum)
            {
                entries.AsSpan(at, 3).Clear();
            }
        }

        foreach (var (offset, count, entry) in CycleRanges)
        {
            for (var i = 0; i < count * 3; i++)
            {
                entries[entry * 3 + i] = (byte)(CycleTables[offset + i] >> 2);
            }
        }

        entries[AlarmEntry * 3] = AlarmFirstRed;
        entries[AlarmEntry * 3 + 1] = 0;
        entries[AlarmEntry * 3 + 2] = 0;
        return Palette.FromVga6Bit(entries);
    }
}
