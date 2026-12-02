using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>Checks native grid lookup against the existing exterior-water footprint semantics.</summary>
public sealed class WaterGridHeightLookupTests
{
    /// <summary>Resolves signed cell coordinates using each game's actual cell size.</summary>
    /// <param name="cellSize">World units per cell edge.</param>
    /// <param name="inclusive">Whether upper footprint boundaries belong to the cell.</param>
    [Theory]
    [InlineData(4096f, false)]
    [InlineData(8192f, true)]
    public void NativeCellSizeResolvesNegativeCoordinates(float cellSize, bool inclusive)
    {
        var heights = new Dictionary<(int gx, int gy), float> { [(-2, 3)] = -75f };
        Assert.True(WaterGridHeightLookup.TryGetHeightAt(
            heights, cellSize, inclusive, -1.5f * cellSize, 3.25f * cellSize, out var height));
        Assert.Equal(-75f, height);
        Assert.False(WaterGridHeightLookup.TryGetHeightAt(
            heights, cellSize, inclusive, -2.01f * cellSize, 3.25f * cellSize, out _));
    }

    /// <summary>
    ///     Preserves the highest overlapping surface at the edges and corners of a grid other than the default 4096
    ///     (8192 here; Starfield's 100-unit cells take this path). Morrowind's exterior no longer does: it has one sea and
    ///     no per-cell water (MorrowindExteriorSeaTests).
    /// </summary>
    /// <param name="x">Query X coordinate.</param>
    /// <param name="y">Query Y coordinate.</param>
    [Theory]
    [InlineData(0f, 100f)]
    [InlineData(100f, 0f)]
    [InlineData(0f, 0f)]
    [InlineData(-8192f, -8192f)]
    public void NonDefaultGridEdgesRetainHighestInclusiveFootprint(float x, float y)
    {
        var heights = new Dictionary<(int gx, int gy), float>
        {
            [(-2, -2)] = -1f, [(-1, -1)] = 50f,
            [(-1, 0)] = 30f, [(0, -1)] = 40f, [(0, 0)] = 20f
        };
        var expected = FindByInclusiveFootprint(heights, 8192f, x, y);
        Assert.True(WaterGridHeightLookup.TryGetHeightAt(heights, 8192f, true, x, y, out var height));
        Assert.Equal(expected, height);
    }

    /// <summary>Retains a non-default grid's inclusive outer edge without extending the water footprint.</summary>
    [Fact]
    public void NonDefaultGridWaterEndsAtTheOriginalUpperEdge()
    {
        var heights = new Dictionary<(int gx, int gy), float> { [(-1, -1)] = -20f };
        Assert.True(WaterGridHeightLookup.TryGetHeightAt(heights, 8192f, true, 0f, 0f, out var height));
        Assert.Equal(-20f, height);
        Assert.False(WaterGridHeightLookup.TryGetHeightAt(heights, 8192f, true, 0.01f, 0f, out _));
    }

    /// <summary>Keeps established 4096-unit boundary ownership unchanged.</summary>
    [Fact]
    public void DefaultGridKeepsItsExistingHalfOpenBoundary()
    {
        var heights = new Dictionary<(int gx, int gy), float> { [(-1, -1)] = 80f, [(0, 0)] = 10f };
        Assert.True(WaterGridHeightLookup.TryGetHeightAt(heights, 4096f, false, 0f, 0f, out var height));
        Assert.Equal(10f, height);
        heights.Remove((0, 0));
        Assert.False(WaterGridHeightLookup.TryGetHeightAt(heights, 4096f, false, 0f, 0f, out _));
    }

    /// <summary>Compares a populated non-default grid with the previous direct inclusive-footprint search.</summary>
    [Fact]
    public void IndexedNonDefaultGridQueriesMatchThePreviousLinearFootprints()
    {
        const float cellSize = 8192f;
        var heights = new Dictionary<(int gx, int gy), float>();
        for (var y = -20; y <= 20; y++)
        for (var x = -20; x <= 20; x++)
        {
            if ((x + y) % 5 != 0) heights[(x, y)] = x * 7f - y * 3f;
        }

        for (var y = -21; y <= 21; y++)
        for (var x = -21; x <= 21; x++)
        foreach (var offset in new[] { 0f, 0.25f, 0.999f })
        {
            var worldX = (x + offset) * cellSize;
            var worldY = (y + offset) * cellSize;
            var expected = FindByInclusiveFootprint(heights, cellSize, worldX, worldY);
            var found = WaterGridHeightLookup.TryGetHeightAt(
                heights, cellSize, true, worldX, worldY, out var height);
            Assert.Equal(float.IsFinite(expected), found);
            Assert.Equal(expected, height);
        }
    }

    /// <summary>Computes the previous linear lookup as an independent test oracle.</summary>
    /// <param name="heights">Cell keys and authored surface heights.</param>
    /// <param name="cellSize">World units per cell edge.</param>
    /// <param name="x">Query X coordinate.</param>
    /// <param name="y">Query Y coordinate.</param>
    /// <returns>Highest covering surface or negative infinity when there is none.</returns>
    private static float FindByInclusiveFootprint(
        Dictionary<(int gx, int gy), float> heights, float cellSize, float x, float y)
    {
        var result = float.NegativeInfinity;
        foreach (var (key, height) in heights)
        {
            var west = key.gx * cellSize;
            var south = key.gy * cellSize;
            if (x >= west && x <= west + cellSize && y >= south && y <= south + cellSize)
                result = MathF.Max(result, height);
        }
        return result;
    }
}
