using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>A map, a cell of it and a facing (1 north, 2 east, 3 south, 4 west).</summary>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="X">The column, 0 the west.</param>
/// <param name="Y">The row, 0 the north.</param>
/// <param name="Facing">The facing, 1 to 4.</param>
internal readonly record struct TravelsScreenPlace(int MapId, int X, int Y, int Facing);

/// <summary>
///     Where a 3D eye stands in the game's terms (a map, a cell and the nearest of the four facings), and the
///     whole-number, point-sampled enlargement of the game's 176 x 156 view area that the game screen panel shows.
/// </summary>
/// <remarks>
///     <para>
///         <b>The cell.</b> The scene's frame puts layout cell (u, v) at world X 144 u to 144 (u + 1) and Z 144 v to
///         144 (v + 1) (<see cref="TravelsWorldFrame" />), so the eye's cell is (floor(X / 144), floor(Z / 144)),
///         whatever its height and wherever it stands inside the cell; an eye exactly on a line between two cells
///         belongs to the cell east or south of it. The cell belongs to the shown map when the map covers it, else to
///         the first map beyond a passage that covers it, taken in the order west, east, north, south: where the game's
///         step puts two maps beyond neighboring edges of the hub over the same cells, the game's own cell read past a
///         corner of the hub takes the x edge first (TRAVELS-3D S5 1.1), so the east or west map wins there.
///     </para>
///     <para>
///         <b>The facing.</b> The nearest of the four by the eye's horizontal direction only (its pitch does not
///         count): north (-Z) or south (+Z) when the Z part is at least as large as the X part, a tie going to north
///         or south, else east (+X) or west (-X); a direction with no horizontal part faces north.
///     </para>
///     <para>
///         <b>The picture.</b> The largest whole scale at which the 176-pixel width (and, for <see cref="Fit" />, the
///         156-pixel height) fits the available device
///         pixels, at most <see cref="MaximumFactor" />, each pixel repeated into a square of that side (no blending,
///         as the game copies its pictures pixel for pixel). Written from the clean-room specifications of the games'
///         view and edges (TRAVELS-3D S5, S6), themselves read from the games' classes with <c>javap</c> as a behavior
///         oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsScreenPlaces
{
    /// <summary>The largest scale offered: a picture of at most 2,816 x 2,496 pixels.</summary>
    public const int MaximumFactor = 16;

    // The order in which the maps beyond the passages claim a cell: the x edges first, as the game's cell read.
    private static readonly TravelsEdge[] SamplerOrder =
        [TravelsEdge.West, TravelsEdge.East, TravelsEdge.North, TravelsEdge.South];

    /// <summary>The map, cell and facing under an eye in a map's scene (see the type remarks), or null.</summary>
    /// <param name="shown">The map the scene shows.</param>
    /// <param name="neighbors">The maps the scene places beyond its passages.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction.</param>
    /// <returns>The place, or null when no map covers the eye's cell or the position is not finite.</returns>
    /// <exception cref="ArgumentNullException">The map, the list or a neighbor is null.</exception>
    public static TravelsScreenPlace? Locate(TravelsPlacedMap shown, IReadOnlyList<TravelsSceneNeighbor> neighbors,
        Vector3 eye, Vector3 forward)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(neighbors);
        foreach (var neighbor in neighbors)
        {
            ArgumentNullException.ThrowIfNull(neighbor, nameof(neighbors));
        }

        if (!float.IsFinite(eye.X) || !float.IsFinite(eye.Z))
        {
            return null;
        }

        var u = Math.Floor((double)eye.X / TravelsSceneUnits.CellUnits);
        var v = Math.Floor((double)eye.Z / TravelsSceneUnits.CellUnits);
        var facing = Facing(forward);
        if (Inside(u, v, shown.OriginX, shown.OriginY, shown.Size) is { } own)
        {
            return new TravelsScreenPlace(shown.Id, own.X, own.Y, facing);
        }

        foreach (var edge in SamplerOrder)
        {
            foreach (var neighbor in neighbors)
            {
                if (neighbor.Edge == edge &&
                    Inside(u, v, neighbor.OriginX, neighbor.OriginY, neighbor.Size) is { } cell)
                {
                    return new TravelsScreenPlace(neighbor.MapId, cell.X, cell.Y, facing);
                }
            }
        }

        return null;
    }

    /// <summary>The nearest of the four facings to a direction (see the type remarks).</summary>
    /// <param name="forward">The direction, any length.</param>
    /// <returns>1 north, 2 east, 3 south or 4 west.</returns>
    public static int Facing(Vector3 forward)
    {
        if (!float.IsFinite(forward.X) || !float.IsFinite(forward.Z))
        {
            return 1;
        }

        if (MathF.Abs(forward.Z) >= MathF.Abs(forward.X))
        {
            return forward.Z <= 0f ? 1 : 3;
        }

        return forward.X > 0f ? 2 : 4;
    }

    /// <summary>
    ///     The largest whole scale at which the view area's width fits (see the type remarks): 1 when either argument
    ///     is not finite or not positive, at most <see cref="MaximumFactor" />.
    /// </summary>
    /// <param name="availableWidth">The width available, in device-independent pixels.</param>
    /// <param name="rasterizationScale">The device pixels per device-independent pixel.</param>
    /// <returns>The scale, 1 to <see cref="MaximumFactor" />.</returns>
    public static int Factor(double availableWidth, double rasterizationScale)
    {
        if (!double.IsFinite(availableWidth) || !double.IsFinite(rasterizationScale) || availableWidth <= 0 ||
            rasterizationScale <= 0)
        {
            return 1;
        }

        // The small addition keeps an exact fit, such as 2 x 176 pixels at a fractional display scale, from rounding
        // down to the scale below.
        var fits = Math.Floor(availableWidth * rasterizationScale / TravelsViewTable.Width + 1e-9);
        return (int)Math.Clamp(fits, 1, MaximumFactor);
    }

    /// <summary>
    ///     The largest whole scale at which the 176 x 156 view area fits both a width and a height (see the type
    ///     remarks): 1 when any argument is not finite or not positive, at most <see cref="MaximumFactor" />.
    /// </summary>
    /// <param name="availableWidth">The width available, in device-independent pixels.</param>
    /// <param name="availableHeight">The height available, in device-independent pixels.</param>
    /// <param name="rasterizationScale">The device pixels per device-independent pixel.</param>
    /// <returns>The scale, 1 to <see cref="MaximumFactor" />.</returns>
    public static int Fit(double availableWidth, double availableHeight, double rasterizationScale)
    {
        if (!double.IsFinite(availableWidth) || !double.IsFinite(availableHeight) ||
            !double.IsFinite(rasterizationScale) || availableWidth <= 0 || availableHeight <= 0 ||
            rasterizationScale <= 0)
        {
            return 1;
        }

        // As in Factor: the small addition keeps an exact fit at a fractional display scale from rounding down.
        var across = Math.Floor(availableWidth * rasterizationScale / TravelsViewTable.Width + 1e-9);
        var down = Math.Floor(availableHeight * rasterizationScale / TravelsViewTable.Height + 1e-9);
        return (int)Math.Clamp(Math.Min(across, down), 1, MaximumFactor);
    }

    /// <summary>
    ///     Enlarges RGBA pixels by a whole factor, each pixel repeated into a factor x factor square (point sampling).
    /// </summary>
    /// <param name="rgba">The pixels, row-major, 4 bytes each.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="factor">The factor, 1 or more.</param>
    /// <returns>A new array of 4 x width x factor x height x factor bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The width or height is not positive, the factor is below 1, or the result would not fit an array.
    /// </exception>
    /// <exception cref="ArgumentException">The pixels are not 4 x width x height bytes.</exception>
    public static byte[] Scale(ReadOnlySpan<byte> rgba, int width, int height, int factor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(factor, 1);
        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException("The pixels are not 4 bytes for each of width x height pixels.",
                nameof(rgba));
        }

        var rowBytes = 4L * width * factor;
        var length = rowBytes * height * factor;
        if (length > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor,
                "The enlarged picture would not fit an array.");
        }

        var output = new byte[length];
        var row = (int)rowBytes;
        for (var y = 0; y < height; y++)
        {
            var first = output.AsSpan((int)((long)y * factor * row), row);
            var source = rgba.Slice(4 * y * width, 4 * width);
            for (var x = 0; x < width; x++)
            {
                var pixel = source.Slice(4 * x, 4);
                for (var repeat = 0; repeat < factor; repeat++)
                {
                    pixel.CopyTo(first.Slice(4 * (x * factor + repeat), 4));
                }
            }

            for (var repeat = 1; repeat < factor; repeat++)
            {
                first.CopyTo(output.AsSpan((int)(((long)y * factor + repeat) * row), row));
            }
        }

        return output;
    }

    /// <summary>A layout cell's cell in a square map at an origin, or null when the map does not cover it.</summary>
    /// <param name="u">The layout column.</param>
    /// <param name="v">The layout row.</param>
    /// <param name="originX">The map's layout column of its cell (0, 0).</param>
    /// <param name="originY">The map's layout row of its cell (0, 0).</param>
    /// <param name="size">The map's cells along each side.</param>
    /// <returns>The map's cell, or null.</returns>
    private static (int X, int Y)? Inside(double u, double v, int originX, int originY, int size)
    {
        var x = u - originX;
        var y = v - originY;
        if (x < 0 || y < 0 || x >= size || y >= size)
        {
            return null;
        }

        return ((int)x, (int)y);
    }
}
