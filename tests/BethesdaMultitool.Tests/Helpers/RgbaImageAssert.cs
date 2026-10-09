using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Exact RGBA image comparison for sprite tests, a sibling of <see cref="VectorAssert" />. Equality is byte
///     for byte over the size and every sample; a failure says how many pixels differ and names the first
///     differing coordinate (row-major from the top-left corner) with both pixel values, which is what a
///     before/after render comparison needs in order to say where to look. There is no tolerance: a render that
///     must stay identical either does or does not.
/// </summary>
internal static class RgbaImageAssert
{
    private const int BytesPerPixel = 4;

    /// <summary>The pixel census of two same-sized images: how many differ and where the first difference sits.</summary>
    /// <param name="TotalPixels">Width times height.</param>
    /// <param name="DifferingPixels">Pixels whose four samples are not all equal.</param>
    /// <param name="FirstX">Column of the first differing pixel in row-major order, or -1 when none differs.</param>
    /// <param name="FirstY">Row of the first differing pixel, or -1 when none differs.</param>
    internal readonly record struct Difference(int TotalPixels, int DifferingPixels, int FirstX, int FirstY);

    /// <summary>Counts the differing pixels of two images that share <paramref name="width" /> and <paramref name="height" />.</summary>
    public static Difference Compare(int width, int height, ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        var length = checked(width * height * BytesPerPixel);
        Assert.Equal(length, expected.Length);
        Assert.Equal(length, actual.Length);

        var differing = 0;
        var firstX = -1;
        var firstY = -1;
        for (var offset = 0; offset < length; offset += BytesPerPixel)
        {
            if (expected.Slice(offset, BytesPerPixel).SequenceEqual(actual.Slice(offset, BytesPerPixel)))
            {
                continue;
            }

            if (differing == 0)
            {
                var pixel = offset / BytesPerPixel;
                firstX = pixel % width;
                firstY = pixel / width;
            }

            differing++;
        }

        return new Difference(width * height, differing, firstX, firstY);
    }

    /// <summary>Asserts two sprites have the same size and identical samples.</summary>
    public static void Equal(SpriteResult expected, SpriteResult actual, string? what = null)
    {
        Equal(expected.Width, expected.Height, expected.Pixels, actual.Width, actual.Height, actual.Pixels, what);
    }

    /// <summary>Asserts two RGBA buffers describe the same size and identical samples.</summary>
    public static void Equal(
        int expectedWidth,
        int expectedHeight,
        ReadOnlySpan<byte> expected,
        int actualWidth,
        int actualHeight,
        ReadOnlySpan<byte> actual,
        string? what = null)
    {
        var label = Label(what);
        if (expectedWidth != actualWidth || expectedHeight != actualHeight)
        {
            Assert.Fail(
                $"{label}: expected a {expectedWidth}x{expectedHeight} image, actual {actualWidth}x{actualHeight}.");
        }

        var difference = Compare(expectedWidth, expectedHeight, expected, actual);
        if (difference.DifferingPixels == 0)
        {
            return;
        }

        var offset = (difference.FirstY * expectedWidth + difference.FirstX) * BytesPerPixel;
        Assert.Fail(
            $"{label}: {difference.DifferingPixels} of {difference.TotalPixels} pixels differ; " +
            $"first at ({difference.FirstX}, {difference.FirstY}): expected RGBA " +
            $"{Convert.ToHexString(expected.Slice(offset, BytesPerPixel))}, actual " +
            $"{Convert.ToHexString(actual.Slice(offset, BytesPerPixel))}.");
    }

    /// <summary>Asserts two sprites are not identical; a different size counts as different.</summary>
    public static void Differ(SpriteResult left, SpriteResult right, string? what = null)
    {
        Differ(left.Width, left.Height, left.Pixels, right.Width, right.Height, right.Pixels, what);
    }

    /// <summary>Asserts two RGBA buffers are not identical; a different size counts as different.</summary>
    public static void Differ(
        int leftWidth,
        int leftHeight,
        ReadOnlySpan<byte> left,
        int rightWidth,
        int rightHeight,
        ReadOnlySpan<byte> right,
        string? what = null)
    {
        if (leftWidth != rightWidth || leftHeight != rightHeight)
        {
            return;
        }

        var difference = Compare(leftWidth, leftHeight, left, right);
        if (difference.DifferingPixels > 0)
        {
            return;
        }

        Assert.Fail(
            $"{Label(what)}: expected the images to differ, but all {difference.TotalPixels} pixels of the " +
            $"{leftWidth}x{leftHeight} image are identical.");
    }

    private static string Label(string? what)
    {
        return string.IsNullOrEmpty(what) ? "RGBA images" : what;
    }
}
