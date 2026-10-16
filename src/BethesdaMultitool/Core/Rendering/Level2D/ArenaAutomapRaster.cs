using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>
///     Draws an Arena level in the game's own automap colors (<see cref="ArenaAutomapColors" /> through
///     <see cref="ArenaAutomapPalette" />): the one rasterizer the world viewer's <c>arena.automap</c> layer
///     (<c>ArenaWorldMapBuilder</c>, one pixel a voxel) and <c>classic map export --colors automap</c> (<c>ArenaMapRenderer</c>,
///     3 pixels a voxel, the game's cell) draw with, so the two never disagree.
/// </summary>
/// <remarks>
///     North up and east right, as every Arena 2D map is drawn: image column x shows voxel column width - 1 - x, the game's
///     own automap orientation (0000:2F6D; <see cref="ArenaAutomapColors.IndexPlane" />). A cell the automap draws nothing
///     in is transparent (0, 0, 0, 0), so whatever lies under the layer shows through; the game shows its parchment there
///     (<see cref="ArenaAutomapPalette.ParchmentIndex" />). Every cell is drawn as a whole block of its color: at a uniform
///     seen value the game's smoothing pass changes no pixel (emulated, 45 windows).
/// </remarks>
internal static class ArenaAutomapRaster
{
    /// <summary>The pixels a voxel takes on the game's automap screen: a 3 x 3 cell (0000:2F6D).</summary>
    public const int GameScale = 3;

    /// <summary>Bytes per pixel in the buffers this class writes.</summary>
    public const int BytesPerPixel = 4;

    /// <summary>Expands an index plane to straight-alpha RGBA, each cell a square of its color.</summary>
    /// <param name="plane">
    ///     The cells, <paramref name="width" /> a row, in image order (<see cref="ArenaAutomapColors.IndexPlane" />).
    /// </param>
    /// <param name="width">Columns.</param>
    /// <param name="depth">Rows.</param>
    /// <param name="palette">The automap palette.</param>
    /// <param name="scale">Pixels a cell edge, at least 1.</param>
    /// <returns>The pixels, (width x scale) x (depth x scale), four bytes each.</returns>
    /// <exception cref="ArgumentException">The plane is not width x depth cells.</exception>
    public static byte[] Pixels(ReadOnlySpan<byte> plane, int width, int depth, ArenaAutomapPalette palette, int scale)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        if (plane.Length != width * depth)
        {
            throw new ArgumentException("The plane does not hold width x depth cells.", nameof(plane));
        }

        var outWidth = width * scale;
        var pixels = new byte[outWidth * depth * scale * BytesPerPixel];
        for (var row = 0; row < depth; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var value = plane[row * width + column];
                if (value == ArenaAutomapColors.Undrawn)
                {
                    continue;
                }

                var (red, green, blue) = palette.ColorOf(value);
                for (var dy = 0; dy < scale; dy++)
                {
                    var rowStart = ((row * scale + dy) * outWidth + column * scale) * BytesPerPixel;
                    for (var dx = 0; dx < scale; dx++)
                    {
                        var offset = rowStart + dx * BytesPerPixel;
                        pixels[offset] = red;
                        pixels[offset + 1] = green;
                        pixels[offset + 2] = blue;
                        pixels[offset + 3] = byte.MaxValue;
                    }
                }
            }
        }

        return pixels;
    }
}
