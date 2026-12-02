using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     Pins <see cref="TopDownWaterField" />: water where the drawn ground is below the water plane, sampled k x k at
///     pixel-area positions, each sample shaded at its own depth and the shaded samples averaged (anti-aliasing),
///     Morrowind's LESSEQUAL tie, hidden quadrants as one water surface a cell, and open water (infinite depth) where
///     no ground is drawn. No band, no blur, no 180.
/// </summary>
public sealed class TopDownWaterFieldTests
{
    private const float Cell = 4096f;
    private const float Tolerance = 1e-4f;

    // A stand-in shading that makes each sample's kind readable: water over ground carries depth / 1000 in X and 1 in
    // Z at transmission 0.5; open water (infinite depth) carries 1 in Y at transmission 0.25.
    private static readonly ZenithWaterAtSample Probe = (float _, float _, float depth) =>
        float.IsPositiveInfinity(depth)
            ? new ZenithWaterPixel(new Vector3(0f, 1f, 0f), new Vector3(0.25f))
            : new ZenithWaterPixel(new Vector3(depth / 1000f, 0f, 1f), new Vector3(0.5f));

    // Ground z = x - 2048: the west half of the cell lies under the water at height 0.
    private static readonly DrawnGroundHeight Ramp = (float x, float _, out float z) =>
    {
        z = x - Cell / 2f;
        return true;
    };

    [Theory]
    [InlineData(65, 33, 2)]
    [InlineData(33, 33, 1)]
    [InlineData(33, 8, 4)]
    [InlineData(65, 64, 1)]
    [InlineData(65, 63, 2)]
    [InlineData(129, 1056, 1)]
    public void SamplesPerSide_PutsASampleAtLeastEveryNativeVertexSpacing(int edge, int pixelsPerCell, int expected)
    {
        Assert.Equal(expected, TopDownWaterField.SamplesPerPixelSide(edge, pixelsPerCell));
    }

    [Fact]
    public void FlatGround_IsCoveredBelowTheWaterAndDryAbove()
    {
        var below = Fill(Input(4, 1, tie: false), Flat(-30f));
        Assert.All(below, p =>
        {
            Assert.Equal(1f, p.Coverage);
            AssertClose(new Vector3(0.03f, 0f, 1f), p.Water.Premultiplied);
            AssertClose(new Vector3(0.5f), p.Water.GroundTransmission);
        });

        var above = Fill(Input(4, 1, tie: false), Flat(0.5f));
        Assert.All(above, p => Assert.Equal(TopDownWaterPixel.Dry, p));
    }

    [Fact]
    public void GroundAtTheWaterHeight_IsWaterOnlyForMorrowindsLessEqualSea()
    {
        Assert.True(TopDownWaterField.TieIsWater(BethesdaGame.Morrowind));
        Assert.False(TopDownWaterField.TieIsWater(BethesdaGame.FalloutNewVegas));

        var tie = Fill(Input(2, 1, tie: true), Flat(0f));
        Assert.All(tie, p =>
        {
            Assert.Equal(1f, p.Coverage);
            AssertClose(new Vector3(0f, 0f, 1f), p.Water.Premultiplied);
        });

        var strict = Fill(Input(2, 1, tie: false), Flat(0f));
        Assert.All(strict, p => Assert.Equal(TopDownWaterPixel.Dry, p));
    }

    [Fact]
    public void Shoreline_CoverageIsTheAreaFractionOfTheSamplesBelowTheWater()
    {
        // Three pixels a side, k = ceil(32 / 3) = 11: the middle column's samples sit at (11 + s + .5) / 33 of the
        // cell; five lie west of 2048 and the sixth exactly on it.
        var k = TopDownWaterField.SamplesPerPixelSide(33, 3);
        Assert.Equal(11, k);

        var strict = Fill(Input(3, k, tie: false), Ramp);
        var morrowind = Fill(Input(3, k, tie: true), Ramp);
        for (var row = 0; row < 3; row++)
        {
            Assert.Equal(1f, strict[row * 3].Coverage);
            Assert.Equal(5f / 11f, strict[row * 3 + 1].Coverage, Tolerance);
            Assert.Equal(6f / 11f, morrowind[row * 3 + 1].Coverage, Tolerance);
            Assert.Equal(0f, strict[row * 3 + 2].Coverage);
        }

        // The six dry samples of the middle pixel let everything through: (5 x 0.5 + 6) / 11.
        AssertClose(new Vector3(8.5f / 11f), strict[1].Water.GroundTransmission);

        // West pixel: the mean depth / 1000, the depth being 2048 minus the sample x, mean (5.5 / 33) x 4096.
        Assert.Equal((Cell / 2f - 5.5f / 33f * Cell) / 1000f, strict[0].Water.Premultiplied.X, Tolerance);
    }

    [Fact]
    public void EachSampleIsShadedAtItsOwnDepthBeforeAveraging()
    {
        // West pixel of the ramp shaded with depth^2: the mean of the samples' squares, not the square of their
        // mean depth (2.018 against 1.864 here), so a coarse pixel is the average of what the game draws.
        ZenithWaterAtSample squared = (float _, float _, float depth) =>
            new ZenithWaterPixel(new Vector3(depth * depth / 1e6f, 0f, 0f), Vector3.Zero);
        const int k = 11;
        var pixels = Fill(Input(3, k, tie: false), Ramp, squared);

        var expected = 0d;
        for (var s = 0; s < k; s++)
        {
            var depth = Cell / 2d - (s + 0.5d) / (3d * k) * Cell;
            expected += depth * depth / 1e6;
        }

        Assert.Equal((float)(expected / k), pixels[0].Water.Premultiplied.X, 1e-3f);
    }

    [Fact]
    public void Samples_SitInsideThePixelArea_RowZeroNorth()
    {
        var samples = new List<(float X, float Y)>();
        Fill(Input(2, 1, tie: false), (float x, float y, out float z) =>
        {
            samples.Add((x, y));
            z = 1f;
            return true;
        });

        // Pixel centres (px + .5) x cell / ppc; the first pixel is the north-west one.
        var expected = new (float X, float Y)[] { (1024f, 3072f), (3072f, 3072f), (1024f, 1024f), (3072f, 1024f) };
        Assert.Equal(expected, samples);
    }

    [Fact]
    public void HiddenQuadrant_IsOpenWaterWhenTheCellKeepsItsWaterAndDryWhenItDropsIt()
    {
        // South-west quadrant hidden (bit 0); the drawn ground is dry everywhere.
        var open = new TopDownWaterPixel(1f, Probe(0f, 0f, float.PositiveInfinity));
        var kept = Fill(Input(4, 1, tie: false, hidden: 0x01, landMinimum: -50f), Flat(100f));
        var dropped = Fill(Input(4, 1, tie: false, hidden: 0x01, landMinimum: 50f), Flat(100f));
        for (var py = 0; py < 4; py++)
        {
            for (var px = 0; px < 4; px++)
            {
                var southWest = px < 2 && py >= 2;
                Assert.Equal(southWest ? open : TopDownWaterPixel.Dry, kept[py * 4 + px]);
                Assert.Equal(TopDownWaterPixel.Dry, dropped[py * 4 + px]);
            }
        }
    }

    [Fact]
    public void NoGroundDrawn_IsOpenWater()
    {
        var open = new TopDownWaterPixel(1f, Probe(0f, 0f, float.PositiveInfinity));
        var noGround = Fill(Input(3, 2, tie: true), null);
        Assert.All(noGround, p => Assert.Equal(open, p));

        var withoutLand = TopDownWaterField.BuildWithoutLand(Cell, 5, 1, Probe);
        Assert.Equal(25, withoutLand.Length);
        Assert.All(withoutLand, p => Assert.Equal(open, p));
    }

    private static DrawnGroundHeight Flat(float height)
    {
        return (float _, float _, out float z) =>
        {
            z = height;
            return true;
        };
    }

    private static TopDownWaterCellInput Input(int pixelsPerCell, int samplesPerSide, bool tie, byte hidden = 0,
        float landMinimum = -1000f)
    {
        return new TopDownWaterCellInput(0f, Cell, pixelsPerCell, samplesPerSide, hidden, landMinimum, tie);
    }

    private static TopDownWaterPixel[] Fill(TopDownWaterCellInput input, DrawnGroundHeight? ground,
        ZenithWaterAtSample? water = null)
    {
        var pixels = new TopDownWaterPixel[input.PixelsPerCell * input.PixelsPerCell];
        TopDownWaterField.Fill(pixels, input, ground, water ?? Probe);
        return pixels;
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
