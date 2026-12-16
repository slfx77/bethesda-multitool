namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

/// <summary>Shrinks a four-channel picture to half its width and height, so that each pixel is the mean of four.</summary>
internal static class HalfSizePicture
{
    /// <summary>Makes the smaller picture; the opacity is the mean of the four, rounded.</summary>
    /// <param name="pixels">Four bytes per pixel with the opacity last; width and height are even.</param>
    /// <param name="width">Pixels per row of <paramref name="pixels" />.</param>
    /// <param name="height">Rows of <paramref name="pixels" />.</param>
    /// <param name="straightAlpha">
    ///     Whether the colors are not multiplied by their opacity. A pixel's color then counts as much as its opacity, so
    ///     the color of the empty surroundings does not reach the edge.
    /// </param>
    internal static byte[] Create(ReadOnlySpan<byte> pixels, int width, int height, bool straightAlpha)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(width % 2, 0);
        ArgumentOutOfRangeException.ThrowIfNotEqual(height % 2, 0);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, checked(width * height * 4));
        var small = new byte[pixels.Length / 4];
        var stride = width * 4;
        var target = 0;
        for (var y = 0; y < height; y += 2)
        {
            var upper = pixels.Slice(y * stride, stride);
            var lower = pixels.Slice((y + 1) * stride, stride);
            for (var x = 0; x < stride; x += 8, target += 4)
            {
                int a = upper[x + 3], b = upper[x + 7], c = lower[x + 3], d = lower[x + 7];
                var opacity = a + b + c + d;
                small[target + 3] = (byte)((opacity + 2) / 4);
                if (!straightAlpha || opacity == 0)
                {
                    a = b = c = d = 1;
                }

                var weight = a + b + c + d;
                for (var channel = 0; channel < 3; channel++)
                {
                    var sum = upper[x + channel] * a + upper[x + 4 + channel] * b +
                              lower[x + channel] * c + lower[x + 4 + channel] * d;
                    small[target + channel] = (byte)((sum + weight / 2) / weight);
                }
            }
        }

        return small;
    }
}
