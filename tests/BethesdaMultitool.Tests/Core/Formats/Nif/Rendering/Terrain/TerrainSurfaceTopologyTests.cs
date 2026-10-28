using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     The engines' LAND triangulation (docs/formats/landscape-triangulation-20261027.md): quadrant square (c, r),
///     counted from the quadrant's south-west vertex, is drawn south-west to north-east when c + r is even and
///     south-east to north-west when odd, in Fallout 3, New Vegas, Skyrim and Oblivion (read in each engine and
///     independently verified). The games nobody has read keep the legacy fixed diagonal.
/// </summary>
public sealed class TerrainSurfaceTopologyTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void ForGame_ReadGamesDrawTheEngineCheckerboard(BethesdaGame game)
    {
        // Near miss: the selector before Skyrim and Oblivion were read, which gave both the fixed diagonal.
        Assert.Equal(TerrainTriangleTopology.AlternatingCheckerboard, TerrainSurfaceTopology.ForGame(game));
    }

    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void ForGame_UnreadGamesKeepTheLegacyDiagonal(BethesdaGame game)
    {
        // Near miss: "every TES4-era and Creation game alternates", which would reach Fallout 4, Fallout 76 and
        // Starfield with no read behind it.
        Assert.Equal(TerrainTriangleTopology.FixedSouthEastNorthWest, TerrainSurfaceTopology.ForGame(game));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim, true)]
    [InlineData(BethesdaGame.Oblivion, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Unknown, false)]
    public void ForRenderCache_FollowsTheCacheGame(BethesdaGame game, bool checkerboard)
    {
        // TerrainRenderer12 (WINDOWS_GUI only) and TerrainRaycaster take their topology here, so the live view's
        // drawing and its picking cannot disagree. Near miss: a helper that ignores the cache and stays fixed fails the
        // four read games; one that ignores the game and alternates fails Fallout 4 and Unknown.
        var expected = checkerboard
            ? TerrainTriangleTopology.AlternatingCheckerboard
            : TerrainTriangleTopology.FixedSouthEastNorthWest;

        Assert.Equal(expected, TerrainSurfaceTopology.ForRenderCache(new WorldRenderCache { Game = game }));
    }

    [Fact]
    public void ForRenderCache_WithoutACacheKeepsTheLegacyDiagonal()
    {
        // A caller without a render cache (TerrainRenderer12.LoadData(cells), a raycast without one) draws what it
        // always drew. Near miss: a missing cache read as the checkerboard.
        Assert.Equal(TerrainTriangleTopology.FixedSouthEastNorthWest, TerrainSurfaceTopology.ForRenderCache(null));
    }

    [Fact]
    public void TrySampleTriangle_CheckerboardCentersFollowEvenParityInEveryQuadrant()
    {
        // Integer heights 8 * ((3 i + 5 j + i j) % 11), i east and j north (multiples of 8, as VHGT gives). At a
        // square's center the checkerboard returns (h00 + h11) / 2 on an even square and (h10 + h01) / 2 on an odd one;
        // the fixed diagonal returns (h10 + h01) / 2 on both. One even and one odd square in each quadrant, every one
        // twisted. Near misses, each failing at least one sample: the opposite phase (even and odd swapped), a parity
        // flip on quadrants 1 and 2, a fixed south-west to north-east diagonal, and bilinear interpolation (the mean of
        // the four corners, at least 2 units from either diagonal here).
        var heights = new float[33 * 33];
        for (var j = 0; j < 33; j++)
        {
            for (var i = 0; i < 33; i++)
            {
                heights[j * 33 + i] = 8f * ((3 * i + 5 * j + i * j) % 11);
            }
        }

        var checkerboard = TerrainSurfaceTopology.ForGame(BethesdaGame.Skyrim);
        (int I, int J)[] squares = [(2, 2), (3, 2), (18, 2), (19, 2), (2, 18), (3, 18), (18, 18), (19, 18)];
        float[] twists = [8f, 8f, 8f, 8f, -80f, 8f, 8f, 8f];
        for (var s = 0; s < squares.Length; s++)
        {
            var (i, j) = squares[s];
            var h00 = heights[j * 33 + i];
            var h10 = heights[j * 33 + i + 1];
            var h01 = heights[(j + 1) * 33 + i];
            var h11 = heights[(j + 1) * 33 + i + 1];

            // Fixture guard: a planar square could not tell any of the readings apart.
            Assert.Equal(twists[s], h00 + h11 - h10 - h01);

            var localX = (i + 0.5f) * 128f;
            var localY = (j + 0.5f) * 128f;
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(
                heights, 33, localX, localY, 128f, checkerboard, out var drawn, out _));
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(
                heights, 33, localX, localY, 128f, TerrainTriangleTopology.FixedSouthEastNorthWest,
                out var legacy, out _));

            var even = ((i + j) & 1) == 0;
            Assert.Equal(even ? (h00 + h11) / 2f : (h10 + h01) / 2f, drawn);
            Assert.Equal((h10 + h01) / 2f, legacy);
        }
    }
}
