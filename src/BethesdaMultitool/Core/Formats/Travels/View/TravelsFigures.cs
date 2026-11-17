using System.Collections.Immutable;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>A figure drawn alone: its pixels cropped to the opaque rectangle and that rectangle's place in the view area.</summary>
/// <param name="Rgba">The pixels, <paramref name="Width" /> x <paramref name="Height" /> x 4 bytes, row-major.</param>
/// <param name="Width">The rectangle's width in pixels.</param>
/// <param name="Height">The rectangle's height in pixels.</param>
/// <param name="Left">The view-area column of the rectangle's first column.</param>
/// <param name="Top">The view-area row of the rectangle's first row.</param>
/// <param name="ReachesPastView">
///     Whether a part's rectangle leaves the 176 x 156 view area, so that the view area cuts whatever of the part lies
///     outside, as the game's screen does; the pixels outside are not looked at, so a part whose outside pixels are all
///     transparent counts too (set by <see cref="TravelsFigures.Compose" />; false from
///     <see cref="TravelsFigures.Crop" />).
/// </param>
internal sealed record TravelsFigure(byte[] Rgba, int Width, int Height, int Left, int Top, bool ReachesPastView);

/// <summary>
///     Draws the parts of a Stormhold or Dawnstar object (a near monster, a person straight ahead) the way the view pass
///     draws them, on a caller's canvas or alone.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rule.</b> <see cref="DrawParts" /> is the part loop of <see cref="TravelsViewObjectPass.Draw" />, moved here
///         unchanged: a part's frame is <c>picture width / frame count</c> columns wide, starts at column
///         <c>frame x width</c> (its last column when mirrored), and is copied to the part's point, plus the whole
///         picture's width when the part is offset by it, with <see cref="TravelsPictureCopy.CopyColumns" />. The view
///         pass calls it, so the screen and a figure drawn alone come from the same lines.
///     </para>
///     <para>
///         <b>Alone.</b> <see cref="Compose" /> draws the parts on a transparent canvas the size of the game's view area
///         (176 x 156, <see cref="TravelsViewTable" />), so that a part past the view area is cut there as on the game's
///         screen, then crops to the pixels whose alpha is above 0 and keeps that rectangle's place in the view area.
///         Bounded by construction: the canvas is 176 x 156 x 4 bytes whatever the pictures are.
///     </para>
/// </remarks>
internal static class TravelsFigures
{
    /// <summary>Copies each part's frame onto a canvas, in order, as the view pass draws it (see the type remarks).</summary>
    /// <param name="canvas">The canvas: its width times its height RGBA pixels, row-major.</param>
    /// <param name="canvasWidth">The canvas width.</param>
    /// <param name="canvasHeight">The canvas height.</param>
    /// <param name="parts">The parts, in drawing order.</param>
    /// <param name="pictures">The pictures, holding every part's picture.</param>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    /// <exception cref="KeyNotFoundException">A part's picture was not read.</exception>
    public static void DrawParts(Span<byte> canvas, int canvasWidth, int canvasHeight,
        ImmutableArray<TravelsObjectPart> parts, TravelsObjectPictures pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        foreach (var part in parts)
        {
            var picture = pictures[part.Picture];
            var width = picture.Width / part.FrameCount;
            if (width <= 0)
            {
                // A clip zero columns wide shows nothing.
                continue;
            }

            var destination = part.X;
            if (part.OffsetByWidth)
            {
                destination += picture.Width;
            }

            var start = part.Frame * width;
            if (part.Mirrored)
            {
                start += width - 1;
            }

            TravelsPictureCopy.CopyColumns(canvas, canvasWidth, canvasHeight, picture, destination, width, part.Y, start,
                part.Mirrored);
        }
    }

    /// <summary>Draws the parts alone in the view area and crops them (see the type remarks).</summary>
    /// <param name="parts">The parts, in drawing order.</param>
    /// <param name="pictures">The pictures, holding every part's picture.</param>
    /// <returns>The figure, or null when no pixel of it inside the view area is opaque.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    /// <exception cref="KeyNotFoundException">A part's picture was not read.</exception>
    public static TravelsFigure? Compose(ImmutableArray<TravelsObjectPart> parts, TravelsObjectPictures pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var canvas = new byte[TravelsViewTable.Width * TravelsViewTable.Height * 4];
        DrawParts(canvas, TravelsViewTable.Width, TravelsViewTable.Height, parts, pictures);
        if (Crop(canvas, TravelsViewTable.Width, TravelsViewTable.Height) is not { } figure)
        {
            return null;
        }

        return figure with { ReachesPastView = ReachesPastView(parts, pictures) };
    }

    /// <summary>
    ///     Whether a part's rectangle (its point, plus the whole picture's width when offset by it; its frame's width
    ///     and the picture's height) leaves the 176 x 156 view area.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <param name="pictures">The pictures, holding every part's picture.</param>
    /// <returns>True when the view area cuts a part.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    /// <exception cref="KeyNotFoundException">A part's picture was not read.</exception>
    public static bool ReachesPastView(ImmutableArray<TravelsObjectPart> parts, TravelsObjectPictures pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        foreach (var part in parts)
        {
            var picture = pictures[part.Picture];
            var width = picture.Width / part.FrameCount;
            if (width <= 0)
            {
                continue;
            }

            var left = part.X;
            if (part.OffsetByWidth)
            {
                left += picture.Width;
            }

            if (left < 0 || part.Y < 0 || left + width > TravelsViewTable.Width ||
                part.Y + picture.Height > TravelsViewTable.Height)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Crops RGBA pixels to the rectangle of the pixels whose alpha is above 0.</summary>
    /// <param name="rgba">The pixels, row-major.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The rectangle and its place, <see cref="TravelsFigure.ReachesPastView" /> false; null when none is opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is 0 or less.</exception>
    /// <exception cref="ArgumentException">The pixels are not the size's byte count.</exception>
    public static TravelsFigure? Crop(ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var expected = (long)width * height * 4;
        if (rgba.Length != expected)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} picture holds {expected} RGBA bytes; {rgba.Length} were given."), nameof(rgba));
        }

        var left = width;
        var top = height;
        var right = -1;
        var bottom = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (rgba[4 * (y * width + x) + 3] == 0)
                {
                    continue;
                }

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }

        if (right < 0)
        {
            return null;
        }

        var croppedWidth = right - left + 1;
        var croppedHeight = bottom - top + 1;
        var cropped = new byte[croppedWidth * croppedHeight * 4];
        for (var row = 0; row < croppedHeight; row++)
        {
            rgba.Slice(4 * ((top + row) * width + left), 4 * croppedWidth)
                .CopyTo(cropped.AsSpan(4 * row * croppedWidth));
        }

        return new TravelsFigure(cropped, croppedWidth, croppedHeight, left, top, false);
    }
}
