using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Xunit;
using Xunit.Sdk;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Synthetic coverage for <see cref="RgbaImageAssert" />: a 5x3 image, the same image, and one edited pixel.
///     The helper decides whether a before/after render comparison can fail at all, so each assertion is shown
///     both passing on what it accepts and failing, with the expected wording, on what it rejects.
/// </summary>
public sealed class RgbaImageAssertTests
{
    private const int Width = 5;
    private const int Height = 3;
    private const int TotalPixels = Width * Height;

    [Fact]
    public void Equal_PassesForTheSameImageAndForACopy()
    {
        var image = Gradient();

        RgbaImageAssert.Equal(Width, Height, image, Width, Height, image);
        RgbaImageAssert.Equal(Width, Height, image, Width, Height, (byte[])image.Clone());
    }

    [Fact]
    public void Equal_FailsOnAOnePixelEditNamingTheCountAndTheCoordinate()
    {
        var expected = Gradient();
        var actual = Edit(expected, 3, 1);

        var failure = Assert.ThrowsAny<XunitException>(
            () => RgbaImageAssert.Equal(Width, Height, expected, Width, Height, actual, "edited sprite"));

        Assert.Contains("edited sprite", failure.Message, StringComparison.Ordinal);
        Assert.Contains($"1 of {TotalPixels} pixels differ", failure.Message, StringComparison.Ordinal);
        Assert.Contains("first at (3, 1)", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Equal_FailsOnASizeMismatchBeforeReadingAnyPixel()
    {
        var image = Gradient();

        var failure = Assert.ThrowsAny<XunitException>(
            () => RgbaImageAssert.Equal(Width, Height, image, Height, Width, image));

        Assert.Contains("expected a 5x3 image, actual 3x5", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Differ_PassesOnAOnePixelEditOrASizeChangeAndFailsOnIdenticalImages()
    {
        var image = Gradient();

        RgbaImageAssert.Differ(Width, Height, image, Width, Height, Edit(image, 0, 0));
        RgbaImageAssert.Differ(Width, Height, image, Height, Width, image);

        var failure = Assert.ThrowsAny<XunitException>(
            () => RgbaImageAssert.Differ(Width, Height, image, Width, Height, (byte[])image.Clone(), "repeat render"));

        Assert.Contains("repeat render", failure.Message, StringComparison.Ordinal);
        Assert.Contains($"all {TotalPixels} pixels", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_CountsEveryDifferingPixelAndLocatesTheFirstInRowMajorOrder()
    {
        var expected = Gradient();
        var actual = Edit(Edit(expected, 1, 2), 4, 0);

        Assert.Equal(
            new RgbaImageAssert.Difference(TotalPixels, 2, 4, 0),
            RgbaImageAssert.Compare(Width, Height, expected, actual));
        Assert.Equal(
            new RgbaImageAssert.Difference(TotalPixels, 0, -1, -1),
            RgbaImageAssert.Compare(Width, Height, expected, expected));
    }

    [Fact]
    public void Compare_RejectsABufferThatDoesNotMatchTheSize()
    {
        var image = Gradient();
        var truncated = image[..^4];

        Assert.ThrowsAny<XunitException>(() => RgbaImageAssert.Compare(Width, Height, image, truncated));
        Assert.ThrowsAny<XunitException>(() => RgbaImageAssert.Compare(Width, Height, truncated, image));
    }

    [Fact]
    public void SpriteOverloads_CompareTheSpritesSizeAndPixels()
    {
        var sprite = Sprite(Gradient());
        var edited = Sprite(Edit(sprite.Pixels, 2, 2));

        RgbaImageAssert.Equal(sprite, Sprite((byte[])sprite.Pixels.Clone()));
        RgbaImageAssert.Differ(sprite, edited);
        Assert.ThrowsAny<XunitException>(() => RgbaImageAssert.Equal(sprite, edited));
        Assert.ThrowsAny<XunitException>(() => RgbaImageAssert.Differ(sprite, sprite));
    }

    /// <summary>A 5x3 image whose every sample differs from its neighbors.</summary>
    private static byte[] Gradient()
    {
        var pixels = new byte[TotalPixels * 4];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(index * 7 + 3);
        }

        return pixels;
    }

    /// <summary>A copy of <paramref name="pixels" /> with the blue sample of (<paramref name="x" />, <paramref name="y" />) inverted.</summary>
    private static byte[] Edit(byte[] pixels, int x, int y)
    {
        var edited = (byte[])pixels.Clone();
        edited[(y * Width + x) * 4 + 2] ^= 0xFF;
        return edited;
    }

    private static SpriteResult Sprite(byte[] pixels)
    {
        return new SpriteResult
        {
            Pixels = pixels,
            Width = Width,
            Height = Height,
            BoundsWidth = Width,
            BoundsHeight = Height
        };
    }
}
