// Scaling rules ported from JimmyPCTool / AweMultitool
// — src/AweMultitool/Core/Formats/Canvas/CanvasThumbnailer.cs.
//   Reshaped to take raw RGBA rather than that project's CanvasImage, so one scaler serves every
//   decoder here (DDS, classic palettized sprites, PNG). License texts are collected centrally in
//   THIRD_PARTY_LICENSES.

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One RGBA8 image: tightly packed, four bytes per pixel, no row padding.</summary>
internal readonly record struct RgbaThumbnail(int Width, int Height, byte[] Rgba);

/// <summary>
///     Scales a decoded image to fit a square gallery cell.
///     <para>
///         Two rules, each chosen for what these games actually ship. Small images scale up by a
///         WHOLE NUMBER only, because the classic catalogue is pixel art — Daggerfall's TEXTURE
///         records and Arena's IMG/CIF frames are often well under a cell, and any fractional or
///         filtered scale turns them to mush. Large images average down with the ALPHA AS A WEIGHT,
///         because palettized sources leave a key colour in RGB where they zero alpha, so an
///         unweighted average drags that colour into the visible edge and haloes every sprite.
///     </para>
/// </summary>
internal static class ThumbnailScaler
{
    /// <summary>Bytes per pixel in every buffer this class reads or writes.</summary>
    public const int BytesPerPixel = 4;

    /// <summary>
    ///     Scales an image so its longest side fits <paramref name="cellPixels" />. Returns the
    ///     input buffer unchanged when it already fits exactly or when an upscale would not reach a
    ///     whole factor, or when native-sized artwork was requested with allowUpscale false — callers must not assume
    ///     they own a fresh array.
    /// </summary>
    public static RgbaThumbnail Fit(RgbaThumbnail image, int cellPixels, bool allowUpscale = true)
    {
        ArgumentNullException.ThrowIfNull(image.Rgba);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(image.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(image.Height);

        var required = (long)image.Width * image.Height * BytesPerPixel;
        if (image.Rgba.Length < required)
        {
            throw new ArgumentException(
                $"A {image.Width}x{image.Height} RGBA image needs {required} bytes; got {image.Rgba.Length}.",
                nameof(image));
        }

        var longest = Math.Max(image.Width, image.Height);
        if (longest == cellPixels || (longest < cellPixels && !allowUpscale))
        {
            return image;
        }

        if (longest < cellPixels)
        {
            var factor = cellPixels / longest;
            return factor <= 1 ? image : UpscaleNearest(image, factor);
        }

        var (width, height) = ReducedSize(image.Width, image.Height, cellPixels);
        return DownscaleBox(image, width, height);
    }

    /// <summary>The output dimensions of a box reduction, also used when the source arrives in strips.</summary>
    internal static (int Width, int Height) ReducedSize(int width, int height, int cellPixels)
    {
        var scale = (double)cellPixels / Math.Max(width, height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>Replicates each pixel <paramref name="factor" /> times in both directions.</summary>
    private static RgbaThumbnail UpscaleNearest(RgbaThumbnail image, int factor)
    {
        var width = image.Width * factor;
        var height = image.Height * factor;
        var output = new byte[width * height * BytesPerPixel];

        for (var y = 0; y < height; y++)
        {
            var sourceRow = y / factor * image.Width * BytesPerPixel;
            var targetRow = y * width * BytesPerPixel;

            for (var x = 0; x < width; x++)
            {
                var source = sourceRow + x / factor * BytesPerPixel;
                var target = targetRow + x * BytesPerPixel;
                output[target] = image.Rgba[source];
                output[target + 1] = image.Rgba[source + 1];
                output[target + 2] = image.Rgba[source + 2];
                output[target + 3] = image.Rgba[source + 3];
            }
        }

        return new RgbaThumbnail(width, height, output);
    }

    /// <summary>Averages each destination pixel over its source box, weighting colour by alpha.</summary>
    private static RgbaThumbnail DownscaleBox(RgbaThumbnail image, int width, int height)
    {
        var output = new byte[width * height * BytesPerPixel];

        for (var y = 0; y < height; y++)
        {
            var sourceTop = y * image.Height / height;
            var sourceBottom = Math.Max(sourceTop + 1, (y + 1) * image.Height / height);

            for (var x = 0; x < width; x++)
            {
                var sourceLeft = x * image.Width / width;
                var sourceRight = Math.Max(sourceLeft + 1, (x + 1) * image.Width / width);

                var box = new PixelBox();
                for (var sourceY = sourceTop; sourceY < sourceBottom; sourceY++)
                {
                    var offset = (sourceY * image.Width + sourceLeft) * BytesPerPixel;
                    box.Add(image.Rgba.AsSpan(offset, (sourceRight - sourceLeft) * BytesPerPixel));
                }

                box.Write(output.AsSpan((y * width + x) * BytesPerPixel));
            }
        }

        return new RgbaThumbnail(width, height, output);
    }

    /// <summary>Accumulates one destination pixel over RGBA source rows, including partially transparent pixels.</summary>
    internal struct PixelBox
    {
        private long _red;
        private long _green;
        private long _blue;
        private long _alpha;
        private long _count;

        internal void Add(ReadOnlySpan<byte> row)
        {
            _count += row.Length / BytesPerPixel;
            for (var i = 0; i < row.Length; i += BytesPerPixel)
            {
                var alpha = row[i + 3];
                _red += row[i] * alpha;
                _green += row[i + 1] * alpha;
                _blue += row[i + 2] * alpha;
                _alpha += alpha;
            }
        }

        internal readonly void Write(Span<byte> target)
        {
            target[0] = _alpha > 0 ? (byte)(_red / _alpha) : (byte)0;
            target[1] = _alpha > 0 ? (byte)(_green / _alpha) : (byte)0;
            target[2] = _alpha > 0 ? (byte)(_blue / _alpha) : (byte)0;
            target[3] = (byte)(_alpha / _count);
        }
    }
}
