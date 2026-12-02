using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     TerrainSurfaceTopology.TryLocateTriangle: the drawn triangle under a point and the point's weights on it, for every
///     topology at the native grid sizes (33 VHGT at 128 units, 65 Morrowind at 128, 129 BTD at 32 and at Starfield's
///     0.78125), and TrySampleTriangle, rebuilt on it, unchanged bit for bit against a frozen copy of the code it
///     replaced. Square (c, r), counted from the cell's south-west vertex, is split south-west to north-east when
///     c + r is even under the checkerboard and Morrowind's squares (docs/formats/landscape-triangulation-20261027.md;
///     morrowind-engine.md), south-east to north-west otherwise and always under the legacy diagonal.
/// </summary>
public sealed class TerrainSurfaceTopologyLocateTests
{
    [Theory]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 33, 4096f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 33, 4096f)]
    [InlineData(TerrainTriangleTopology.MorrowindTextureSquares, 33, 4096f)]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 65, 8192f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 65, 8192f)]
    [InlineData(TerrainTriangleTopology.MorrowindTextureSquares, 65, 8192f)]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 129, 4096f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 129, 4096f)]
    [InlineData(TerrainTriangleTopology.MorrowindTextureSquares, 129, 4096f)]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 129, 100f)]
    internal void EverySquareTakesTheDiagonalItsParityNames(TerrainTriangleTopology topology, int gridSize,
        float cellSize)
    {
        // Four points a square, one in each of the four triangles the two diagonals can make, none on a diagonal.
        // The weights must be the point's barycentrics on three distinct corners of that square (non-negative, summing
        // to 1, rebuilding the point), and the triangle must hold the diagonal the parity names. Near misses: parity
        // taken on north-origin rows (Edge - 2 is odd, so every diagonal flips), the opposite phase, the fixed diagonal
        // for the read topologies, and any triangle of a neighbouring square.
        var spacing = cellSize / (gridSize - 1);
        var tolerance = cellSize * 1e-5f;
        (float X, float Y)[] fractions = [(0.2f, 0.6f), (0.6f, 0.2f), (0.8f, 0.4f), (0.4f, 0.8f)];
        for (var r = 0; r < gridSize - 1; r++)
        {
            for (var c = 0; c < gridSize - 1; c++)
            {
                var southWest = r * gridSize + c;
                var southEast = southWest + 1;
                var northWest = southWest + gridSize;
                var northEast = northWest + 1;
                var southWestToNorthEast = topology != TerrainTriangleTopology.FixedSouthEastNorthWest &&
                                           ((c + r) & 1) == 0;
                foreach (var (fx, fy) in fractions)
                {
                    var x = (c + fx) * spacing;
                    var y = (r + fy) * spacing;
                    Assert.True(TerrainSurfaceTopology.TryLocateTriangle(gridSize, x, y, spacing, topology,
                        out var i0, out var i1, out var i2, out var b0, out var b1, out var b2));
                    int[] corners = [i0, i1, i2];
                    foreach (var corner in corners)
                    {
                        Assert.True(corner == southWest || corner == southEast || corner == northWest ||
                                    corner == northEast);
                    }

                    Assert.True(i0 != i1 && i1 != i2 && i0 != i2);
                    Assert.True(southWestToNorthEast
                        ? Array.IndexOf(corners, southWest) >= 0 && Array.IndexOf(corners, northEast) >= 0
                        : Array.IndexOf(corners, southEast) >= 0 && Array.IndexOf(corners, northWest) >= 0);
                    Assert.InRange(b0, 0f, 1f);
                    Assert.InRange(b1, 0f, 1f);
                    Assert.InRange(b2, 0f, 1f);
                    Assert.InRange(b0 + b1 + b2, 1f - 1e-6f, 1f + 1e-6f);
                    var rebuilt = Position(i0, gridSize, spacing) * b0 + Position(i1, gridSize, spacing) * b1 +
                                  Position(i2, gridSize, spacing) * b2;
                    Assert.InRange(rebuilt.X, x - tolerance, x + tolerance);
                    Assert.InRange(rebuilt.Y, y - tolerance, y + tolerance);
                }
            }
        }
    }

    [Theory]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 33, 4096f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 33, 4096f)]
    [InlineData(TerrainTriangleTopology.MorrowindTextureSquares, 65, 8192f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 65, 8192f)]
    [InlineData(TerrainTriangleTopology.FixedSouthEastNorthWest, 129, 4096f)]
    [InlineData(TerrainTriangleTopology.AlternatingCheckerboard, 129, 100f)]
    internal void CornersAndEdgesWeighOnlyTheirOwnVertices(TerrainTriangleTopology topology, int gridSize,
        float cellSize)
    {
        // A corner is its own vertex, weight 1; a point halfway along an edge is the two vertices beside it, 0.5 each,
        // on all four edges, the far ones included (the last square, never one past it). Rows count from the south
        // edge: the north-west corner is (gridSize - 1) * gridSize. Near misses: north-origin rows put the south-west
        // corner at (gridSize - 1) * gridSize; a far edge that opened a square past the grid indexes out of it.
        var spacing = cellSize / (gridSize - 1);
        var span = spacing * (gridSize - 1);
        var last = gridSize - 1;
        AssertWeights(0f, 0f, (0, 1f));
        AssertWeights(span, 0f, (last, 1f));
        AssertWeights(0f, span, (last * gridSize, 1f));
        AssertWeights(span, span, (last * gridSize + last, 1f));
        for (var k = 0; k < last; k++)
        {
            var middle = (k + 0.5f) * spacing;
            AssertWeights(middle, 0f, (k, 0.5f), (k + 1, 0.5f));
            AssertWeights(middle, span, (last * gridSize + k, 0.5f), (last * gridSize + k + 1, 0.5f));
            AssertWeights(0f, middle, (k * gridSize, 0.5f), ((k + 1) * gridSize, 0.5f));
            AssertWeights(span, middle, (k * gridSize + last, 0.5f), ((k + 1) * gridSize + last, 0.5f));
        }

        void AssertWeights(float x, float y, params (int Index, float Weight)[] expected)
        {
            Assert.True(TerrainSurfaceTopology.TryLocateTriangle(gridSize, x, y, spacing, topology,
                out var i0, out var i1, out var i2, out var b0, out var b1, out var b2));
            (int Index, float Weight)[] located = [(i0, b0), (i1, b1), (i2, b2)];
            foreach (var (index, weight) in located)
            {
                Assert.InRange(index, 0, gridSize * gridSize - 1);
                var wanted = 0f;
                foreach (var (expectedIndex, expectedWeight) in expected)
                {
                    if (expectedIndex == index)
                    {
                        wanted = expectedWeight;
                    }
                }

                Assert.Equal(wanted, weight);
            }

            foreach (var (expectedIndex, _) in expected)
            {
                Assert.Contains(expectedIndex, new[] { i0, i1, i2 });
            }
        }
    }

    [Theory]
    [InlineData(33, 4096f)]
    [InlineData(65, 8192f)]
    [InlineData(129, 4096f)]
    [InlineData(129, 100f)]
    public void PointsOutsideTheCellOrNotFiniteAreRefused(int gridSize, float cellSize)
    {
        // The far edges belong to the cell; one float step past them, or before the near edges, does not. Near miss:
        // a clamp of the point itself, which would answer for the neighbouring cell's ground.
        var spacing = cellSize / (gridSize - 1);
        var span = spacing * (gridSize - 1);
        Assert.True(Locate(gridSize, span, span, spacing));
        Assert.False(Locate(gridSize, MathF.BitIncrement(span), 0f, spacing));
        Assert.False(Locate(gridSize, 0f, MathF.BitIncrement(span), spacing));
        Assert.False(Locate(gridSize, MathF.BitDecrement(0f), 0f, spacing));
        Assert.False(Locate(gridSize, 0f, MathF.BitDecrement(0f), spacing));
        Assert.False(Locate(gridSize, float.NaN, 0f, spacing));
        Assert.False(Locate(gridSize, 0f, float.PositiveInfinity, spacing));
        Assert.False(Locate(gridSize, 0f, 0f, 0f));
        Assert.False(Locate(gridSize, 0f, 0f, float.NaN));
        Assert.False(Locate(1, 0f, 0f, spacing));
    }

    [Fact]
    public void AVertexCoordinateRoundingPastTheLastVertexIsClampedIntoTheLastSquare()
    {
        // 33, 65 and 129 have power-of-two spans, so span / spacing is exact there; a 7-vertex grid at 1.7 units is
        // not: the far edge divides to 6.0000005. The clamp keeps it the last square's far vertex at weight exactly 1,
        // with no weight below 0. Near miss: no clamp, a fraction of 1.0000005 and a weight of -5e-7.
        const int gridSize = 7;
        const float spacing = 1.7f;
        var span = spacing * (gridSize - 1);
        Assert.True(span / spacing > gridSize - 1); // Fixture guard: the rounding the clamp exists for.

        foreach (var topology in new[]
                 {
                     TerrainTriangleTopology.FixedSouthEastNorthWest, TerrainTriangleTopology.AlternatingCheckerboard
                 })
        {
            Assert.True(TerrainSurfaceTopology.TryLocateTriangle(gridSize, span, span, spacing, topology,
                out var i0, out var i1, out var i2, out var b0, out var b1, out var b2));
            (int Index, float Weight)[] located = [(i0, b0), (i1, b1), (i2, b2)];
            foreach (var (index, weight) in located)
            {
                Assert.InRange(index, 0, gridSize * gridSize - 1);
                Assert.Equal(index == gridSize * gridSize - 1 ? 1f : 0f, weight);
            }
        }
    }

    [Theory]
    [InlineData(33, 4096f, 11)]
    [InlineData(65, 8192f, 12)]
    [InlineData(129, 4096f, 13)]
    [InlineData(129, 100f, 14)]
    public void TrySampleTriangleIsUnchangedBitForBit(int gridSize, float cellSize, int seed)
    {
        // TrySampleTriangle now takes its triangle and weights from TryLocateTriangle. Against a frozen copy of the code
        // it replaced (LegacySample, verbatim but for names), every topology and grid-line owner must give the same
        // success, height bits and normal bits: random points in and just outside the cell, every grid line, points
        // inside the one-unit band after each line, and a non-finite corner that must still refuse its whole square.
        var random = new Random(seed);
        var spacing = cellSize / (gridSize - 1);
        var span = spacing * (gridSize - 1);
        var heights = new float[gridSize * gridSize];
        for (var i = 0; i < heights.Length; i++)
        {
            heights[i] = (float)(random.NextDouble() * 4000.0 - 2000.0);
        }

        heights[3 * gridSize + 5] = float.NaN;
        var points = new List<(float X, float Y)>();
        for (var i = 0; i < 4000; i++)
        {
            points.Add(((float)(random.NextDouble() * span * 1.02 - span * 0.01),
                (float)(random.NextDouble() * span * 1.02 - span * 0.01)));
        }

        for (var k = 0; k < gridSize; k++)
        {
            var line = k * spacing;
            var across = (float)(random.NextDouble() * span);
            points.Add((line, across));
            points.Add((across, line));
            points.Add((line + 0.5f, across));
            points.Add((across, line + 0.999f));
            points.Add((line, line));
        }

        TerrainTriangleTopology[] topologies =
        [
            TerrainTriangleTopology.FixedSouthEastNorthWest, TerrainTriangleTopology.AlternatingCheckerboard,
            TerrainTriangleTopology.MorrowindTextureSquares
        ];
        TerrainGridLineOwner[] owners = [TerrainGridLineOwner.NextSquare, TerrainGridLineOwner.PreviousSquare];
        foreach (var topology in topologies)
        {
            foreach (var owner in owners)
            {
                foreach (var (x, y) in points)
                {
                    var expected = LegacySample(heights, gridSize, x, y, spacing, topology, owner,
                        out var legacyHeight, out var legacyNormal);
                    var actual = TerrainSurfaceTopology.TrySampleTriangle(heights, gridSize, x, y, spacing, topology,
                        owner, out var height, out var normal);
                    Assert.Equal(expected, actual);
                    Assert.Equal(BitConverter.SingleToInt32Bits(legacyHeight), BitConverter.SingleToInt32Bits(height));
                    Assert.Equal(BitConverter.SingleToInt32Bits(legacyNormal.X), BitConverter.SingleToInt32Bits(normal.X));
                    Assert.Equal(BitConverter.SingleToInt32Bits(legacyNormal.Y), BitConverter.SingleToInt32Bits(normal.Y));
                    Assert.Equal(BitConverter.SingleToInt32Bits(legacyNormal.Z), BitConverter.SingleToInt32Bits(normal.Z));
                }
            }
        }
    }

    private static bool Locate(int gridSize, float x, float y, float spacing)
    {
        return TerrainSurfaceTopology.TryLocateTriangle(gridSize, x, y, spacing,
            TerrainTriangleTopology.AlternatingCheckerboard, out _, out _, out _, out _, out _, out _);
    }

    private static Vector2 Position(int index, int gridSize, float spacing)
    {
        return new Vector2(index % gridSize * spacing, index / gridSize * spacing);
    }

    /// <summary>TerrainSurfaceTopology.TrySampleTriangle as it stood before TryLocateTriangle (2026-12-01).</summary>
    private static bool LegacySample(ReadOnlySpan<float> heights, int gridSize, float localX, float localY,
        float spacing, TerrainTriangleTopology topology, TerrainGridLineOwner gridLineOwner, out float height,
        out Vector3 normal)
    {
        height = 0f;
        normal = Vector3.UnitZ;
        if (gridSize < 2 || heights.Length < gridSize * gridSize ||
            !float.IsFinite(localX) || !float.IsFinite(localY) ||
            !float.IsFinite(spacing) || spacing <= 0f)
        {
            return false;
        }

        var span = spacing * (gridSize - 1);
        if (localX < 0f || localY < 0f || localX > span || localY > span)
        {
            return false;
        }

        var vertexX = Math.Clamp(localX / spacing, 0f, gridSize - 1f);
        var vertexY = Math.Clamp(localY / spacing, 0f, gridSize - 1f);
        var quadX = LegacySquareIndex(localX, vertexX, spacing, gridSize, gridLineOwner);
        var quadY = LegacySquareIndex(localY, vertexY, spacing, gridSize, gridLineOwner);
        var fractionX = vertexX - quadX;
        var fractionY = vertexY - quadY;

        var row0 = quadY * gridSize;
        var row1 = (quadY + 1) * gridSize;
        var h00 = heights[row0 + quadX];
        var h10 = heights[row0 + quadX + 1];
        var h01 = heights[row1 + quadX];
        var h11 = heights[row1 + quadX + 1];
        if (!float.IsFinite(h00) || !float.IsFinite(h10) ||
            !float.IsFinite(h01) || !float.IsFinite(h11))
        {
            return false;
        }

        Vector3 v0;
        Vector3 v1;
        Vector3 v2;
        if (topology != TerrainTriangleTopology.FixedSouthEastNorthWest && ((quadX + quadY) & 1) == 0)
        {
            if (fractionX <= fractionY)
            {
                height = h00 * (1f - fractionY) +
                         h01 * (fractionY - fractionX) +
                         h11 * fractionX;
                v0 = new Vector3(0f, 0f, h00);
                v1 = new Vector3(spacing, spacing, h11);
                v2 = new Vector3(0f, spacing, h01);
            }
            else
            {
                height = h00 * (1f - fractionX) +
                         h10 * (fractionX - fractionY) +
                         h11 * fractionY;
                v0 = new Vector3(0f, 0f, h00);
                v1 = new Vector3(spacing, 0f, h10);
                v2 = new Vector3(spacing, spacing, h11);
            }
        }
        else if (fractionX + fractionY <= 1f)
        {
            height = h00 * (1f - fractionX - fractionY) +
                     h10 * fractionX +
                     h01 * fractionY;
            v0 = new Vector3(0f, 0f, h00);
            v1 = new Vector3(spacing, 0f, h10);
            v2 = new Vector3(0f, spacing, h01);
        }
        else
        {
            height = h01 * (1f - fractionX) +
                     h10 * (1f - fractionY) +
                     h11 * (fractionX + fractionY - 1f);
            v0 = new Vector3(0f, spacing, h01);
            v1 = new Vector3(spacing, 0f, h10);
            v2 = new Vector3(spacing, spacing, h11);
        }

        var faceNormal = Vector3.Cross(v1 - v0, v2 - v0);
        var lengthSquared = faceNormal.LengthSquared();
        if (!float.IsFinite(height) || !float.IsFinite(lengthSquared) || lengthSquared <= 1e-20f)
        {
            height = 0f;
            normal = Vector3.UnitZ;
            return false;
        }

        normal = faceNormal / MathF.Sqrt(lengthSquared);
        return true;
    }

    private static int LegacySquareIndex(float local, float vertex, float spacing, int gridSize,
        TerrainGridLineOwner owner)
    {
        var index = (int)vertex;
        if (owner == TerrainGridLineOwner.PreviousSquare && index > 0 && local - index * spacing < 1f)
        {
            index--;
        }

        return Math.Min(index, gridSize - 2);
    }
}
