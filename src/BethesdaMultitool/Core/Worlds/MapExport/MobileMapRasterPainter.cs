using System.Globalization;
using ImageMagick;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>Places borrowed raster pixels without changing their orientation or declared alpha representation.</summary>
internal static class MobileMapRasterPainter
{
    /// <summary>Snaps whole-image edges like the native view, clips before allocation and composites source-over.</summary>
    internal static void Draw(MagickImage canvas, MapRaster raster, MapViewportState view, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var first = view.ToScreen(new MapPoint(raster.Bounds.X, raster.Bounds.Y));
        var last = view.ToScreen(new MapPoint(raster.Bounds.Right, raster.Bounds.Bottom));
        var left = Math.Floor(first.X + .5);
        var top = Math.Floor(first.Y + .5);
        var right = Math.Floor(last.X + .5);
        var bottom = Math.Floor(last.Y + .5);
        var fullWidth = right - left;
        var fullHeight = bottom - top;
        if (!double.IsFinite(fullWidth) || !double.IsFinite(fullHeight))
            throw new InvalidDataException("A map raster's projected extent is not finite.");
        if (fullWidth <= 0 || fullHeight <= 0 || right <= 0 || bottom <= 0 ||
            left >= view.ViewportWidth || top >= view.ViewportHeight) return;
        var x = (int)Math.Max(0, left);
        var y = (int)Math.Max(0, top);
        var width = (int)Math.Min(view.ViewportWidth, right) - x;
        var height = (int)Math.Min(view.ViewportHeight, bottom) - y;
        var mode = MapRasterSampling.Choose(raster.Image.Width / raster.Bounds.Width,
            raster.Image.Height / raster.Bounds.Height, view.Scale, false, MapRasterDrawKind.Placed);
        using var image = new MagickImage();
        image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
        if (mode == MapRasterInterpolation.NearestNeighbor)
        {
            var output = new byte[checked(width * height * 4)];
            var input = raster.Image.Pixels.Span;
            for (var row = 0; row < height; row++)
            {
                token.ThrowIfCancellationRequested();
                var sourceY = (int)Math.Clamp(Math.Floor((y + row + .5 - top) / fullHeight * raster.Image.Height),
                    0, raster.Image.Height - 1);
                for (var column = 0; column < width; column++)
                {
                    var sourceX = (int)Math.Clamp(Math.Floor((x + column + .5 - left) / fullWidth * raster.Image.Width),
                        0, raster.Image.Width - 1);
                    var pixel = output.AsSpan((row * width + column) * 4, 4);
                    input.Slice((sourceY * raster.Image.Width + sourceX) * 4, 4).CopyTo(pixel);
                    Straighten(pixel, raster.Alpha);
                }
            }

            image.ReadPixels(output, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGBA));
        }
        else
        {
            var input = raster.Image.Pixels.ToArray();
            for (var offset = 0; offset < input.Length; offset += 4)
            {
                if ((offset & 16383) == 0) token.ThrowIfCancellationRequested();
                Straighten(input.AsSpan(offset, 4), raster.Alpha);
            }

            image.ReadPixels(input, new PixelReadSettings((uint)raster.Image.Width, (uint)raster.Image.Height,
                StorageType.Char, PixelMapping.RGBA));
            // The native HQ-cubic/anisotropic kernels are device-specific. Use Magick's antialiased cubic reduction,
            // retaining the same footprint and alpha. The fixed output viewport prevents huge zoom allocations.
            image.FilterType = FilterType.Cubic;
            image.VirtualPixelMethod = VirtualPixelMethod.Edge;
            image.SetArtifact("distort:viewport", string.Create(CultureInfo.InvariantCulture, $"{width}x{height}+0+0"));
            image.Distort(DistortMethod.AffineProjection,
                [fullWidth / raster.Image.Width, 0, 0, fullHeight / raster.Image.Height, left - x, top - y]);
            image.ResetPage();
            if (image.Width != width || image.Height != height)
                throw new InvalidDataException("The raster reduction did not retain its bounded viewport.");
        }

        token.ThrowIfCancellationRequested();
        canvas.Composite(image, x, y, CompositeOperator.Over);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Normalizes one private copy, never the producer's buffer.</summary>
    private static void Straighten(Span<byte> pixel, MapRasterAlpha alpha)
    {
        if (alpha == MapRasterAlpha.Opaque) pixel[3] = 255;
        else if (alpha == MapRasterAlpha.Premultiplied)
        {
            var a = pixel[3];
            for (var channel = 0; channel < 3; channel++)
                pixel[channel] = a == 0 ? (byte)0 : (byte)Math.Min(255, (pixel[channel] * 255 + a / 2) / a);
        }
    }
}
