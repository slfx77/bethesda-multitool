using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     The engines' LAND triangulation (docs/formats/landscape-triangulation-20261027.md): quadrant square (c, r),
///     counted from the quadrant's south-west vertex, is drawn south-west to north-east when c + r is even and
///     south-east to north-west when odd, in Fallout 3, New Vegas, Skyrim and Oblivion (read in each engine and
///     independently verified). Morrowind draws the same checkerboard one 512-unit texture square at a time. The games
///     nobody has read keep the legacy fixed diagonal.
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
        var topology = TerrainSurfaceTopology.ForGame(game);
        Assert.True(TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology, 0, 0));
        Assert.False(TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology, 1, 0));
    }

    [Fact]
    public void ForGame_MorrowindDrawsItsTextureSquares()
    {
        // Morrowind.exe builds one 5 x 5 NiTriShape per texture square (0x412bf0) from a triangle table split
        // south-west to north-east when row + column is even (0x4ca3c0). Near miss: the fixed diagonal Morrowind kept
        // while unread, and the plain checkerboard, whose shared vertices cannot carry each square's own blend.
        Assert.Equal(TerrainTriangleTopology.MorrowindTextureSquares, TerrainSurfaceTopology.ForGame(BethesdaGame.Morrowind));
        Assert.Equal(TerrainTriangleTopology.MorrowindTextureSquares,
            TerrainSurfaceTopology.ForRenderCache(new WorldRenderCache { Game = BethesdaGame.Morrowind }));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(3, 3, true)]
    [InlineData(4, 1, false)]
    [InlineData(63, 62, false)]
    public void UsesSouthwestNortheastDiagonal_MorrowindSquaresAlternateWithTheCheckerboard(int x, int y, bool even)
    {
        // Square-local parity equals grid parity because squares start on multiples of 4. Near miss: a member that
        // only the plain checkerboard alternates, which would draw Morrowind with the fixed diagonal again.
        Assert.Equal(even, TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(
            TerrainTriangleTopology.MorrowindTextureSquares, x, y));
        Assert.Equal(even, TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(
            TerrainTriangleTopology.AlternatingCheckerboard, x, y));
        Assert.False(TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(
            TerrainTriangleTopology.FixedSouthEastNorthWest, x, y));
    }

    [Theory]
    [InlineData(BethesdaGame.Unknown)]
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
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Unknown, false)]
    public void ForRenderCache_FollowsTheCacheGame(BethesdaGame game, bool checkerboard)
    {
        // TerrainRenderer12 (WINDOWS_GUI only) and TerrainRaycaster take their topology here, so the live view's
        // drawing and its picking cannot disagree. Near miss: a helper that ignores the cache and stays fixed fails the
        // alternating games; one that ignores the game and alternates fails Fallout 4 and Unknown.
        var expected = checkerboard
            ? TerrainTriangleTopology.AlternatingCheckerboard
            : TerrainTriangleTopology.FixedSouthEastNorthWest;

        Assert.Equal(expected, TerrainSurfaceTopology.ForRenderCache(new WorldRenderCache { Game = game }));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void ForRenderCache_FalloutKeepsQuadrantsWithAlternatingDiagonals(BethesdaGame game)
    {
        var topology = TerrainSurfaceTopology.ForRenderCache(new WorldRenderCache { Game = game });

        Assert.Equal(TerrainTriangleTopology.FalloutLandQuadrants, topology);
        Assert.True(TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology, 0, 0));
        Assert.False(TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology, 1, 0));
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

    [Fact]
    public void TrySampleTriangle_PreviousSquareTakesAGridLineAndTheUnitBandAfterIt()
    {
        // GetCoordData (docs/formats/landscape-triangulation-20261027.md, section 2, ev-15): the square index is
        // trunc(v / 128), less one when trunc(v) is a non-zero multiple of 128, so an interior grid line and the
        // one-unit band after it belong to the square before; the cell's own edges keep their squares. Flat ground
        // with three vertices raised 128 units: (0, 0) tilts square (0, 0); (15, 1) is the north-west corner of
        // square (15, 0), odd, beside the quadrant line x = 2048; (30, 0) tilts square (30, 0) beside the east edge.
        // Every expected value is worked by hand from the triangle the rule picks. Near misses: the floor (NextSquare,
        // BMT's grass before 2026-11-20) fails the four line and band samples, a two-unit band fails x = 129, an index
        // dropped again after the clamp fails x = 4096 (square 30: height -128), and a drop at x = 0 leaves the grid.
        var heights = new float[33 * 33];
        heights[0] = 128f;
        heights[1 * 33 + 15] = 128f;
        heights[30] = 128f;
        var up = Vector3.UnitZ;
        var east = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        var north = Vector3.Normalize(new Vector3(0f, 1f, 1f));

        // On the line x = 128: square (0, 0) is even, its south triangle holds the raised v00; square (1, 0) is flat.
        Check(128f, 32f, 0f, east, 0f, up);
        // Half a unit past the line: that south triangle's plane extrapolated, 128 x (1 - 1.00390625) = -0.5.
        Check(128.5f, 32f, -0.5f, east, 0f, up);
        // One unit past the line the band has ended: square (1, 0) either way.
        Check(129f, 32f, 0f, up, 0f, up);
        // The cell's west edge is no interior line: square (0, 0)'s west triangle, 128 x 0.75 = 96, either way.
        Check(0f, 32f, 96f, north, 96f, north);
        // The quadrant line x = 2048: square (15, 0) is odd and its north-east triangle holds the raised v01.
        Check(2048f, 32f, 0f, east, 0f, up);
        // The line y = 128: square (0, 0)'s west triangle before it, the flat square (0, 1) after it.
        Check(32f, 128f, 0f, north, 0f, up);
        // The east edge stays square 31, flat, either way.
        Check(4096f, 32f, 0f, up, 0f, up);

        void Check(float x, float y, float previousHeight, Vector3 previousNormal, float nextHeight, Vector3 nextNormal)
        {
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, 33, x, y, 128f,
                TerrainTriangleTopology.AlternatingCheckerboard, TerrainGridLineOwner.PreviousSquare,
                out var previous, out var previousUp));
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, 33, x, y, 128f,
                TerrainTriangleTopology.AlternatingCheckerboard, TerrainGridLineOwner.NextSquare,
                out var next, out var nextUp));
            Assert.Equal(previousHeight, previous);
            Assert.InRange(Vector3.Distance(previousNormal, previousUp), 0f, 1e-6f);
            Assert.Equal(nextHeight, next);
            Assert.InRange(Vector3.Distance(nextNormal, nextUp), 0f, 1e-6f);
        }
    }
}
