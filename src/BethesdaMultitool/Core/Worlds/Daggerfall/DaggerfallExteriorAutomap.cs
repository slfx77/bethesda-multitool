using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     A Daggerfall exterior's composed automap: every block's 64 x 64 automap (the RMB FLD header's automap, as
///     <see cref="DaggerfallRmbBlock.AutoMap" /> parses it) placed the way FALL.EXE composites it (<c>sub_888c2(col, h-1-row)</c>,
///     RE-30): block (column, row) into cell column column and cell row height - 1 - row counted from the top, the automap's
///     row 0 at the top (north) of its cell and column 0 at the west.
/// </summary>
/// <remarks>
///     <para>
///         <b>Colors are diagnostic, not the game's.</b> An automap pixel is a code (0, and on retail 1 to 24, 117, 250 and
///         251; 0 on 2,035,905 of the referenced blocks' pixels, receipt <c>exterior_census.json</c>), whose screen colors
///         live in tables of FALL.EXE that were not read; so each code takes the stable hue <c>classic block export</c>'s
///         automap PNG gives it (the golden-ratio walk of <see cref="VoxelLayerRasterizer.ColorFor" />, the same formula as
///         the CLI's <c>DaggerfallBlockRenderer</c>), code 0 the CLI's dark grey (16, 16, 16), one pixel per automap
///         pixel. A block BLOCKS.BSA does not resolve (never on retail) leaves its cell black. Measured but not used for
///         labels: at a sub-block's origin pixel the code is that sub-block's building type plus one on 7,169 of the 7,630
///         non-zero cases over the 920 blocks (receipt <c>automap_codes.json</c>), a hint that codes 1 to 24 are building
///         types; 250 and 251 are something else.
///     </para>
///     <para>
///         Placement measured against the sub-blocks the same blocks place (<c>exterior_census.json</c>): a sub-block's
///         stored (x, z) falls on a non-zero automap pixel at automap row z / 64 and column x / 64 on 413,085 of 444,230
///         placed sub-blocks, and on 204,106 with the automap's rows mirrored, so automap row 0 is the edge a sub-block's
///         z = 0 reaches, the north edge (Z0 - slot.z, sub_1E854).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorAutomap
{
    /// <summary>The color of automap code 0, as <c>classic block export</c> draws it.</summary>
    public static (byte R, byte G, byte B) EmptyColor { get; } = (16, 16, 16);

    /// <summary>The color of a cell whose block does not resolve.</summary>
    public static (byte R, byte G, byte B) MissingColor { get; } = (0, 0, 0);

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
}
