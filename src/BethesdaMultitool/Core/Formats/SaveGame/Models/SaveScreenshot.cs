using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>The picture a save carries, top row first, three bytes (red, green, blue) for each pixel.</summary>
public sealed record SaveScreenshot(int Width, int Height, byte[] Rgb)
{
    /// <summary>How many rows from the top are the saved picture; in a damaged save the rows after them are black.</summary>
    public int IntactRows { get; init; } = Height;

    /// <summary>Copies the picture the header points at, or gives null when there is no whole RGB picture.</summary>
    internal static SaveScreenshot? Read(ReadOnlySpan<byte> payload, SaveFileHeader header, SaveDamage? damage = null)
    {
        var size = (long)header.ScreenshotWidth * header.ScreenshotHeight * 3;
        if (size == 0 || size != header.ScreenshotDataSize || header.ScreenshotDataOffset + size > payload.Length)
        {
            return null;
        }

        var (start, stride) = (header.ScreenshotDataOffset, (int)header.ScreenshotWidth * 3);
        var whole = damage == null ? size : Math.Min(size, damage.IntactEnd(start) - start);
        var rows = (int)(whole / stride);
        if (rows == 0)
        {
            return null;
        }

        var rgb = new byte[size];
        payload.Slice(start, rows * stride).CopyTo(rgb);
        return new SaveScreenshot((int)header.ScreenshotWidth, (int)header.ScreenshotHeight, rgb) { IntactRows = rows };
    }

    /// <summary>
    ///     A picture of palette indices drawn through <paramref name="palette" /> (its alpha is not kept): row
    ///     <c>y</c> starts at <c>y * stride</c>, so a picture can show the top-left part of a wider stored one.
    /// </summary>
    internal static SaveScreenshot FromIndices(int width, int height, ReadOnlySpan<byte> indices, int stride,
        Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width);
        if (height > 0 && (long)(height - 1) * stride + width > indices.Length)
        {
            throw new ArgumentException(
                $"{indices.Length} indices cannot hold {height} rows of {width} at a stride of {stride}.",
                nameof(indices));
        }

        var colors = palette.Rgba;
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = indices[y * stride + x] * 4;
                var at = (y * width + x) * 3;
                rgb[at] = colors[color];
                rgb[at + 1] = colors[color + 1];
                rgb[at + 2] = colors[color + 2];
            }
        }

        return new SaveScreenshot(width, height, rgb);
    }

    /// <summary>A picture from opaque 8-bit RGBA rows, top row first (the alpha is not kept).</summary>
    internal static SaveScreenshot FromRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException($"{rgba.Length} bytes are not {width} x {height} RGBA pixels.", nameof(rgba));
        }

        var rgb = new byte[width * height * 3];
        for (int from = 0, to = 0; to < rgb.Length; from += 4, to += 3)
        {
            rgb[to] = rgba[from];
            rgb[to + 1] = rgba[from + 1];
            rgb[to + 2] = rgba[from + 2];
        }

        return new SaveScreenshot(width, height, rgb);
    }
}
