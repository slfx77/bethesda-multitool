using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>One color of FALL.EXE's town automap: the palette index, what it shows and the automap codes drawn in it.</summary>
/// <param name="PaletteIndex">The PAL.RAW index.</param>
/// <param name="Label">What the color shows (the codes are building types plus one, measured; the names are inferred).</param>
/// <param name="Codes">The automap codes the game's table maps to it, ascending.</param>
internal sealed record DaggerfallAutomapColorKey(byte PaletteIndex, string Label, IReadOnlyList<byte> Codes);

/// <summary>
///     A Daggerfall exterior's composed automap: every block's 64 x 64 automap (the RMB FLD header's automap, as
///     <see cref="DaggerfallRmbBlock.AutoMap" /> parses it) placed the way FALL.EXE composites it (<c>sub_888c2(col, h-1-row)</c>,
///     RE-30): block (column, row) into cell column column and cell row height - 1 - row counted from the top, the automap's
///     row 0 at the top (north) of its cell and column 0 at the west. Drawn twice: in the game's own colors (the map's
///     default picture where the game opens a town automap) and in diagnostic hues per code (hidden behind it there, and
///     the only automap elsewhere; <see cref="DaggerfallExteriorMapBuilder" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Diagnostic hues</b> (<see cref="Raster" />): each code takes the stable hue
///         <c>classic block export --colors diagnostic</c>'s automap PNG gives it (the golden-ratio walk of
///         <see cref="VoxelLayerRasterizer.ColorFor" />, the same formula as the CLI's <c>DaggerfallBlockRenderer</c>), code 0
///         the CLI's dark gray (16, 16, 16), one pixel per automap pixel. A block BLOCKS.BSA does not resolve (never on
///         retail) leaves its cell black.
///     </para>
///     <para>
///         <b>The game's colors</b> (<see cref="GameColorRaster" />; FALL.EXE's town automap <c>sub_27E4F</c>, read, emulated
///         and independently verified 2026-10-14, TestOutput/automap-colors-re-20261014 and its -verify sibling): a code is
///         drawn in PAL.RAW's entry <c>table[code]</c> of a 26-byte table (1.07 0x17A103, byte-identical in 1.0 at 0x169FD7;
///         <see cref="GamePaletteIndex" />), codes 0, 250 and 251 are not drawn (transparent here), and code 117 reads past
///         the table, the byte at 0x17A178 (a read-only word table's), index 3: a SKY entry, which the game rewrites with
///         entries 1 to 31 during play, so its in-game color follows the sky (PAL.RAW's (63, 51, 24) is only the initial
///         value; 12 pixels, WEAPBS00.RMB in four villages of region 0). One pixel per automap pixel is exact: the game
///         draws 2 x 2 screen pixels for each, with no fog and no smoothing. The town automap exists only for the location
///         types the game opens it in (<see cref="IsShownInGame(byte)" />). <c>classic block export</c>'s automap PNG draws
///         one block through the same <see cref="GamePaletteIndex" /> by default, ungated, as a lone block has no location.
///     </para>
///     <para>
///         Codes are building types plus one at a sub-block's origin pixel on 7,169 of the 7,630 non-zero cases over the 920
///         blocks (verifier C10; the flipped-row reading gives 2,434 of 4,077), so <see cref="GameColorKey" /> names the
///         colors by building type; 250 and 251 are not buildings (251 marks scenery, RE-31). Placement measured against the
///         sub-blocks the same blocks place (<c>exterior_census.json</c>): a sub-block's stored (x, z) falls on a non-zero
///         automap pixel at automap row z / 64 and column x / 64 on 413,085 of 444,230 placed sub-blocks, and on 204,106
///         with the automap's rows mirrored, so automap row 0 is the edge a sub-block's z = 0 reaches, the north edge
///         (Z0 - slot.z, sub_1E854).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorAutomap
{
    /// <summary>The code whose color reads the byte past the table: index 3, a sky entry.</summary>
    public const byte SkyCode = 117;

    /// <summary>The palette index <see cref="SkyCode" /> is drawn with.</summary>
    public const byte SkyIndex = 3;

    /// <summary>
    ///     FALL.EXE's town automap color table (1.07 0x17A103, 1.0 0x169FD7): the PAL.RAW index of codes 0 to 25. Code 0 is
    ///     never drawn.
    /// </summary>
    private static readonly byte[] GameTable =
    [
        0x00, 0xF0, 0x4D, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0x65, 0xF0, 0xF0, 0x65, 0xC7, 0x4D,
        0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D
    ];

    /// <summary>The location types (record header byte 105) FALL.EXE opens the town automap in (sub_27A10).</summary>
    private static readonly byte[] TownAutomapTypes = [0, 1, 2, 3, 5, 6, 8];

    /// <summary>The color of automap code 0, as <c>classic block export</c> draws it.</summary>
    public static (byte R, byte G, byte B) EmptyColor { get; } = (16, 16, 16);

    /// <summary>The color of a cell whose block does not resolve.</summary>
    public static (byte R, byte G, byte B) MissingColor { get; } = (0, 0, 0);

    /// <summary>The codes the game's table covers: 0 to 25.</summary>
    public static int GameTableLength => GameTable.Length;

    /// <summary>The codes the game never draws: 0, 250 and 251 (sub_27E4F 0x28020).</summary>
    public static IReadOnlyList<byte> UndrawnCodes { get; } = [0, 250, 251];

    /// <summary>
    ///     The colors the game's table draws, in the verifier's legend order: shops and services, guilds and temples,
    ///     taverns, houses and the palace, and the sky entry of code 117.
    /// </summary>
    public static IReadOnlyList<DaggerfallAutomapColorKey> GameColorKey { get; } =
    [
        new(0xF0, "Shops and services", [1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 14]),
        new(0x65, "Guilds and temples", [12, 15]),
        new(0xC7, "Taverns", [16]),
        new(0x4D, "Houses and palace", [2, 17, 18, 19, 20, 21, 22, 23, 24, 25]),
        new(SkyIndex, "Code 117 (sky entry 3, its color follows the sky)", [SkyCode])
    ];

    /// <summary>The automap code at a pixel of the composed image, or null where the block does not resolve.</summary>
    /// <param name="level">The loaded exterior.</param>
    /// <param name="x">The image column, 0 to 64 x width - 1 (west to east).</param>
    /// <param name="y">The image row, 0 to 64 x height - 1 (north to south).</param>
    /// <returns>The code, or null.</returns>
    public static byte? ValueAt(DaggerfallExteriorLevel level, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(level);
        var layout = level.Layout;
        var size = DaggerfallExteriorFrame.AutomapSize;
        var column = x / size;
        // The cell row counted from the top maps back to the grid row by the same h - 1 - r.
        var row = layout.AutomapCellRow(y / size);
        if (level.Blocks[row * layout.Width + column].Block is not { } block)
        {
            return null;
        }

        return block.Block.AutoMap.Span[(y % size) * size + (x % size)];
    }

    /// <summary>The diagnostic color of an automap code (see the type remarks).</summary>
    /// <param name="value">The code.</param>
    /// <returns>The color.</returns>
    public static (byte R, byte G, byte B) ColorFor(byte value)
    {
        return value == 0 ? EmptyColor : VoxelLayerRasterizer.ColorFor(value);
    }

    /// <summary>
    ///     The PAL.RAW index the game draws an automap code with (see the type remarks), or null where it draws nothing: codes
    ///     0, 250 and 251, and every code past the table but 117, which reads bytes FALL.EXE keeps for other uses (code 26
    ///     reads a run-time flag) and which no retail block holds.
    /// </summary>
    /// <param name="code">The automap code.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? GamePaletteIndex(byte code)
    {
        if (code == 0)
        {
            return null;
        }

        if (code < GameTable.Length)
        {
            return GameTable[code];
        }

        return code == SkyCode ? SkyIndex : null;
    }

    /// <summary>
    ///     Whether FALL.EXE opens the town automap for a location type: sub_27A10 refuses ("Automap not available here.")
    ///     when the byte is 4, 7 or 9 and above, so it opens for 0, 1, 2, 3, 5, 6 and 8.
    /// </summary>
    /// <param name="locationType">The location's record header byte 105 (<c>[[195BDC] + 0x22]</c>).</param>
    /// <returns>True when the game shows a town automap.</returns>
    public static bool IsShownInGame(byte locationType)
    {
        return TownAutomapTypes.AsSpan().Contains(locationType);
    }

    /// <summary>
    ///     Whether FALL.EXE opens the town automap for a location: the gate reads the record header's byte 105
    ///     (<see cref="DaggerfallLocation.HeaderByte105" />, <c>[195BDC] = [195AC4] + 0x47</c>, 0x8D977), which equals the
    ///     MAPTABLE location type on 15,251 of 15,251 retail locations (near misses: header byte 104 on 1,539, the exterior's
    ///     +49 on 751), 9,373 of them shown.
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>True when the game shows a town automap.</returns>
    public static bool IsShownInGame(DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return IsShownInGame(location.HeaderByte105);
    }

    /// <summary>The composed automap as one raster over the grid's map rectangle (<see cref="DaggerfallExteriorFrame.AutomapBounds" />).</summary>
    /// <param name="level">The loaded exterior, whose layout has at least one slot.</param>
    /// <returns>The raster.</returns>
    public static MapRaster Raster(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var layout = level.Layout;
        var size = DaggerfallExteriorFrame.AutomapSize;
        var (pixels, width, height) = VoxelLayerRasterizer.RasterizeColored(layout.Width * size, layout.Height * size, 1,
            (x, y) => ValueAt(level, x, y) is { } value ? ColorFor(value) : MissingColor);
        return new MapRaster(new DecodedImage(width, height, pixels),
            DaggerfallExteriorFrame.AutomapBounds(layout.Width, layout.Height));
    }

    /// <summary>
    ///     The composed automap's codes, one byte a pixel, row 0 north and column 0 west, 0 where a block does not resolve
    ///     (the verifier's code plane).
    /// </summary>
    /// <param name="level">The loaded exterior.</param>
    /// <returns>(64 x width) x (64 x height) bytes, row-major.</returns>
    public static byte[] CodePlane(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var size = DaggerfallExteriorFrame.AutomapSize;
        var width = level.Layout.Width * size;
        var height = level.Layout.Height * size;
        var plane = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                plane[y * width + x] = ValueAt(level, x, y) ?? 0;
            }
        }

        return plane;
    }

    /// <summary>
    ///     The composed automap in the game's palette indices (<see cref="GamePaletteIndex" />), 0 where nothing is drawn (the
    ///     verifier's index plane; index 0 is never drawn).
    /// </summary>
    /// <param name="level">The loaded exterior.</param>
    /// <returns>The plane, laid out as <see cref="CodePlane" />.</returns>
    public static byte[] GameIndexPlane(DaggerfallExteriorLevel level)
    {
        var plane = CodePlane(level);
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = GamePaletteIndex(plane[index]) ?? 0;
        }

        return plane;
    }

    /// <summary>
    ///     The composed automap in the game's colors (see the type remarks) as one straight-alpha raster over the grid's map
    ///     rectangle, one pixel per automap pixel, transparent where the game draws nothing or a block does not resolve.
    /// </summary>
    /// <param name="level">The loaded exterior, whose layout has at least one slot.</param>
    /// <param name="palette">PAL.RAW (<see cref="DaggerfallPalRaw.Parse" />).</param>
    /// <returns>The raster.</returns>
    public static MapRaster GameColorRaster(DaggerfallExteriorLevel level, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(palette);
        var size = DaggerfallExteriorFrame.AutomapSize;
        var width = level.Layout.Width * size;
        var height = level.Layout.Height * size;
        var pixels = new byte[width * height * VoxelLayerRasterizer.BytesPerPixel];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (ValueAt(level, x, y) is not { } code || GamePaletteIndex(code) is not { } index)
                {
                    continue;
                }

                var (red, green, blue, _) = palette.GetEntry(index);
                var offset = (y * width + x) * VoxelLayerRasterizer.BytesPerPixel;
                pixels[offset] = red;
                pixels[offset + 1] = green;
                pixels[offset + 2] = blue;
                pixels[offset + 3] = byte.MaxValue;
            }
        }

        return new MapRaster(new DecodedImage(width, height, pixels),
            DaggerfallExteriorFrame.AutomapBounds(level.Layout.Width, level.Layout.Height));
    }

    /// <summary>
    ///     What the game's town automap draws of one block, by <see cref="GameColorKey" />: the pixels of each color and those
    ///     it leaves undrawn, or why it draws none (the Inspection panel's key to the game-colors layer).
    /// </summary>
    /// <param name="level">The exterior the block belongs to.</param>
    /// <param name="block">The block.</param>
    /// <returns>The text.</returns>
    public static string DescribeGameColors(DaggerfallExteriorLevel level, DaggerfallExteriorBlock block)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(block);
        var culture = CultureInfo.InvariantCulture;
        if (!IsShownInGame(level.Location))
        {
            return string.Create(culture,
                $"none: FALL.EXE opens no town automap for location type {level.Location.HeaderByte105} (record header byte 105)");
        }

        if (block.Block is not { } parsed)
        {
            return "none: the block was not read";
        }

        var counts = new Dictionary<byte, int>();
        var undrawn = 0;
        foreach (var code in parsed.Block.AutoMap.Span)
        {
            if (GamePaletteIndex(code) is { } index)
            {
                counts[index] = counts.GetValueOrDefault(index) + 1;
            }
            else
            {
                undrawn++;
            }
        }

        var parts = GameColorKey.Where(key => counts.ContainsKey(key.PaletteIndex))
            .Select(key => string.Create(culture, $"{key.Label} (0x{key.PaletteIndex:X2}) {counts[key.PaletteIndex]:N0} px"));
        return string.Join(", ", parts.Append(string.Create(culture, $"{undrawn:N0} px not drawn")));
    }
}
