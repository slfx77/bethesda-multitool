using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     The resolution ladder of a top view: a finest level at a fixed density, each next level at half of it, the tile rule,
///     and the scale rule of the CLI (textured 2D maps design, sections 4.1, 4.4 and 10).
/// </summary>
/// <remarks>
///     <para>
///         Pixel (i, j) of level k covers the map square from the ladder's origin plus (i, j) / d_k to plus (i + 1, j + 1) /
///         d_k, where d_k is the finest density over 2^k, and samples the map point at its center; row 0 is the smallest map
///         y, as every map raster is placed. Level k's pixel (i, j) is the 2 x 2 reduction of level (k - 1)'s pixels (2i, 2j)
///         to (2i + 1, 2j + 1) (<see cref="TopDownImage.Reduce" />), so the grids of every level share the origin.
///     </para>
///     <para>
///         Tiles are <see cref="MaximumTilePixels" /> pixels square, or the next power of two at or above a level's longer
///         side when that is smaller, from the origin, so a coarser tile covers exactly 2 x 2 tiles of the level below and,
///         for a cell-aligned ladder (<see cref="ForCells" />), tile edges fall on cell edges at every level.
///     </para>
///     <para>
///         <b>Bounded reduction</b> (bos-map-layers, design 3.A.4). A surface set whose options bound the reductions
///         (<see cref="TopDownBuildOptions.MaximumReductionSteps" /> = s) keeps this definition for levels 0 to s and makes
///         a level k above s the 2^s box reduction of level k - s sampled directly at its own density, so the grids still
///         share the origin and the tile rule, but such a level is no longer the 2^k reduction of level 0 (a stated
///         approximation of the adapter that sets it). An extent that is not a cell grid takes <see cref="ForExtent" />.
///     </para>
/// </remarks>
internal sealed class TopDownLevelLadder
{
    /// <summary>The side of a tile: 512 pixels, 1 MiB of RGBA.</summary>
    public const int MaximumTilePixels = 512;

    /// <summary>The CLI's automatic raster's largest density: 64 pixels a cell (M2D-10).</summary>
    public const int MaximumAutomaticCellPixels = 64;

    /// <summary>The CLI's automatic scale keeps the longer side at most this many pixels (M2D-10).</summary>
    public const int CliMaximumSidePixels = 4096;

    /// <summary>Creates a ladder.</summary>
    /// <param name="origin">The map point of the pixel grid's corner (pixel (0, 0)'s smallest x and y).</param>
    /// <param name="finestPixelsPerUnit">Level 0's density in pixels per map unit.</param>
    /// <param name="levelCount">How many levels, at least 1.</param>
    /// <param name="width">The extent's width in map units, from the origin.</param>
    /// <param name="height">The extent's height in map units, from the origin.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite and positive, or the level count is below 1.</exception>
    public TopDownLevelLadder(MapPoint origin, double finestPixelsPerUnit, int levelCount, double width, double height)
    {
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(origin), "The ladder's origin must be finite.");
        }

        if (!(finestPixelsPerUnit > 0) || !double.IsFinite(finestPixelsPerUnit))
        {
            throw new ArgumentOutOfRangeException(nameof(finestPixelsPerUnit));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(levelCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(levelCount, 24);
        if (!(width > 0) || !double.IsFinite(width))
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (!(height > 0) || !double.IsFinite(height))
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        Origin = origin;
        FinestPixelsPerUnit = finestPixelsPerUnit;
        LevelCount = levelCount;
        Width = width;
        Height = height;
    }

    /// <summary>The map point of pixel (0, 0)'s corner at every level.</summary>
    public MapPoint Origin { get; }

    /// <summary>Level 0's density, pixels per map unit.</summary>
    public double FinestPixelsPerUnit { get; }

    /// <summary>How many levels the ladder holds.</summary>
    public int LevelCount { get; }

    /// <summary>The extent's width in map units.</summary>
    public double Width { get; }

    /// <summary>The extent's height in map units.</summary>
    public double Height { get; }

    /// <summary>The map rectangle the ladder covers.</summary>
    public MapRectangle Bounds => new(Origin.X, Origin.Y, Width, Height);

    /// <summary>
    ///     The ladder of a grid of square cells, from the grid's corner: <paramref name="finestPixelsPerCell" /> pixels a cell
    ///     at level 0 and each next level half of it, down to one pixel a cell.
    /// </summary>
    /// <param name="origin">The grid's corner.</param>
    /// <param name="cellSize">A cell's side in map units.</param>
    /// <param name="columns">The grid's columns.</param>
    /// <param name="rows">The grid's rows.</param>
    /// <param name="finestPixelsPerCell">Level 0's pixels a cell, a power of two.</param>
    /// <returns>The ladder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is not positive or the density is not a power of two.</exception>
    public static TopDownLevelLadder ForCells(MapPoint origin, double cellSize, int columns, int rows,
        int finestPixelsPerCell)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        if (!IsPowerOfTwo(finestPixelsPerCell))
        {
            throw new ArgumentOutOfRangeException(nameof(finestPixelsPerCell), finestPixelsPerCell,
                "A cell ladder's finest density is a power of two pixels a cell.");
        }

        return new TopDownLevelLadder(origin, finestPixelsPerCell / cellSize,
            BitOperations.Log2((uint)finestPixelsPerCell) + 1, cellSize * columns, cellSize * rows);
    }

    /// <summary>
    ///     The ladder of a map rectangle at a finest density (bos-map-layers, design 3.A.4): the rectangle's corner as the
    ///     origin, its width and height as the extent, and the fewest levels whose coarsest one fits one tile, 1 +
    ///     ceil(log2(longer side in level-0 pixels / <see cref="MaximumTilePixels" />)), at least 1 and at most 24.
    /// </summary>
    /// <param name="bounds">The rectangle, finite, of positive width and height.</param>
    /// <param name="finestPixelsPerUnit">Level 0's density in pixels per map unit.</param>
    /// <returns>The ladder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite and positive, or more than 24 levels are needed.</exception>
    public static TopDownLevelLadder ForExtent(MapRectangle bounds, double finestPixelsPerUnit)
    {
        if (!(finestPixelsPerUnit > 0) || !double.IsFinite(finestPixelsPerUnit))
        {
            throw new ArgumentOutOfRangeException(nameof(finestPixelsPerUnit));
        }

        if (!(bounds.Width > 0) || !(bounds.Height > 0) || !double.IsFinite(bounds.Width) ||
            !double.IsFinite(bounds.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "A ladder's extent has a positive width and height.");
        }

        var longer = (long)Pixels(Math.Max(bounds.Width, bounds.Height), finestPixelsPerUnit);
        var levels = 1;
        while (longer > (long)MaximumTilePixels << (levels - 1))
        {
            levels++;
        }

        return new TopDownLevelLadder(new MapPoint(bounds.X, bounds.Y), finestPixelsPerUnit, levels, bounds.Width,
            bounds.Height);
    }

    /// <summary>Level <paramref name="level" />'s density in pixels per map unit.</summary>
    /// <param name="level">The level, 0 to <see cref="LevelCount" /> - 1.</param>
    /// <returns>The density.</returns>
    public double PixelsPerUnit(int level)
    {
        RequireLevel(level);
        return FinestPixelsPerUnit / (1L << level);
    }

    /// <summary>A level's width in pixels: the extent's width at its density, rounded up.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The width.</returns>
    public int PixelWidth(int level)
    {
        return Pixels(Width, PixelsPerUnit(level));
    }

    /// <summary>A level's height in pixels.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The height.</returns>
    public int PixelHeight(int level)
    {
        return Pixels(Height, PixelsPerUnit(level));
    }

    /// <summary>
    ///     A level's tile side: <see cref="MaximumTilePixels" />, or the next power of two at or above the level's longer side
    ///     when that is smaller.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>The side in pixels.</returns>
    public int TilePixels(int level)
    {
        var longer = Math.Max(PixelWidth(level), PixelHeight(level));
        return (int)Math.Min(MaximumTilePixels, BitOperations.RoundUpToPowerOf2((uint)longer));
    }

    /// <summary>A level's tile columns.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The count.</returns>
    public int TileColumns(int level)
    {
        var tile = TilePixels(level);
        return (PixelWidth(level) + tile - 1) / tile;
    }

    /// <summary>A level's tile rows.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The count.</returns>
    public int TileRows(int level)
    {
        var tile = TilePixels(level);
        return (PixelHeight(level) + tile - 1) / tile;
    }

    /// <summary>The map point a level's pixel samples: its center.</summary>
    /// <param name="level">The level.</param>
    /// <param name="x">The pixel column from the origin.</param>
    /// <param name="y">The pixel row from the origin.</param>
    /// <returns>The map point.</returns>
    public MapPoint PixelCenter(int level, int x, int y)
    {
        var density = PixelsPerUnit(level);
        return new MapPoint(Origin.X + (x + 0.5) / density, Origin.Y + (y + 0.5) / density);
    }

    /// <summary>
    ///     The largest power of two pixels a cell, at most <paramref name="maximumCellPixels" />, that keeps the longer side
    ///     at most <paramref name="maximumSidePixels" />; at least 1. The CLI's automatic scale (64 up to 64 cells, 32 up to
    ///     128 within 4,096 pixels, M2D-10) with explicit limits supplied by the caller.
    /// </summary>
    /// <param name="longerSideCells">The level's longer side in cells.</param>
    /// <param name="maximumCellPixels">The largest density, a power of two.</param>
    /// <param name="maximumSidePixels">The largest side in pixels.</param>
    /// <returns>The density in pixels a cell.</returns>
    public static int LargestCellPixels(int longerSideCells, int maximumCellPixels, int maximumSidePixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(longerSideCells);
        if (!IsPowerOfTwo(maximumCellPixels))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCellPixels), maximumCellPixels,
                "The largest density is a power of two.");
        }

        var pixels = maximumCellPixels;
        while (pixels > 1 && (long)pixels * longerSideCells > maximumSidePixels)
        {
            pixels /= 2;
        }

        return pixels;
    }

    /// <summary>Whether a value is a positive power of two.</summary>
    /// <param name="value">The value.</param>
    /// <returns>True for 1, 2, 4 and so on.</returns>
    public static bool IsPowerOfTwo(int value)
    {
        return value > 0 && (value & (value - 1)) == 0;
    }

    /// <summary>The pixels a length covers at a density, rounded up, ignoring a remainder below 1e-9 of a pixel.</summary>
    private static int Pixels(double length, double density)
    {
        var pixels = Math.Ceiling(length * density - 1e-9);
        if (pixels > int.MaxValue / 8)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"A top-view level of {pixels} pixels is beyond what one level can address."));
        }

        return Math.Max(1, (int)pixels);
    }

    private void RequireLevel(int level)
    {
        if (level < 0 || level >= LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                string.Create(CultureInfo.InvariantCulture, $"The ladder holds levels 0 to {LevelCount - 1}."));
        }
    }
}
