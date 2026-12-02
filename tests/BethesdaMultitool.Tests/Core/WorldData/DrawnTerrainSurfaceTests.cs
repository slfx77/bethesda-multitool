using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     DrawnTerrainSurface: the ground a cell draws at its game's native grid, for the 2D map's game-look layers. The
///     33-vertex VHGT games sample the analysis grid in place; Morrowind its resident 65 grid (every second vertex is
///     missing from the 33 analysis grid); Fallout 76 and Starfield the BTD 129 grid, asked of the provider on each call
///     and never kept. Every sample lies on the triangle the game draws (TerrainSurfaceTopology.ForGame).
/// </summary>
public sealed class DrawnTerrainSurfaceTests
{
    [Fact]
    public void VhgtGamesSampleTheAnalysisGridInPlaceOnTheCheckerboard()
    {
        // Twisted integer heights; at a square's centre the checkerboard gives (h00 + h11) / 2 on an even square and
        // (h10 + h01) / 2 on an odd one. Near misses: bilinear (the four-corner mean, at least 2 units away here), the
        // legacy fixed diagonal on even squares, a copy of the grid (the change below would not show).
        var heights = Twisted(33);
        var cell = Cell(heights, 4096f);
        var grid = DecodedTerrainCell.Decode(cell);
        var surface = DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Skyrim, 4096f);

        Assert.NotNull(surface);
        Assert.Equal(33, surface.Edge);
        Assert.Equal(128f, surface.Spacing);
        Assert.Equal(4096f, surface.CellWorldSize);
        Assert.Equal(TerrainTriangleTopology.AlternatingCheckerboard, surface.Topology);
        Assert.Equal(DrawnTerrainHeightSource.AnalysisGrid, surface.HeightSource);
        (int X, int Y)[] squares = [(2, 2), (3, 2), (18, 2), (19, 2), (2, 18), (3, 18), (18, 18), (19, 18)];
        foreach (var (x, y) in squares)
        {
            var h00 = heights[y, x];
            var h10 = heights[y, x + 1];
            var h01 = heights[y + 1, x];
            var h11 = heights[y + 1, x + 1];
            var expected = ((x + y) & 1) == 0 ? (h00 + h11) / 2f : (h10 + h01) / 2f;
            Assert.NotEqual((h00 + h10 + h01 + h11) / 4f, expected);
            Assert.True(surface.TryHeightAt((x + 0.5f) * 128f, (y + 0.5f) * 128f, out var z));
            Assert.Equal(expected, z);
        }

        grid.Heights[0] = 4000f;
        Assert.True(surface.TryHeightAt(0f, 0f, out var corner));
        Assert.Equal(4000f, corner);
    }

    [Fact]
    public void MorrowindSamplesItsResident65GridAndColoursOnItsSquares()
    {
        // Vertex (1, 1) is raised 128 and coloured red; the 33 analysis grid keeps only every second vertex, so it has
        // neither. Square (0, 0) is even, split south-west to north-east (Morrowind.exe 0x4ca3c0), so (96, 32) lies on
        // the south triangle (v0, v1, v66) with weights (0.25, 0.5, 0.25). Near misses: the decimated grid (0, black),
        // the legacy fixed diagonal (the south-west triangle without v66: 0), a copy of the record's grid.
        var heights = new float[65, 65];
        heights[1, 1] = 128f;
        var colors = new byte[65 * 65 * 3];
        colors[(1 * 65 + 1) * 3] = 255;
        var cell = Cell(heights, 8192f, new LandVisualData { VertexColors = colors });
        var grid = DecodedTerrainCell.Decode(cell);
        var surface = DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Morrowind, 8192f);

        Assert.NotNull(surface);
        Assert.Equal(65, surface.Edge);
        Assert.Equal(128f, surface.Spacing);
        Assert.Equal(TerrainTriangleTopology.MorrowindTextureSquares, surface.Topology);
        Assert.Equal(DrawnTerrainHeightSource.ResidentNativeGrid, surface.HeightSource);
        Assert.Equal(DrawnTerrainNormalSource.HeightDerivedVertexNormals, surface.NormalSource);
        Assert.True(surface.HasVertexColors);
        Assert.True(surface.TryHeightAt(96f, 32f, out var z));
        Assert.Equal(32f, z);
        Assert.True(surface.TryVertexColorAt(96f, 32f, out var rgb));
        Assert.InRange(Vector3.Distance(new Vector3(0.25f, 0f, 0f), rgb), 0f, 1e-6f);
        Assert.True(surface.TryLocate(96f, 32f, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2));
        Assert.Equal((0, 1, 66), (i0, i1, i2));
        Assert.Equal((0.25f, 0.5f, 0.25f), (b0, b1, b2));

        heights[1, 1] = 256f;
        Assert.True(surface.TryHeightAt(96f, 32f, out z));
        Assert.Equal(64f, z);

        var unknownGame = DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Unknown, 8192f);
        Assert.NotNull(unknownGame);
        Assert.Equal(DrawnTerrainHeightSource.ResidentNativeGrid, unknownGame.HeightSource);
        Assert.True(unknownGame.TryHeightAt(96f, 32f, out z));
        Assert.Equal(0f, z);
    }

    [Fact]
    public void NorthOriginIndexCountsRowsFromTheNorthEdgeForTheWeightTable()
    {
        // CellLayerWeightTable stores row 0 at the north edge: row Edge - 1 - r. Near miss: the south-origin index
        // unchanged, which reads the table upside down.
        var cell = Cell(new float[65, 65], 8192f);
        var surface = DrawnTerrainSurface.Create(cell, DecodedTerrainCell.Decode(cell), BethesdaGame.Morrowind, 8192f);

        Assert.NotNull(surface);
        Assert.Equal(64 * 65, surface.NorthOriginIndex(0));
        Assert.Equal(64 * 65 + 64, surface.NorthOriginIndex(64));
        Assert.Equal(63 * 65 + 1, surface.NorthOriginIndex(66));
        Assert.Equal(64, surface.NorthOriginIndex(64 * 65 + 64));
        Assert.Equal(32 * 65 + 7, surface.NorthOriginIndex(32 * 65 + 7));
    }

    [Theory]
    [InlineData(4096f)]
    [InlineData(100f)]
    public void BtdGridsComeFromTheProviderOnEveryCallAndAreNeverKept(float cellSize)
    {
        // Fallout 76 (4096-unit cells, 32 units a vertex) and Starfield (100, 0.78125). Vertex (1, 1) is raised 128;
        // the 33 analysis grid keeps every fourth vertex only. Creating the surface reads nothing; every lone sample asks
        // the provider again (LandHeightmap: callers may not hold its array across frames), and one TryGetHeights
        // serves a whole tile. Near misses: a surface that keeps the first grid (the call count stops), the decimated
        // grid (0 at the vertex), vertex colours on a BTD cell.
        var calls = 0;
        var native = new float[129, 129];
        native[1, 1] = 128f;
        var cell = new CellRecord
        {
            FormId = 0x10,
            GridX = 0,
            GridY = 0,
            CellWorldSize = cellSize,
            Heightmap = new LandHeightmap
            {
                HeightDeltas = [],
                ExactHeightsProvider = () =>
                {
                    calls++;
                    return native;
                }
            }
        };
        var grid = DecodedTerrainCell.Decode(cell);
        var before = calls;
        var surface = DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Fallout76, cellSize);

        Assert.NotNull(surface);
        Assert.Equal(before, calls);
        Assert.Equal(129, surface.Edge);
        Assert.Equal(cellSize / 128f, surface.Spacing);
        Assert.Equal(TerrainTriangleTopology.FixedSouthEastNorthWest, surface.Topology);
        Assert.Equal(DrawnTerrainHeightSource.OnDemandNativeGrid, surface.HeightSource);
        Assert.False(surface.HasVertexColors);
        Assert.False(surface.TryVertexColorAt(1f, 1f, out _));

        var spacing = surface.Spacing;
        Assert.True(surface.TryHeightAt(spacing, spacing, out var z));
        Assert.Equal(128f, z);
        Assert.Equal(before + 1, calls);
        Assert.True(surface.TryHeightAt(spacing, spacing, out z));
        Assert.Equal(before + 2, calls);

        Assert.True(surface.TryGetHeights(out var heights));
        Assert.Equal(129 * 129, heights.Values.Length);
        for (var k = 0; k < 16; k++)
        {
            Assert.True(heights.TryHeightAt(k * spacing, spacing, out z));
            Assert.Equal(k == 1 ? 128f : 0f, z);
        }

        Assert.Equal(before + 3, calls);
    }

    [Fact]
    public void StoredNormalsInterpolateOnTheDrawnTriangleAndTheMeshNormalsStandInWithoutThem()
    {
        // Ground rising 8 units every 128 east: without VNML every vertex takes the 3D mesh's (-1/16, 0, 1) normalised.
        // With VNML (straight up everywhere but vertex 1, (1, 0) east) the point (96, 32) on square (0, 0)'s south
        // triangle (v0, v1, v34; weights 0.25, 0.5, 0.25) gets half east and half up. Near misses: the computed normal
        // where VNML exists, the bilinear mix of the square's four normals (0.5625 east), no renormalisation.
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y, x] = 8f * x;
            }
        }

        var bare = Cell(heights, 4096f);
        var plane = DrawnTerrainSurface.Create(bare, DecodedTerrainCell.Decode(bare), BethesdaGame.Skyrim, 4096f);
        Assert.NotNull(plane);
        Assert.Equal(DrawnTerrainNormalSource.HeightDerivedVertexNormals, plane.NormalSource);
        Assert.True(plane.TryNormalAt(1000f, 1000f, out var planeNormal));
        Assert.InRange(Vector3.Distance(Vector3.Normalize(new Vector3(-1f / 16f, 0f, 1f)), planeNormal), 0f, 1e-6f);
        Assert.True(plane.TryGetHeights(out var planeHeights));
        Assert.True(planeHeights.TryNormalAt(1000f, 1000f, out var tileNormal));
        Assert.Equal(planeNormal, tileNormal);

        var normals = new byte[33 * 33 * 3];
        for (var v = 0; v < 33 * 33; v++)
        {
            normals[v * 3 + 2] = 127;
        }

        normals[1 * 3] = 127;
        normals[1 * 3 + 2] = 0;
        var stored = Cell(heights, 4096f, new LandVisualData { VertexNormals = normals });
        var surface = DrawnTerrainSurface.Create(stored, DecodedTerrainCell.Decode(stored), BethesdaGame.Skyrim, 4096f);
        Assert.NotNull(surface);
        Assert.Equal(DrawnTerrainNormalSource.StoredVertexNormals, surface.NormalSource);
        Assert.True(surface.TryNormalAt(96f, 32f, out var normal));
        Assert.InRange(Vector3.Distance(Vector3.Normalize(new Vector3(0.5f, 0f, 0.5f)), normal), 0f, 1e-6f);

        // Without VNML, vertex (1, 1) raised 256: the mesh normals of the south triangle (v0, v1, v34) are +Z,
        // (0, -2, 1) / sqrt 5 (v1 on the south edge, one-sided over one spacing) and +Z, so (96, 32) mixes them
        // 0.25, 0.5, 0.25. Near miss: the triangle's flat face normal, (0, -2, 1) / sqrt 5 itself.
        var bump = new float[33, 33];
        bump[1, 1] = 256f;
        var bumpCell = Cell(bump, 4096f);
        var smooth = DrawnTerrainSurface.Create(bumpCell, DecodedTerrainCell.Decode(bumpCell), BethesdaGame.Skyrim,
            4096f);
        Assert.NotNull(smooth);
        Assert.True(smooth.TryNormalAt(96f, 32f, out var mixed));
        var rootFive = MathF.Sqrt(5f);
        var expectedMix = Vector3.Normalize(new Vector3(0f, -1f / rootFive, 0.5f + 0.5f / rootFive));
        Assert.InRange(Vector3.Distance(expectedMix, mixed), 0f, 1e-6f);
        Assert.True(Vector3.Distance(Vector3.Normalize(new Vector3(0f, -2f, 1f)), mixed) > 0.1f);
    }

    [Fact]
    public void HiddenQuadrantsFollowTheMaskAndTheMiddleLinesBelongToBothHalves()
    {
        // Quadrant 1 (south-east) hidden. A point on the middle line x = 2048 lies in the drawn south-west quadrant
        // too, as LandQuadrants.IsVertexHidden counts the middle vertices. Near misses: a half-open split (x >= half
        // is east only) hides (2048, 1000); a mask read north-first hides the north-east quadrant instead.
        var cell = Cell(new float[33, 33], 4096f);
        cell.HiddenLandQuadrants = 0x2;
        var surface = DrawnTerrainSurface.Create(cell, DecodedTerrainCell.Decode(cell), BethesdaGame.FalloutNewVegas,
            4096f);

        Assert.NotNull(surface);
        Assert.Equal((byte)0x2, surface.HiddenQuadrants);
        Assert.False(surface.IsHidden(1000f, 1000f));
        Assert.True(surface.IsHidden(3000f, 1000f));
        Assert.False(surface.IsHidden(1000f, 3000f));
        Assert.False(surface.IsHidden(3000f, 3000f));
        Assert.False(surface.IsHidden(2048f, 1000f));
        Assert.False(surface.IsHidden(3000f, 2048f));

        var all = Cell(new float[33, 33], 4096f);
        all.HiddenLandQuadrants = LandQuadrants.All;
        var hidden = DrawnTerrainSurface.Create(all, DecodedTerrainCell.Decode(all), BethesdaGame.Oblivion, 4096f);
        Assert.NotNull(hidden);
        Assert.True(hidden.IsHidden(2048f, 2048f));
        Assert.True(hidden.IsHidden(10f, 4000f));
    }

    [Fact]
    public void ACellWithoutTerrainOrWithoutAWidthDrawsNoSurface()
    {
        var empty = new CellRecord { FormId = 0x11, GridX = 0, GridY = 0 };
        Assert.Null(DrawnTerrainSurface.Create(empty, DecodedTerrainCell.Decode(empty), BethesdaGame.Skyrim, 4096f));

        var cell = Cell(new float[33, 33], 4096f);
        var grid = DecodedTerrainCell.Decode(cell);
        Assert.Null(DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Skyrim, 0f));
        Assert.Null(DrawnTerrainSurface.Create(cell, grid, BethesdaGame.Skyrim, float.NaN));
    }

    [Fact]
    public void TheRenderCacheSuppliesItsGameItsAnalysisGridAndTheGameCellWidth()
    {
        // A cell without its own width takes the game's (Starfield 100); the analysis grid is the cache's own array.
        var cell = new CellRecord
        {
            FormId = 0x12,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = Twisted(33) }
        };
        var cache = new WorldRenderCache { Game = BethesdaGame.Oblivion };
        var surface = DrawnTerrainSurface.Create(cell, cache);

        Assert.NotNull(surface);
        Assert.Equal(TerrainTriangleTopology.AlternatingCheckerboard, surface.Topology);
        Assert.Equal(4096f, surface.CellWorldSize);
        Assert.True(surface.TryGetHeights(out var heights));
        Assert.True(heights.Values == new ReadOnlySpan<float>(cache.GetTerrain(cell).Heights));

        var starfield = new WorldRenderCache { Game = BethesdaGame.Starfield };
        var planet = DrawnTerrainSurface.Create(cell, starfield);
        Assert.NotNull(planet);
        Assert.Equal(100f, planet.CellWorldSize);
        Assert.Equal(100f / 32f, planet.Spacing);
        Assert.Equal(TerrainTriangleTopology.FixedSouthEastNorthWest, planet.Topology);
    }

    private static float[,] Twisted(int edge)
    {
        var heights = new float[edge, edge];
        for (var y = 0; y < edge; y++)
        {
            for (var x = 0; x < edge; x++)
            {
                heights[y, x] = 8f * ((3 * x + 5 * y + x * y) % 11);
            }
        }

        return heights;
    }

    private static CellRecord Cell(float[,] heights, float cellSize, LandVisualData? visual = null)
    {
        return new CellRecord
        {
            FormId = 0x13,
            GridX = 0,
            GridY = 0,
            CellWorldSize = cellSize,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights },
            LandVisualData = visual
        };
    }
}
