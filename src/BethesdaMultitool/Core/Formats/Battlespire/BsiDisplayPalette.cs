using System.Buffers.Binary;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>The chunk a Battlespire BSI image's display palette is read from (<see cref="BsiDisplayPalette" />).</summary>
internal enum BsiDisplayPaletteSource
{
    /// <summary>No 256-byte <c>HICL</c> and no 768-byte <c>CMAP</c> is in force: the image has no palette.</summary>
    None,

    /// <summary>The image's 256-byte <c>HICL</c>, in the order GAME.EXE draws it (2,620 of the 2,621 retail images).</summary>
    HighColor,

    /// <summary>
    ///     The image's 768-byte <c>CMAP</c>, a fallback taken only when no <c>HICL</c> is in force (retail: WHITE.BSI
    ///     alone, a 64 x 64 image that carries neither an HICL nor an HTBL).
    /// </summary>
    ColorMap
}

/// <summary>
///     The one place BMT decides which colours a Battlespire <c>.BSI</c> image is shown in, for every path that draws one:
///     <c>sprite render</c> and the asset browser (<see cref="BsiImage.DisplayPalette" />), the flat billboards and mesh
///     textures of the legacy exports and the viewers (<see cref="BattlespireFlatSpriteSource" />,
///     <see cref="BattlespireTextureResolver" />), and the typed palette and indexed PNG of the model and scene documents
///     (<c>XnGineModelPalettes.AddBsi</c>).
///     <para>
///         ⚑ The rule is GAME.EXE's, read on both of its draw paths (2026-10-08). The 3D renderer (video mode 0x10, the
///         only one retail runs) draws texel <c>t</c> as word <c>t / 2</c> of an HTBL row, and row 31 is the image's
///         <c>HICL</c> shifted right one bit on 2,517 of 2,517 retail images (<see cref="BsiLightRamp" />). The 2D picture
///         blitter <c>sub_14E1C</c> takes a 256-aligned copy of the picture's <c>HICL</c> as its only palette, puts the
///         texel in the pointer's low byte and, in the default display configuration (the <c>mode</c> setting, initial
///         value 3 at 0xDA5AE; the retail SPIRE.CFG sets none), writes that word shifted right one bit (span routines
///         0x14F49, 0x14F99, 0x15048, 0x150BB). All 101 of its call sites pass a picture's HICL pointer; none passes the
///         <c>CMAP</c>, which the picture loader <c>sub_15607</c> copies to +0x2A and nothing draws. So texel <c>t</c> is
///         HICL word <c>t &gt;&gt; 1</c>, shifted right one bit and read x555 (red bits 10-14, green 5-9, blue 0-4), in
///         3D and in 2D alike (TestOutput/battlespire-hicl-palette-20261008, receipts h01 to h05).
///     </para>
///     <para>
///         ⚠ The <c>CMAP</c> is the HICL's colour set in ANOTHER ORDER (measured 2026-10-08: all 128 HICL colours occur
///         in it on 2,618 of 2,620 images, at entry <c>2k</c> on only 12,000 of 335,360 slots), so drawing through it
///         permutes the picture. It is used only when no HICL is in force (<see cref="BsiDisplayPaletteSource.ColorMap" />).
///     </para>
///     <para>
///         Widening (<see cref="HighColorRuleId" />, Assumed): each 5-bit channel becomes 8 bits by bit replication,
///         <c>(v &lt;&lt; 3) | (v &gt;&gt; 2)</c>, so 0 maps to 0 and 31 to 255. GAME.EXE writes 5-bit channels to a
///         15-bit VESA mode and holds no 8-bit value, so no widening is the game's; this one is the counterpart of the
///         6-bit VGA bit replication BMT declares for a CMAP, and the solid-colour planes use it too
///         (<see cref="BattlespireTextureName.SolidColor" />).
///     </para>
///     <para>
///         Odd slots: slot <c>2k + 1</c> repeats slot <c>2k</c> (every slot <c>t</c> reads word <c>t &gt;&gt; 1</c>), so
///         the palette is a total 256-entry table and a PNG PLTE of it is valid. No retail texel is odd (0 of 130,605,835
///         pixels), so no retail pixel depends on the choice. GAME.EXE itself would read a word straddling two entries
///         for an odd texel; that is not reproduced.
///     </para>
///     <para>
///         Lit (<see cref="FromLightRampRow" />, plan slice B10, 2026-10-10): a texel drawn at light <c>L</c> is word
///         <c>t / 2</c> of HTBL row <c>L &gt;&gt; 9</c>, read x555 and widened the same way; row 31 IS the HICL palette
///         above (row 31 equals <c>HICL &gt;&gt; 1</c> on 2,517 of 2,517 retail images), so the lit rule and the unlit rule
///         are one rule at full light. Only the world view (Explore &gt; Maps and <c>render classic-world</c>) asks for a
///         row below 31; every export, the asset browser and the legacy level preview keep the HICL palette.
///     </para>
/// </summary>
internal static class BsiDisplayPalette
{
    /// <summary>The expansion rule of an HICL display palette (see the type remarks).</summary>
    public const string HighColorRuleId = "bmt.xngine.palette.hicl-x555-bit-replication/1";

    /// <summary>The evidence of <see cref="HighColorRuleId" />.</summary>
    public const string HighColorEvidence =
        "256-byte BSI HICL: 128 little-endian words, each an x555 colour shifted left one bit (bit 0 clear on all " +
        "335,360 retail words); entry t is word t >> 1 shifted right one bit and read x555 (red bits 10-14, green 5-9, " +
        "blue 0-4), the colour GAME.EXE draws for texel t on both of its draw paths: the 3D renderer reads word t / 2 of " +
        "an HTBL row whose row 31 equals HICL >> 1 (2,517 of 2,517 retail images) and the 2D picture blitter sub_14E1C " +
        "reads the HICL at byte offset t and shifts the word right one (all 101 call sites pass the HICL, none the " +
        "CMAP); entry 2k + 1 repeats entry 2k, and no retail texel is odd (0 of 130,605,835 pixels); each 5-bit channel " +
        "widened to 8 bits by bit replication (v << 3) | (v >> 2) so 0 maps to 0 and 31 to 255, Assumed: the game " +
        "writes 5-bit channels to a 15-bit VESA mode and holds no 8-bit value; alpha 255 for every entry";

    /// <summary>Why an image with an HICL draws through it (the selection, as GAME.EXE makes it).</summary>
    public const string HighColorSelectionEvidence =
        "the image's own HICL, the table GAME.EXE draws it through: the 3D renderer reads the HTBL whose row 31 is " +
        "HICL >> 1 and the 2D picture blitter reads the HICL itself; the CMAP holds the same colours in another order " +
        "and no draw path reads it (GAME.EXE reverse engineering, 2026-10-08)";

    /// <summary>Why an image without an HICL falls back to its CMAP.</summary>
    public const string ColorMapSelectionEvidence =
        "the image carries no HICL (retail: WHITE.BSI alone), so its own CMAP is the only colour table it carries; " +
        "GAME.EXE would draw it through whatever table it loaded before (Assumed)";

    /// <summary>The expansion rule of one HTBL row as a display palette (<see cref="FromLightRampRow" />).</summary>
    public const string LightRampRowRuleId = "bmt.xngine.palette.htbl-row-x555-bit-replication/1";

    /// <summary>The evidence of <see cref="LightRampRowRuleId" />.</summary>
    public const string LightRampRowEvidence =
        "one row of a BSI HTBL (32 rows of 128 little-endian x555 words, 8,192 bytes): entry t is word t >> 1 of row " +
        "L >> 9 read x555 (red bits 10-14, green 5-9, blue 0-4), the colour GAME.EXE's 3D renderer draws for texel t at " +
        "light L (the u16 at HTBL + 256 (L >> 9) + t, read, emulated and independently verified 2026-10-08; every retail " +
        "texel is even); row 31 equals the image's HICL >> 1 on 2,517 of 2,517 retail images, so row 31 is the HICL " +
        "display palette; entry 2k + 1 repeats entry 2k; each 5-bit channel widened by bit replication " +
        "(v << 3) | (v >> 2), Assumed, as every Battlespire x555 colour; alpha 255 for every entry";

    /// <summary>The widest 5-bit channel value.</summary>
    private const int MaximumChannel = 0x1F;

    /// <summary>The source an image draws through: the HICL when one is in force, else the CMAP, else none.</summary>
    /// <param name="hasHighColor">Whether a 256-byte HICL is in force.</param>
    /// <param name="hasColorMap">Whether a 768-byte CMAP is in force.</param>
    public static BsiDisplayPaletteSource Select(bool hasHighColor, bool hasColorMap)
    {
        if (hasHighColor)
        {
            return BsiDisplayPaletteSource.HighColor;
        }

        return hasColorMap ? BsiDisplayPaletteSource.ColorMap : BsiDisplayPaletteSource.None;
    }

    /// <summary>The source a decoded image draws through (<see cref="Select" /> over its palettes).</summary>
    public static BsiDisplayPaletteSource SourceOf(BsiImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return Select(image.HighColor is not null, image.ColorMap is not null);
    }

    /// <summary>The source a header-only image draws through (<see cref="Select" /> over its chunk ranges).</summary>
    public static BsiDisplayPaletteSource SourceOf(BsiImageHeader image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return Select(image.HighColor is not null, image.ColorMap is not null);
    }

    /// <summary>The palette a decoded image is shown in: its HICL palette, else its CMAP palette, else null.</summary>
    public static Palette? For(BsiImage image)
    {
        return SourceOf(image) switch
        {
            BsiDisplayPaletteSource.HighColor => image.HighColor,
            BsiDisplayPaletteSource.ColorMap => image.ColorMap,
            _ => null
        };
    }

    /// <summary>
    ///     The display palette of a 256-byte <c>HICL</c> chunk: slot <c>t</c> is word <c>t &gt;&gt; 1</c> (little-endian),
    ///     shifted right one bit, read x555 and widened by <see cref="Widen5" />; alpha 255.
    /// </summary>
    /// <exception cref="ArgumentException">The chunk is not <see cref="BsiFile.HighColorLength" /> bytes.</exception>
    public static Palette FromHighColor(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length != BsiFile.HighColorLength)
        {
            throw new ArgumentException(
                $"An HICL chunk is {BsiFile.HighColorLength} bytes; got {chunk.Length}.", nameof(chunk));
        }

        var rgb = new byte[Palette.RgbByteCount];
        for (var slot = 0; slot < Palette.EntryCount; slot++)
        {
            var word = BinaryPrimitives.ReadUInt16LittleEndian(chunk[((slot >> 1) * 2)..]);
            var (r, g, b) = ExpandX555(word >> 1);
            rgb[slot * 3] = r;
            rgb[slot * 3 + 1] = g;
            rgb[slot * 3 + 2] = b;
        }

        return Palette.FromRgb8(rgb);
    }

    /// <summary>
    ///     The display palette of one HTBL row, the colours GAME.EXE draws an image in at light <c>L</c> when
    ///     <paramref name="row" /> is <c>L &gt;&gt; 9</c>: slot <c>t</c> is word <c>t &gt;&gt; 1</c> of the row, read x555 and
    ///     widened by <see cref="Widen5" />; alpha 255 (<see cref="LightRampRowRuleId" />). Row 31 of a retail ramp equals
    ///     <see cref="FromHighColor" /> of the image's HICL entry for entry.
    /// </summary>
    /// <param name="ramp">The image's HTBL rows (<see cref="BsiImage.ReadLightRamp" />).</param>
    /// <param name="row">The row, 0..31 (<see cref="BsiLightRamp.RowForLight" />).</param>
    /// <returns>The palette.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0..31.</exception>
    public static Palette FromLightRampRow(BsiLightRamp ramp, int row)
    {
        ArgumentNullException.ThrowIfNull(ramp);
        var words = ramp.Row(row);
        var rgb = new byte[Palette.RgbByteCount];
        for (var slot = 0; slot < Palette.EntryCount; slot++)
        {
            var (r, g, b) = ExpandX555(words[slot >> 1]);
            rgb[slot * 3] = r;
            rgb[slot * 3 + 1] = g;
            rgb[slot * 3 + 2] = b;
        }

        return Palette.FromRgb8(rgb);
    }

    /// <summary>The palette of a 768-byte <c>CMAP</c> chunk: 6-bit VGA components widened by bit replication.</summary>
    /// <exception cref="ArgumentException">The chunk is not <see cref="BsiFile.ColorMapLength" /> bytes.</exception>
    public static Palette FromColorMap(ReadOnlySpan<byte> chunk)
    {
        return Palette.FromVga6Bit(chunk);
    }

    /// <summary>
    ///     A 15-bit colour read x555 (red bits 10-14, green 5-9, blue 0-4), each channel widened by <see cref="Widen5" />.
    /// </summary>
    /// <param name="color15">The colour; bit 15 is ignored.</param>
    public static (byte R, byte G, byte B) ExpandX555(int color15)
    {
        return (Widen5((color15 >> 10) & MaximumChannel), Widen5((color15 >> 5) & MaximumChannel),
            Widen5(color15 & MaximumChannel));
    }

    /// <summary>
    ///     A 5-bit channel widened to 8 bits by bit replication, <c>(v &lt;&lt; 3) | (v &gt;&gt; 2)</c>: 0 to 0, 31 to 255.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is outside 0..31.</exception>
    public static byte Widen5(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaximumChannel);
        return (byte)((value << 3) | (value >> 2));
    }
}
