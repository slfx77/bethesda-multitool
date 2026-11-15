using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     The one drawing operation of the Stormhold and Dawnstar view area: a run of picture columns copied into a canvas,
///     clipped to those screen columns, transparent pixels left out, optionally read right to left.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rule.</b> Screen column <c>destinationX + k</c> shows picture column <c>sourceStart + k</c>, or
///         <c>sourceStart - k</c> when mirrored, with picture row <c>y - top</c> at screen row y. A screen column outside
///         the canvas, a picture column or row outside the picture and a transparent pixel copy nothing; every other
///         pixel is copied as stored, never scaled, blended or recolored (TRAVELS-3D S6 7.1, 7.2).
///     </para>
///     <para>
///         <b>Uses.</b> The floor copies are 36 columns from column 0 at row 0, read left to right; every wall and gate
///         piece is 18 columns. The mirrored read is Stormhold's flipped draw of its left side walls, mirrored about the
///         picture (the phone's flip is taken to work so, TRAVELS-3D S6 Open 9). A start at or past the picture's width
///         copies nothing, which is how a Dawnstar side gate draws nothing (S6 8 item 5).
///     </para>
/// </remarks>
internal static class TravelsPictureCopy
{
    /// <summary>Copies columns of a picture into a canvas (see the type remarks).</summary>
    /// <param name="canvas">The canvas: its width times its height RGBA pixels, row-major.</param>
    /// <param name="canvasWidth">The canvas width.</param>
    /// <param name="canvasHeight">The canvas height.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="destinationX">The first screen column of the run; may lie outside the canvas.</param>
    /// <param name="columns">The columns of the run, which is also the clip's width.</param>
    /// <param name="top">The screen row the picture's row 0 lands on.</param>
    /// <param name="sourceStart">The picture column the run's first screen column shows.</param>
    /// <param name="mirrored">Whether the run reads the picture columns right to left.</param>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size or the column count is 0 or less.</exception>
    /// <exception cref="ArgumentException">The canvas is not the size's byte count.</exception>
    public static void CopyColumns(Span<byte> canvas, int canvasWidth, int canvasHeight, TravelsPicture picture,
        int destinationX, int columns, int top, int sourceStart, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(canvasWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(canvasHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        var expected = (long)canvasWidth * canvasHeight * 4;
        if (canvas.Length != expected)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {canvasWidth} x {canvasHeight} canvas holds {expected} bytes; {canvas.Length} were given."),
                nameof(canvas));
        }

        var source = picture.Rgba;
        for (var k = 0; k < columns; k++)
        {
            var screenX = destinationX + k;
            if (screenX < 0 || screenX >= canvasWidth)
            {
                continue;
            }

            var u = sourceStart + k;
            if (mirrored)
            {
                u = sourceStart - k;
            }

            if (u < 0 || u >= picture.Width)
            {
                continue;
            }

            for (var screenY = 0; screenY < canvasHeight; screenY++)
            {
                var v = screenY - top;
                if (v < 0 || v >= picture.Height || picture.IsTransparent(u, v))
                {
                    continue;
                }

                var from = 4 * (v * picture.Width + u);
                var to = 4 * (screenY * canvasWidth + screenX);
                source.Slice(from, 4).CopyTo(canvas.Slice(to, 4));
            }
        }
    }
}
