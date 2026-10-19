using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The two creatures ACD.EXE draws translucently. The creature TYPE decides (the type-th name
///     after DGROUP:2DFE, 1194:8B4B..8B5B), and the creature fills light-table rows 14 and 15 when
///     it is created (1194:8CEE..8D11, 25CA:0127..014C).
/// </summary>
internal enum ArenaTranslucentCreature
{
    /// <summary>Creature type 12, <c>GHOST1-6.CFA</c>: rows 14 and 15 both 0x9E.</summary>
    Ghost,

    /// <summary>Creature type 15, <c>WRAITH1-6.CFA</c>: rows 14 and 15 0x9E and 0x9F.</summary>
    Wraith
}

/// <summary>
///     The game's two layouts of the table a translucent creature draws through. They differ only
///     in the silhouette row, row 13.
/// </summary>
internal enum ArenaDrawTableState
{
    /// <summary>
    ///     The table 0000:AAA2 builds at level load (called from 0000:A59C and 25FD:043F): row 13
    ///     holds 16 zeros, then 240 times the fog color, so the silhouette draws index 0 over
    ///     background indices 0..15. A level keeps it until one of the rebuilds below runs.
    /// </summary>
    LevelLoad,

    /// <summary>
    ///     The table after a rebuild, which calls 0000:AAA2 again and then fills rows 13 and 14
    ///     whole with the fog color, so row 13 is 256 times the fog color. 2294:0B8A reloads
    ///     NORMAL.LGT (0x70; 2294:0BCB..0BDB) outdoors once the clock leaves full day (0000:0452 and
    ///     04A5, through 2294:028C) and whenever the fog flag DGROUP:0F81 is set where fog does not
    ///     apply (2294:0B78..0B85); 2294:0C56 loads FOG.LGT (0x64; 2294:0C8D..0C9D) on the first
    ///     frame of fog weather by day and of the two fog interiors. A creature created after the
    ///     rebuild fills rows 14 and 15 again, as this table does; one alive across it reads the fog
    ///     color in row 14 and whatever the fresh allocation held in row 15, which is not modeled.
    /// </summary>
    Rebuilt
}

/// <summary>
///     Arena's translucent creatures. The ghost and wraith animations (<c>GHOST1-6.CFA</c>,
///     <c>WRAITH1-6.CFA</c>) are not drawn through a palette at all: each texel names a ROW of the
///     light table, applied to whatever is already on screen behind the creature. Through
///     <c>PAL.COL</c> indices 1..15 are the reserved EGA-style interface colors, which is why a
///     plain decode shows a ghost as a blue/green/magenta collage.
///     <para>
///         The rule is read from ACD.EXE v1.07 and emulated end to end with real GHOST1 and WRAITH1
///         frames (66,592 of 66,592 pixels; <c>TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt</c>,
///         binding). For a translucent entity the CFA path hands the scaler the fixed pointer
///         (LT + 0x10):0000 (0000:C651..C672), LT being the 16-row table whose segment DGROUP:CCC2
///         holds; the translucent generator that 0000:953E installs subtracts 0x10 from that segment
///         when the sprite is drawn transparent, as every CFA is (0000:9546..954D; the CFA path
///         always sets that flag bit, 0000:C6C2..C6CF), and emits out = LT[t * 256 + screen pixel]
///         (0000:9590, 95A3..95B1). So texel t applies ROW t to the pixel behind it, whatever the
///         distance, and texel 0 leaves the background. Rows 0..12 are the loaded .LGT; row 13 is
///         the fog silhouette, 16 zeros and then 240 times the fog color DGROUP:C3C6 at level load
///         (0000:AAA2..AAF4, which fills row 14 the same way until the creature's fill overwrites
///         it) and 256 times that color after a rebuild (<see cref="ArenaDrawTableState" />); rows
///         14 and 15 hold the creature's fills (<see cref="ArenaTranslucentCreature" />; 0000:AAA2
///         never writes row 15). Retail GHOST1-6 use texels 1..12 and 14 and WRAITH1-6 use 1..15
///         (WRAITH5 only 1..13), so only the wraiths draw 13 and 15.
///     </para>
///     <para>
///         Row t - 1 is what the same generator makes of the pointer the DFA and IMG paths pass,
///         LT:(row * 256): a translucent FLAT (@FLATS F bit 4), which no retail .INF uses (0 of
///         5,814 entries). OpenTESArena draws creatures by that rule, and so did BMT until
///         2026-10-19; the verifier scores it 42,303 of the 66,592 pixels.
///     </para>
///     <para>
///         Which files: those whose every non-zero index lies in 1..15. Measured over GLOBAL.BSA
///         2026-10-07, that is exactly the twelve <c>GHOST*</c>/<c>WRAITH*</c> CFAs and nothing
///         else among the 340 CFAs and 79 DFAs. The game keys on the creature type instead; both
///         select the same twelve files.
///     </para>
///     <para>
///         <see cref="Composite" /> draws the game's indices exactly over a backdrop, through the
///         table <see cref="BuildDrawTable" /> builds for the level's state.
///         ⚠ <see cref="Shade" /> is the stated FALLBACK for a preview with nothing behind the
///         sprite: texel t in 1..12 becomes black at <see cref="ShadeAlpha" />[t], NORMAL.LGT row
///         t's average darkening; 13 the opaque fog color 0x70; 14 and 15 entries 158 and 159. It
///         drops the rows' per-color hue shifts and the silhouette's zeros over background indices
///         0..15, and it does not hold for FOG.LGT, whose rows lighten toward gray.
///     </para>
/// </summary>
internal static class ArenaLightLevelTexels
{
    /// <summary>The lowest light-level texel; texel t applies light-table row t, so this one applies row 1.</summary>
    public const byte LowestLightLevelTexel = 1;

    /// <summary>The highest texel whose row comes from the loaded .LGT: row 12.</summary>
    public const byte HighestShadingTexel = 12;

    /// <summary>
    ///     The silhouette texel. At level load row 13 holds 16 zeros and then 240 times the fog
    ///     color, so the texel draws the fog color over every background index of 16 or more; after
    ///     a rebuild it draws the fog color over every index (<see cref="ArenaDrawTableState" />).
    /// </summary>
    public const byte SilhouetteTexel = 13;

    /// <summary>The highest light-level texel, the silhouette; texels 14 and 15 read the creature's fill rows.</summary>
    public const byte HighestLightLevelTexel = SilhouetteTexel;

    /// <summary>Texel drawn as <see cref="FirstSubstitute" />: row 14, filled with 0x9E for both creatures.</summary>
    public const byte FirstSubstitutedTexel = 14;

    /// <summary>
    ///     Texel drawn as <see cref="SecondSubstitute" />: row 15, filled with 0x9F for a wraith and
    ///     0x9E for a ghost. Only the wraiths use it, so 0x9F is right for every retail file.
    /// </summary>
    public const byte SecondSubstitutedTexel = 15;

    /// <summary>The palette entry texel 14 is drawn as, 0x9E.</summary>
    public const byte FirstSubstitute = 158;

    /// <summary>The palette entry a wraith's texel 15 is drawn as, 0x9F.</summary>
    public const byte SecondSubstitute = 159;

    /// <summary>The fog color DGROUP:C3C6 while NORMAL.LGT is loaded: palette entry 0x70.</summary>
    public const byte SilhouetteColor = 0x70;

    /// <summary>The fog color while FOG.LGT is loaded (fog weather, the two fog interiors): palette entry 0x64.</summary>
    public const byte FogSilhouetteColor = 0x64;

    /// <summary>Rows of the table the translucent generator reads: 13 from the .LGT, the silhouette and two fills.</summary>
    public const int DrawTableRowCount = 16;

    /// <summary>
    ///     Opacity of black that reproduces light-table row r's average darkening, indexed by ROW:
    ///     texel t in 1..12 takes <c>ShadeAlpha[t]</c>, and row 0, the identity, belongs to no
    ///     texel. Measured from retail <c>NORMAL.LGT</c> over <c>PAL.COL</c> entries 16..255.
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
    ///     The no-backdrop fallback: a copy of <paramref name="palette" /> that draws texels 1..12 as
    ///     black at <see cref="ShadeAlpha" /> opacity (texel t at row t's), texel 13 as the opaque
    ///     fog color <see cref="SilhouetteColor" /> and texels 14/15 as entries 158/159. Index 0 keeps
    ///     whatever alpha the caller gave it (transparent for every Arena sprite).
    /// </summary>
    public static Palette Shade(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        var shaded = palette;
        var alpha = ShadeAlpha;
        for (var texel = LowestLightLevelTexel; texel <= HighestShadingTexel; texel++)
        {
            shaded = shaded.WithEntry(texel, 0, 0, 0, alpha[texel]);
        }

        var fog = palette.GetEntry(SilhouetteColor);
        var first = palette.GetEntry(FirstSubstitute);
        var second = palette.GetEntry(SecondSubstitute);
        shaded = shaded.WithEntry(SilhouetteTexel, fog.R, fog.G, fog.B, 255);
        shaded = shaded.WithEntry(FirstSubstitutedTexel, first.R, first.G, first.B, 255);
        return shaded.WithEntry(SecondSubstitutedTexel, second.R, second.G, second.B, 255);
    }

    /// <summary>
    ///     The 16-row table LT the game draws a translucent creature through: rows 0..12 the loaded
    ///     .LGT, row 13 the silhouette in the layout <paramref name="state" /> names (by default the
    ///     table 0000:AAA2 builds at level load, 16 zeros and then 240 times
    ///     <paramref name="fogColor" />, which a level without fog keeps), rows 14 and 15 the
    ///     creature's fills (1194:8CEE..8D11, 25CA:0127..014C).
    /// </summary>
    /// <param name="lightTable">The loaded table: NORMAL.LGT, or FOG.LGT in fog.</param>
    /// <param name="fogColor">
    ///     DGROUP:C3C6: <see cref="SilhouetteColor" /> with NORMAL.LGT, or
    ///     <see cref="FogSilhouetteColor" /> with FOG.LGT, which the game draws through only after a
    ///     rebuild (<see cref="ArenaDrawTableState.Rebuilt" />).
    /// </param>
    /// <param name="creature">Which fills rows 14 and 15 take.</param>
    /// <param name="state">Which of the game's two silhouette layouts row 13 takes.</param>
    /// <returns><see cref="DrawTableRowCount" /> rows of 256 palette indices.</returns>
    public static byte[] BuildDrawTable(
        ArenaLightTable lightTable,
        byte fogColor,
        ArenaTranslucentCreature creature,
        ArenaDrawTableState state = ArenaDrawTableState.LevelLoad)
    {
        ArgumentNullException.ThrowIfNull(lightTable);
        var secondFill = creature switch
        {
            ArenaTranslucentCreature.Ghost => FirstSubstitute,
            ArenaTranslucentCreature.Wraith => SecondSubstitute,
            _ => throw new ArgumentOutOfRangeException(nameof(creature), creature,
                "Only ghosts and wraiths are drawn translucently.")
        };
        var silhouetteStart = state switch
        {
            ArenaDrawTableState.LevelLoad => ArenaLightTable.ReservedIndexCount,
            ArenaDrawTableState.Rebuilt => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state,
                "The game builds the table at level load or rebuilds it.")
        };

        const int rowLength = ArenaLightTable.EntriesPerLevel;
        var table = new byte[DrawTableRowCount * rowLength];
        for (var row = 0; row < ArenaLightTable.LevelCount; row++)
        {
            lightTable.Level(row).CopyTo(table.AsSpan(row * rowLength, rowLength));
        }

        table.AsSpan(SilhouetteTexel * rowLength + silhouetteStart, rowLength - silhouetteStart).Fill(fogColor);
        table.AsSpan(FirstSubstitutedTexel * rowLength, rowLength).Fill(FirstSubstitute);
        table.AsSpan(SecondSubstitutedTexel * rowLength, rowLength).Fill(secondFill);
        return table;
    }

    /// <summary>
    ///     Draws a translucent creature frame over a backdrop exactly as the game does: a texel t
    ///     other than 0 becomes <c>drawTable[t * 256 + background]</c>, and texel 0 leaves the
    ///     background (0000:9546..95B1). The backdrop is tiled from the frame's top-left corner.
    /// </summary>
    /// <param name="frame">A ghost or wraith frame: every texel in 0..15.</param>
    /// <param name="backdrop">The screen behind the frame, as palette indices.</param>
    /// <param name="drawTable">The table <see cref="BuildDrawTable" /> returns.</param>
    /// <returns>The palette indices the game puts on screen, with the frame's size and draw offsets.</returns>
    public static IndexedBitmap Composite(IndexedBitmap frame, IndexedBitmap backdrop, ReadOnlySpan<byte> drawTable)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(backdrop);
        if (backdrop.Width == 0 || backdrop.Height == 0)
        {
            throw new ArgumentException("The backdrop has no pixels to tile.", nameof(backdrop));
        }

        const int rowLength = ArenaLightTable.EntriesPerLevel;
        if (drawTable.Length != DrawTableRowCount * rowLength)
        {
            throw new ArgumentException(
                $"A translucency table is {DrawTableRowCount} rows of {rowLength}; got {drawTable.Length} bytes.",
                nameof(drawTable));
        }

        var drawn = new byte[frame.Indices.Length];
        for (var y = 0; y < frame.Height; y++)
        {
            var backdropRow = (y % backdrop.Height) * backdrop.Width;
            for (var x = 0; x < frame.Width; x++)
            {
                var pixel = y * frame.Width + x;
                var texel = frame.Indices[pixel];
                if (texel >= DrawTableRowCount)
                {
                    throw new ArgumentException(
                        $"Texel {texel} at ({x}, {y}) has no row in the {DrawTableRowCount}-row table.", nameof(frame));
                }

                var background = backdrop.Indices[backdropRow + x % backdrop.Width];
                drawn[pixel] = texel == 0 ? background : drawTable[texel * rowLength + background];
            }
        }

        return new IndexedBitmap(frame.Width, frame.Height, drawn, frame.XOffset, frame.YOffset);
    }
}
