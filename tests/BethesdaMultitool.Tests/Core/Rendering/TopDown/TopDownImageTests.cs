using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The pixel arithmetic every top-view level shares (<see cref="TopDownImage" />, design sections 3.3 and 3.4): the 2 x 2
///     reduction and the mip chain built by it, the mirrored-repeat period image against the legacy paths' own 640 x 74
///     chasm layout, the wrap modes, the sRGB transfer and the decode.
/// </summary>
public sealed class TopDownImageTests
{
    /// <summary>
    ///     Each pixel of the reduction is (a + b + c + d + 2) &gt;&gt; 2 per channel: (1, 2, 3, 4) gives 3 (10 + 2 = 12, a
    ///     quarter is 3), (0, 0, 0, 1) gives 0 and (0, 0, 1, 1) gives 1; odd sides are refused.
    /// </summary>
    [Fact]
    public void Reduce_RoundsHalfUp_OncePerLevel()
    {
        byte[] pixels =
        [
            1, 0, 0, 0, 2, 0, 0, 1,
            3, 0, 1, 1, 4, 1, 1, 1
        ];

        Assert.Equal([3, 0, 1, 1], TopDownImage.Reduce(pixels, 2, 2));
        Assert.Throws<ArgumentException>(() => TopDownImage.Reduce(new byte[3 * 2 * 4], 3, 2));
        Assert.Throws<ArgumentException>(() => TopDownImage.Reduce(new byte[2 * 2 * 4], 2, 3));
    }

    /// <summary>
    ///     The mip chain of an 8 x 8 level holds 8, 4, 2 and 1 on a side, each level the reduction of the one before (checked
    ///     by an independent sum), down to one pixel.
    /// </summary>
    [Fact]
    public void MipChain_IsTheReductionAtEveryStep()
    {
        var random = new Random(20261014);
        var level0 = new byte[8 * 8 * 4];
        random.NextBytes(level0);

        var chain = TopDownImage.MipChain(level0, 8);

        Assert.Equal(4, chain.Count);
        Assert.Same(level0, chain[0]);
        for (var m = 1; m < chain.Count; m++)
        {
            var side = 8 >> m;
            Assert.Equal(side * side * 4, chain[m].Length);
            Assert.Equal(Reduced(chain[m - 1], 2 * side), chain[m]);
        }

        Assert.Throws<ArgumentException>(() => TopDownImage.MipChain(new byte[6 * 6 * 4], 6));
    }

    /// <summary>
    ///     The period image of the 320 x 37 water rows under mirrored repeat is exactly the 640 x 74 layout the legacy paths
    ///     build (<see cref="ArenaLevelLibrary.ResolveChasmSurface" />), so plain repeat over it reads what mirrored repeat
    ///     reads; under plain repeat the period is the image itself. The rows are built here from the surface file and the
    ///     fixture palette (<see cref="WaterRows" />), independent of any production decode.
    /// </summary>
    [Fact]
    public void Period_OfTheWaterRows_IsTheLegacyChasmLayout()
    {
        using var install = new ArenaWorldTestData.Install();
        install.Write(ArenaLevelLibrary.PaletteName, ArenaSceneTestData.PalCol());
        install.Write(ArenaChasmSurfaces.WaterFileName, ArenaTopViewTestData.Rci());
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);

        var legacy = library.ResolveChasmSurface(ArenaChasmSurfaces.WaterRecord);
        Assert.NotNull(legacy);
        var image = new TopDownImage(ArenaChasmSurfaces.FrameWidth, ArenaChasmSurfaces.CropRowCount, WaterRows());

        var period = image.Period(SceneTextureWrap.MirroredRepeat, SceneTextureWrap.MirroredRepeat);

        Assert.Equal((320, 37), (image.Width, image.Height));
        Assert.Equal((640, 74), (period.Width, period.Height));
        Assert.Equal(legacy.Pixels, period.Rgba.ToArray());
        Assert.Same(image, image.Period(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat));

        // Plain repeat would show texel 0 at column 320; the mirrored period shows texel 319 there.
        Assert.Equal(image.Texel(319, 0), period.Texel(320, 0));
        Assert.NotEqual(image.Texel(0, 0), period.Texel(320, 0));
    }

    /// <summary>
    ///     The wrap modes on a 5-texel axis: repeat takes the coordinate modulo 5, clamp holds the edges, mirrored repeat
    ///     runs back on the odd periods (5 reads 4, 9 reads 0, -1 reads 0, -6 reads 4).
    /// </summary>
    /// <param name="texel">The texel coordinate.</param>
    /// <param name="repeat">What repeat reads.</param>
    /// <param name="clamp">What clamp reads.</param>
    /// <param name="mirrored">What mirrored repeat reads.</param>
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(4, 4, 4, 4)]
    [InlineData(5, 0, 4, 4)]
    [InlineData(9, 4, 4, 0)]
    [InlineData(10, 0, 4, 0)]
    [InlineData(-1, 4, 0, 0)]
    [InlineData(-6, 4, 0, 4)]
    public void Wrap_FollowsTheSampler(int texel, int repeat, int clamp, int mirrored)
    {
        Assert.Equal(repeat, TopDownImage.Wrap(texel, 5, SceneTextureWrap.Repeat));
        Assert.Equal(clamp, TopDownImage.Wrap(texel, 5, SceneTextureWrap.ClampToEdge));
        Assert.Equal(mirrored, TopDownImage.Wrap(texel, 5, SceneTextureWrap.MirroredRepeat));
    }

    /// <summary>
    ///     Every byte survives the sRGB round trip through linear light, and values on the 0 to 255 scale round half up and
    ///     clamp: 0.5 gives 1, 1.5 gives 2, 254.5 gives 255, -3 gives 0 and 300 gives 255.
    /// </summary>
    [Fact]
    public void Srgb_RoundTripsEveryByte_AndRoundsHalfUp()
    {
        for (var value = 0; value < 256; value++)
        {
            Assert.Equal((byte)value, TopDownImage.LinearToSrgb(TopDownImage.SrgbToLinear((byte)value)));
        }

        Assert.Equal(1, TopDownImage.RoundToByte(0.5));
        Assert.Equal(2, TopDownImage.RoundToByte(1.5));
        Assert.Equal(255, TopDownImage.RoundToByte(254.5));
        Assert.Equal(0, TopDownImage.RoundToByte(-3));
        Assert.Equal(255, TopDownImage.RoundToByte(300));
        Assert.Equal(0, TopDownImage.LinearToSrgb(double.NaN));
    }

    /// <summary>A PNG decodes to its straight RGBA, texel (x, y) packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    [Fact]
    public void Decode_ReadsStraightRgba()
    {
        byte[] rgba = [10, 20, 30, 255, 40, 50, 60, 128, 70, 80, 90, 1];

        var image = TopDownImage.Decode(TruecolorPngEncoder.Encode(3, 1, rgba, true));

        Assert.Equal((3, 1), (image.Width, image.Height));
        Assert.Equal(rgba, image.Rgba.ToArray());
        Assert.Equal(0x803C3228u, image.Texel(1, 0));
    }

    /// <summary>
    ///     The 320 x 37 water rows, rows <see cref="ArenaChasmSurfaces.CropFirstRow" /> on of
    ///     <see cref="ArenaTopViewTestData.Rci" />'s frame 0, through the fixture palette (index i to (i, 255 - i, i / 2)),
    ///     opaque: no texel of the file is 0.
    /// </summary>
    private static byte[] WaterRows()
    {
        const int width = ArenaChasmSurfaces.FrameWidth;
        var rgba = new byte[width * ArenaChasmSurfaces.CropRowCount * 4];
        for (var y = 0; y < ArenaChasmSurfaces.CropRowCount; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = ArenaTopViewTestData.RciTexel(x, ArenaChasmSurfaces.CropFirstRow + y);
                var offset = (y * width + x) * 4;
                rgba[offset] = index;
                rgba[offset + 1] = (byte)(255 - index);
                rgba[offset + 2] = (byte)(index / 2);
                rgba[offset + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>An independent 2 x 2 reduction: each output channel is the rounded-half-up quarter of its four inputs.</summary>
    private static byte[] Reduced(byte[] pixels, int side)
    {
        var half = side / 2;
        var output = new byte[half * half * 4];
        for (var y = 0; y < half; y++)
        {
            for (var x = 0; x < half; x++)
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    for (var dy = 0; dy < 2; dy++)
                    {
                        for (var dx = 0; dx < 2; dx++)
                        {
                            sum += pixels[((2 * y + dy) * side + 2 * x + dx) * 4 + channel];
                        }
                    }

                    output[(y * half + x) * 4 + channel] = (byte)Math.Floor(sum / 4.0 + 0.5);
                }
            }
        }

        return output;
    }
}
