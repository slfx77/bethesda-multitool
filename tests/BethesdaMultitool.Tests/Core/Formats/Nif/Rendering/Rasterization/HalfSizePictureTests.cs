using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Rasterization;

public sealed class HalfSizePictureTests
{
    private static readonly byte[] HairOverNothing =
    [
        200, 100, 40, 255, 0, 0, 0, 0,
        100, 50, 20, 255, 0, 0, 0, 0
    ];

    /// <summary>Half of the block is hair: the pixel takes the hair's color and half its opacity, with no black in it.</summary>
    [Fact]
    public void TheColorOfAnEmptyPixelDoesNotReachTheEdge()
    {
        Assert.Equal([150, 75, 30, 128], HalfSizePicture.Create(HairOverNothing, 2, 2, straightAlpha: true));
    }

    /// <summary>Colors that carry their opacity already are averaged as they are.</summary>
    [Fact]
    public void MultipliedColorsAreAveragedPlainly()
    {
        Assert.Equal([75, 38, 15, 128], HalfSizePicture.Create(HairOverNothing, 2, 2, straightAlpha: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryBlockOfFourBecomesItsOwnPixel(bool straightAlpha)
    {
        byte[] large = new byte[4 * 4 * 4];
        for (var pixel = 0; pixel < 16; pixel++)
        {
            var block = pixel / 8 * 2 + pixel % 4 / 2;
            large[pixel * 4] = (byte)(block * 60);
            large[pixel * 4 + 3] = 255;
        }

        Assert.Equal([0, 0, 0, 255, 60, 0, 0, 255, 120, 0, 0, 255, 180, 0, 0, 255],
            HalfSizePicture.Create(large, 4, 4, straightAlpha));
    }

    [Fact]
    public void AnEmptyPictureKeepsItsColorAndStaysEmpty()
    {
        byte[] clear = [8, 8, 8, 0, 8, 8, 8, 0, 8, 8, 8, 0, 8, 8, 8, 0];

        Assert.Equal([8, 8, 8, 0], HalfSizePicture.Create(clear, 2, 2, straightAlpha: true));
    }

    [Theory]
    [InlineData(3, 2, 24)]
    [InlineData(2, 3, 24)]
    [InlineData(2, 2, 12)]
    public void APictureThatCannotBeHalvedIsRefused(int width, int height, int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HalfSizePicture.Create(new byte[length], width, height, true));
    }
}
