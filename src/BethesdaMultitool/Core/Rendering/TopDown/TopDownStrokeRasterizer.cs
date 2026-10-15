namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     Draws the CLI's strokes into a strip of a straight-alpha RGBA8 image (textured 2D maps design, section 10): a pixel
///     belongs to a stroke when its center lies within half the stroke's width of one of its segments (round caps and
///     joins), and a stroke is composited once over the pixels it covers, source over, in straight 8-bit alpha, rounded
///     half up.
/// </summary>
/// <remarks>
///     A strip rasterizes every segment whose stroke, round caps included, reaches its rows, so a stroke crossing a strip
///     boundary comes out exactly as in a one-strip render: coverage is a pure function of the pixel center and the
///     segments, never of the strip.
/// </remarks>
internal static class TopDownStrokeRasterizer
{
    /// <summary>
    ///     Composites one stroke (all its segments, each pixel once) over rows <paramref name="firstRow" /> to
    ///     <paramref name="firstRow" /> + <paramref name="rows" /> - 1 of an image <paramref name="width" /> pixels wide.
    /// </summary>
    /// <param name="strip">The strip's straight RGBA8 pixels, row-major, <paramref name="rows" /> rows.</param>
    /// <param name="width">The image's width in pixels.</param>
    /// <param name="firstRow">The image row the strip starts at.</param>
    /// <param name="rows">The strip's rows.</param>
    /// <param name="segments">The stroke's segments in the image's pixel coordinates (pixel (i, j)'s center at (i + 0.5, j + 0.5)).</param>
    /// <param name="strokeWidth">The stroke's width in pixels.</param>
    /// <param name="color">The stroke's straight color: red, green, blue and alpha bytes.</param>
    public static void Composite(Span<byte> strip, int width, int firstRow, int rows,
        IReadOnlyList<TopDownStrokeSegment> segments, double strokeWidth, (byte R, byte G, byte B, byte A) color)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        if (strip.Length < (long)width * rows * 4)
        {
            throw new ArgumentException("The strip holds fewer pixels than its rows.", nameof(strip));
        }

        if (rows == 0 || segments.Count == 0 || !(strokeWidth > 0))
        {
            return;
        }

        var radius = strokeWidth / 2;
        var covered = new bool[width * rows];
        var lastRow = firstRow + rows - 1;
        foreach (var segment in segments)
        {
            var top = Math.Min(segment.Y0, segment.Y1) - radius;
            var bottom = Math.Max(segment.Y0, segment.Y1) + radius;
            var left = Math.Min(segment.X0, segment.X1) - radius;
            var right = Math.Max(segment.X0, segment.X1) + radius;
            var rowStart = Math.Max(firstRow, Index(Math.Floor(top - 0.5)));
            var rowEnd = Math.Min(lastRow, Index(Math.Ceiling(bottom - 0.5)));
            var columnStart = Math.Max(0, Index(Math.Floor(left - 0.5)));
            var columnEnd = Math.Min(width - 1, Index(Math.Ceiling(right - 0.5)));
            for (var row = rowStart; row <= rowEnd; row++)
            {
                for (var column = columnStart; column <= columnEnd; column++)
                {
                    if (DistanceSquared(column + 0.5, row + 0.5, segment) <= radius * radius)
                    {
                        covered[(row - firstRow) * width + column] = true;
                    }
                }
            }
        }

        for (var pixel = 0; pixel < covered.Length; pixel++)
        {
            if (covered[pixel])
            {
                Over(strip.Slice(pixel * 4, 4), color);
            }
        }
    }

    /// <summary>
    ///     Source over in straight alpha: alpha out = sa + da (1 - sa), color out = (sc sa + dc da (1 - sa)) / alpha out,
    ///     each rounded half up to a byte.
    /// </summary>
    /// <param name="pixel">The destination pixel, straight RGBA8.</param>
    /// <param name="color">The source color, straight.</param>
    public static void Over(Span<byte> pixel, (byte R, byte G, byte B, byte A) color)
    {
        var sourceAlpha = color.A / 255.0;
        var destinationAlpha = pixel[3] / 255.0;
        var alpha = sourceAlpha + destinationAlpha * (1 - sourceAlpha);
        if (!(alpha > 0))
        {
            pixel.Clear();
            return;
        }

        var keep = destinationAlpha * (1 - sourceAlpha);
        pixel[0] = TopDownImage.RoundToByte((color.R * sourceAlpha + pixel[0] * keep) / alpha);
        pixel[1] = TopDownImage.RoundToByte((color.G * sourceAlpha + pixel[1] * keep) / alpha);
        pixel[2] = TopDownImage.RoundToByte((color.B * sourceAlpha + pixel[2] * keep) / alpha);
        pixel[3] = TopDownImage.RoundToByte(alpha * 255);
    }

    /// <summary>A pixel index from a whole-valued bound, clamped far inside the integer range.</summary>
    private static int Index(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        return (int)Math.Clamp(value, int.MinValue / 2.0, int.MaxValue / 2.0);
    }

    /// <summary>The squared distance from a point to a segment.</summary>
    private static double DistanceSquared(double x, double y, TopDownStrokeSegment segment)
    {
        var dx = segment.X1 - segment.X0;
        var dy = segment.Y1 - segment.Y0;
        var length = dx * dx + dy * dy;
        var along = length > 0 ? Math.Clamp(((x - segment.X0) * dx + (y - segment.Y0) * dy) / length, 0, 1) : 0;
        var nearestX = segment.X0 + along * dx - x;
        var nearestY = segment.Y0 + along * dy - y;
        return nearestX * nearestX + nearestY * nearestY;
    }
}

/// <summary>One straight stroke segment in an image's pixel coordinates.</summary>
/// <param name="X0">The first end's x.</param>
/// <param name="Y0">The first end's y.</param>
/// <param name="X1">The second end's x.</param>
/// <param name="Y1">The second end's y.</param>
internal readonly record struct TopDownStrokeSegment(double X0, double Y0, double X1, double Y1);
