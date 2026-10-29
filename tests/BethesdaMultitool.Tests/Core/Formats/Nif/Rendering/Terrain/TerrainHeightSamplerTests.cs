using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>Camera grounding follows qualified drawn triangles while preserving unqualified and missing-source behavior.</summary>
public sealed class TerrainHeightSamplerTests
{
    /// <summary>Twisted centers distinguish both checkerboard parities from bilinear and fixed-diagonal approximations.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void QualifiedGamesFollowRenderedTrianglesInEveryQuadrant(BethesdaGame game)
    {
        var heights = TwistedHeights();
        var cell = Cell(heights, -3, 2);
        var cells = new Dictionary<(int, int), CellRecord> { [(-3, 2)] = cell };
        var cache = new WorldRenderCache { Game = game };
        (int X, int Y)[] squares = [(2, 2), (3, 2), (18, 2), (19, 2), (2, 18), (3, 18), (18, 18), (19, 18)];
        foreach (var (x, y) in squares)
        {
            var h00 = heights[y, x];
            var h10 = heights[y, x + 1];
            var h01 = heights[y + 1, x];
            var h11 = heights[y + 1, x + 1];
            var expected = ((x + y) & 1) == 0 ? (h00 + h11) / 2 : (h10 + h01) / 2;
            Assert.NotEqual((h00 + h10 + h01 + h11) / 4, expected);
            var worldX = -3 * 4096f + (x + .5f) * 128;
            var worldY = 2 * 4096f + (y + .5f) * 128;
            Assert.Equal(expected, TerrainHeightSampler.Sample(cells, worldX, worldY, cache));
            Assert.True(TerrainRaycaster.RaycastNearest(cell, new Vector3(worldX, worldY, 1000),
                -Vector3.UnitZ, out var rayDistance, cache));
            Assert.InRange(1000 - rayDistance, expected - .001f, expected + .001f);
        }
    }

    /// <summary>Off-diagonal points exercise each half-plane instead of accidentally checking only shared diagonal edges.</summary>
    [Theory]
    [InlineData(32f, 96f, 32f)]
    [InlineData(96f, 32f, 32f)]
    [InlineData(160f, 32f, 0f)]
    [InlineData(224f, 96f, 64f)]
    public void SamplesBothTriangleHalves(float x, float y, float expected)
    {
        var heights = new float[33, 33];
        // Separate even and odd squares, each with only its north-east vertex raised.
        if (x < 128) heights[1, 1] = 128;
        else heights[1, 2] = 128;
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = Cell(heights) };
        Assert.Equal(expected, TerrainHeightSampler.Sample(cells, x, y,
            new WorldRenderCache { Game = BethesdaGame.Skyrim }));
    }

    /// <summary>No game is inferred from a heightmap or absent cache; the existing bilinear fallback remains explicit.</summary>
    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void OtherGamesAndNoCacheKeepBilinearFallback(BethesdaGame game)
    {
        var heights = new float[33, 33];
        heights[1, 1] = 128;
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = Cell(heights) };
        Assert.Equal(8f, TerrainHeightSampler.Sample(cells, 32, 32, new WorldRenderCache { Game = game }));
        Assert.Equal(8f, TerrainHeightSampler.Sample(cells, 32, 32));
    }

    /// <summary>Uncached native 65-grid interpolation retains its source resolution and supplied cell width.</summary>
    [Fact]
    public void UncachedNativeGridFallbackIsUnchanged()
    {
        var heights = new float[65, 65];
        heights[1, 1] = 128;
        var cell = Cell(heights);
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = cell };
        Assert.Equal(8f, TerrainHeightSampler.Sample(cells, 32, 32, cellSize: 8192));
    }

    /// <summary>Negative coordinates, interior grid lines and the containing-cell boundary keep exact source ownership.</summary>
    [Fact]
    public void CellAndGridBoundariesUseTheirContainingSource()
    {
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++) heights[y, x] = x * 8 + y * 16;
        }
        var cells = new Dictionary<(int, int), CellRecord>
        {
            [(-1, -1)] = Cell(heights, -1, -1), [(0, -1)] = Cell(new float[33, 33], 0, -1)
        };
        var cache = new WorldRenderCache { Game = BethesdaGame.Skyrim };
        Assert.Equal(0f, TerrainHeightSampler.Sample(cells, -4096, -4096, cache));
        Assert.Equal(8f, TerrainHeightSampler.Sample(cells, -3968, -4096, cache));
        Assert.Equal(744f, TerrainHeightSampler.Sample(cells, -128, -128, cache));
        Assert.Equal(0f, TerrainHeightSampler.Sample(cells, 0, -128, cache));
        Assert.Null(TerrainHeightSampler.Sample(cells, 0, 0, cache));
    }

    /// <summary>Missing cells and cells without terrain remain unknown with or without a cache.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingTerrainRemainsUnknown(bool cached)
    {
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = new() { GridX = 0, GridY = 0 } };
        var cache = cached ? new WorldRenderCache { Game = BethesdaGame.Skyrim } : null;
        Assert.Null(TerrainHeightSampler.Sample(cells, 1, 1, cache));
        Assert.Null(TerrainHeightSampler.Sample(cells, -1, -1, cache));
        Assert.Null(TerrainHeightSampler.Sample(new Dictionary<(int, int), CellRecord>(), 0, 0, cache));
    }

    /// <summary>Grounding still samples hidden LAND heights, and repeated samples neither copy nor alter cached source data.</summary>
    [Fact]
    public void HiddenTerrainAndSourceOwnershipArePreserved()
    {
        var heights = new float[33, 33];
        heights[1, 1] = 128;
        var cell = Cell(heights);
        cell.HiddenLandQuadrants = 0xF;
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = cell };
        var cache = new WorldRenderCache { Game = BethesdaGame.Skyrim };
        var decoded = cache.GetTerrain(cell);
        var snapshot = decoded.Heights.ToArray();
        Assert.Equal(32f, TerrainHeightSampler.Sample(cells, 32, 32, cache));
        Assert.Equal(64f, TerrainHeightSampler.Sample(cells, 64, 64, cache));
        Assert.Same(decoded, cache.GetTerrain(cell));
        Assert.Equal(snapshot, decoded.Heights);
        Assert.Equal(128f, heights[1, 1]);
        Assert.Equal(0xF, cell.HiddenLandQuadrants);
    }

    /// <summary>An invalid selected triangle is unknown instead of publishing a nonfinite camera height.</summary>
    [Fact]
    public void NonfiniteQualifiedTerrainIsNotPublished()
    {
        var heights = new float[33, 33];
        heights[1, 1] = float.NaN;
        var cells = new Dictionary<(int, int), CellRecord> { [(0, 0)] = Cell(heights) };
        Assert.Null(TerrainHeightSampler.Sample(cells, 32, 32, new WorldRenderCache { Game = BethesdaGame.Skyrim }));
    }

    /// <summary>Creates independently authored nonplanar integer heights across all four quadrants.</summary>
    /// <returns>An owned native 33-by-33 vertex height grid.</returns>
    private static float[,] TwistedHeights()
    {
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++) heights[y, x] = 8 * ((3 * x + 5 * y + x * y) % 11);
        }
        return heights;
    }

    /// <summary>Creates a source cell without encoding or reusing the production interpolation implementation.</summary>
    /// <param name="heights">Exact authored heights, row first.</param>
    /// <param name="x">Cell east coordinate.</param>
    /// <param name="y">Cell north coordinate.</param>
    /// <returns>A source cell borrowing only the test-owned height grid.</returns>
    private static CellRecord Cell(float[,] heights, int x = 0, int y = 0) => new()
    {
        FormId = unchecked((uint)(1 + (x + 10) * 100 + y + 10)), GridX = x, GridY = y,
        Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights }
    };
}
