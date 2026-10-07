namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Where every frame of a multi-frame picture goes when the preview shows them all at once: a grid of equal
///     cells, each as wide as the widest frame and as tall as the tallest, with a transparent gutter between
///     neighboring cells and none around the outside. Frames fill the grid in reading order.
///     <para>
///         <see cref="ForViewport" /> chooses the column count for one viewport, so the grid flows again when the
///         preview pane is resized. Among the arrangements that keep every frame visible, it takes the one the
///         preview can magnify by the largest WHOLE factor (pixel art is enlarged by whole pixels only), then the
///         one with the larger exact fit, then the one with fewer rows. When no arrangement fits at one source
///         pixel per device pixel, it takes as many columns as fit the viewport width at that size and lets the
///         rows continue below, so an actual-size view scrolls vertically only.
///     </para>
///     <para>
///         Frames carry no placement offsets (<see cref="AssetImageFrame" /> has none), so
///         <see cref="FrameOrigin" /> centers each frame in its cell, rounding toward the top-left.
///     </para>
/// </summary>
/// <param name="FrameCount">How many frames the grid places.</param>
/// <param name="CellWidth">The widest frame's width in pixels.</param>
/// <param name="CellHeight">The tallest frame's height in pixels.</param>
/// <param name="Columns">Cells per row.</param>
/// <param name="Rows">Rows of cells; only the last row can have empty cells.</param>
/// <param name="Gutter">Transparent pixels between neighboring cells.</param>
/// <param name="WholeScale">
///     The largest whole magnification at which the entire sheet fits the viewport it was laid out for, or zero
///     when it does not fit at 1:1 or the viewport had not been measured.
/// </param>
internal sealed record SpriteSheetLayout(
    int FrameCount, int CellWidth, int CellHeight, int Columns, int Rows, int Gutter, int WholeScale)
{
    /// <summary>The most pixels a sheet may hold: the same ceiling a single preview frame has.</summary>
    internal const long MaximumPixels = AssetImagePreviewSource.MaximumFramePixels;

    /// <summary>The sheet's width in pixels.</summary>
    internal int Width => checked((Columns * CellWidth) + ((Columns - 1) * Gutter));

    /// <summary>The sheet's height in pixels.</summary>
    internal int Height => checked((Rows * CellHeight) + ((Rows - 1) * Gutter));

    /// <summary>Lays the frames out for one viewport, or declines a sheet above <paramref name="maximumPixels" />.</summary>
    /// <param name="frameSizes">Every frame's stored width and height in pixels, in frame order; at least one.</param>
    /// <param name="viewportWidth">
    ///     The viewport width in DEVICE pixels, the unit the preview fits pictures in. Zero, negative or
    ///     non-finite means not measured yet; the grid is then near-square.
    /// </param>
    /// <param name="viewportHeight">The viewport height in device pixels, with the same rule.</param>
    /// <param name="gutter">Transparent pixels between neighboring cells; zero or more.</param>
    /// <param name="maximumPixels">The most pixels the sheet may hold.</param>
    /// <returns>The layout, or null when the sheet would hold more than <paramref name="maximumPixels" /> pixels.</returns>
    /// <exception cref="ArgumentException">There are no frames, or a frame has no width or height.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The gutter is negative or the pixel ceiling is not positive.</exception>
    internal static SpriteSheetLayout? ForViewport(IReadOnlyList<(int Width, int Height)> frameSizes,
        double viewportWidth, double viewportHeight, int gutter, long maximumPixels = MaximumPixels)
    {
        ArgumentNullException.ThrowIfNull(frameSizes);
        ArgumentOutOfRangeException.ThrowIfNegative(gutter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumPixels);
        if (frameSizes.Count == 0)
        {
            throw new ArgumentException("A sprite sheet needs at least one frame.", nameof(frameSizes));
        }

        var cellWidth = 0;
        var cellHeight = 0;
        foreach (var (width, height) in frameSizes)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentException("Every frame needs a positive width and height.", nameof(frameSizes));
            }

            cellWidth = Math.Max(cellWidth, width);
            cellHeight = Math.Max(cellHeight, height);
        }

        var count = frameSizes.Count;
        var (columns, wholeScale) = ChooseColumns(count, cellWidth, cellHeight, gutter, viewportWidth, viewportHeight);
        var rows = (count + columns - 1) / columns;
        var sheetWidth = ((long)columns * cellWidth) + ((long)(columns - 1) * gutter);
        var sheetHeight = ((long)rows * cellHeight) + ((long)(rows - 1) * gutter);
        if (sheetWidth > int.MaxValue || sheetHeight > int.MaxValue || sheetWidth * sheetHeight > maximumPixels)
        {
            return null;
        }

        return new SpriteSheetLayout(count, cellWidth, cellHeight, columns, rows, gutter, wholeScale);
    }

    /// <summary>The top-left pixel of a frame's cell.</summary>
    /// <param name="index">The zero-based frame index; frames fill rows left to right, then the next row.</param>
    /// <returns>The cell's left and top edges in sheet pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not one of the layout's frames.</exception>
    internal (int X, int Y) CellOrigin(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, FrameCount);
        var column = index % Columns;
        var row = index / Columns;
        return (checked(column * (CellWidth + Gutter)), checked(row * (CellHeight + Gutter)));
    }

    /// <summary>The top-left pixel at which a frame is drawn: centered in its cell, rounding toward the top-left.</summary>
    /// <param name="index">The zero-based frame index.</param>
    /// <param name="frameWidth">The frame's width, at most <see cref="CellWidth" />.</param>
    /// <param name="frameHeight">The frame's height, at most <see cref="CellHeight" />.</param>
    /// <returns>The frame's left and top edges in sheet pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is out of range or the frame does not fit its cell.</exception>
    internal (int X, int Y) FrameOrigin(int index, int frameWidth, int frameHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameWidth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameWidth, CellWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameHeight);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameHeight, CellHeight);
        var (x, y) = CellOrigin(index);
        return (x + ((CellWidth - frameWidth) / 2), y + ((CellHeight - frameHeight) / 2));
    }

    /// <summary>Picks the column count and the whole scale it allows, by the rules in the type summary.</summary>
    /// <param name="count">The number of frames, at least one.</param>
    /// <param name="cellWidth">The cell width in pixels.</param>
    /// <param name="cellHeight">The cell height in pixels.</param>
    /// <param name="gutter">The gutter in pixels.</param>
    /// <param name="viewportWidth">The viewport width in device pixels.</param>
    /// <param name="viewportHeight">The viewport height in device pixels.</param>
    /// <returns>The columns, and the whole scale that fits (zero when none does or the viewport is unmeasured).</returns>
    private static (int Columns, int WholeScale) ChooseColumns(int count, int cellWidth, int cellHeight, int gutter,
        double viewportWidth, double viewportHeight)
    {
        if (!(double.IsFinite(viewportWidth) && viewportWidth > 0 && double.IsFinite(viewportHeight) &&
              viewportHeight > 0))
        {
            // Not measured yet: a near-square grid until the first real size arrives.
            return ((int)Math.Ceiling(Math.Sqrt(count)), 0);
        }

        var bestColumns = count;
        var bestWhole = -1;
        var bestFit = 0d;
        for (var rows = 1; rows <= count; rows++)
        {
            var columns = (count + rows - 1) / rows;
            // The same column count with fewer rows was already tried; it is the same grid with a shorter sheet.
            if ((count + columns - 1) / columns != rows)
            {
                continue;
            }

            var fit = Math.Min(viewportWidth / Extent(columns, cellWidth, gutter),
                viewportHeight / Extent(rows, cellHeight, gutter));
            var whole = fit >= int.MaxValue ? int.MaxValue : (int)Math.Floor(fit);
            // Strictly better only, so a tie keeps the earlier candidate, which has fewer rows.
            if (whole > bestWhole || (whole == bestWhole && fit > bestFit))
            {
                bestColumns = columns;
                bestWhole = whole;
                bestFit = fit;
            }
        }

        if (bestWhole >= 1)
        {
            return (bestColumns, bestWhole);
        }

        // Nothing fits at 1:1: fill the width at that size and let the rows run below.
        var fitting = Math.Floor((viewportWidth + gutter) / ((double)cellWidth + gutter));
        return ((int)Math.Clamp(fitting, 1, count), 0);
    }

    /// <summary>The length of a run of cells with gutters between them.</summary>
    /// <param name="cells">The number of cells, at least one.</param>
    /// <param name="cell">One cell's length in pixels.</param>
    /// <param name="gutter">The gutter in pixels.</param>
    /// <returns>The run's length in pixels.</returns>
    private static double Extent(int cells, int cell, int gutter) => ((double)cells * cell) + ((double)(cells - 1) * gutter);
}
