using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The cell-major index buffers of a terrain LOD patch (FO76-TERRLOD 4.9, T6; revision 2a R2-M1), checked against the
///     production emission of <c>TerrainMeshBuilder.BuildSharedIndexBufferData(129, topology)</c> rather than a copy of
///     the code under test. Every quad of either buffer is six consecutive indices; its quad is the one whose south-west
///     vertex v00 = j x 129 + i is the smallest of the six.
/// </summary>
public sealed class TerrainLodIndexBuffersTests
{
    private const int N = TerrainLodPatchKey.GridSize;

    /// <summary>
    ///     Per level, the cell ranges tile the buffer in cell-major order (rows south first, west to east), each
    ///     6 x (128 &gt;&gt; l)² indices (24,576, 6,144, 1,536, 384), 98,304 in all; and in BOTH buffers each range holds
    ///     exactly its own cell's quads, every quad's six indices among that quad's four corners. Near miss: a range that
    ///     is right in count but laid out quadrant-major, or row-major over the patch, holds quads of other cells.
    /// </summary>
    [Theory]
    [InlineData(1, 24_576)]
    [InlineData(2, 6_144)]
    [InlineData(3, 1_536)]
    [InlineData(4, 384)]
    public void CellRanges_TileTheBufferCellByCell(int level, int indicesPerCell)
    {
        Assert.Equal(indicesPerCell, TerrainLodIndexBuffers.IndicesPerCell(level));
        var cells = 1 << level;
        var quadsPerCell = 128 >> level;
        var next = 0;
        for (var row = 0; row < cells; row++)
        {
            for (var column = 0; column < cells; column++)
            {
                var (start, count) = TerrainLodIndexBuffers.CellRange(level, column, row);
                Assert.Equal(next, start);
                Assert.Equal(indicesPerCell, count);
                next += count;
            }
        }

        Assert.Equal(98_304, next);
        Assert.Equal(98_304, TerrainLodIndexBuffers.IndexCount);

        foreach (var southwestNortheast in new[] { false, true })
        {
            var buffer = TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast);
            Assert.Equal(98_304, buffer.Length);
            for (var row = 0; row < cells; row++)
            {
                for (var column = 0; column < cells; column++)
                {
                    var (start, count) = TerrainLodIndexBuffers.CellRange(level, column, row);
                    var quads = new HashSet<(int I, int J)>();
                    for (var k = start; k < start + count; k += 6)
                    {
                        var group = buffer.AsSpan(k, 6).ToArray();
                        int v00 = group.Min();
                        var (i, j) = (v00 % N, v00 / N);
                        int[] corners = [v00, v00 + 1, v00 + N, v00 + N + 1];
                        Assert.All(group, index => Assert.Contains((int)index, corners));
                        Assert.InRange(i, column * quadsPerCell, (column + 1) * quadsPerCell - 1);
                        Assert.InRange(j, row * quadsPerCell, (row + 1) * quadsPerCell - 1);
                        Assert.True(quads.Add((i, j)));
                    }

                    Assert.Equal(quadsPerCell * quadsPerCell, quads.Count);
                }
            }
        }
    }

    /// <summary>
    ///     The south-east to north-west buffer holds exactly the triangles (winding included) of the production Fallout 76
    ///     buffer, <c>BuildSharedIndexBufferData(129, FixedSouthEastNorthWest)</c>, order aside. Near miss: the production
    ///     buffer is quadrant-ordered (four 64 x 64 quadrants, each row-major), so at levels 2 to 4 its first cell-sized
    ///     slice is not cell (0, 0) (it runs along the quadrant's first row, past the cell's east side). At level 1 a cell
    ///     IS a quadrant and the two orders coincide, which the test states rather than hides.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SoutheastNorthwest_HoldsTheProductionTriangles(int level)
    {
        var ours = TerrainLodIndexBuffers.BuildCellMajor(level, false);
        var production = TerrainMeshBuilder.BuildSharedIndexBufferData(N, TerrainTriangleTopology.FixedSouthEastNorthWest);
        Assert.Equal(production.Length, ours.Length);
        Assert.Equal(SortedTriangles(production), SortedTriangles(ours));

        var (start, count) = TerrainLodIndexBuffers.CellRange(level, 0, 0);
        var productionSlice = production.AsSpan(start, count).ToArray();
        var ourSlice = ours.AsSpan(start, count).ToArray();
        if (level == 1)
        {
            Assert.Equal(productionSlice, ourSlice);
        }
        else
        {
            Assert.NotEqual(productionSlice, ourSlice);
            Assert.Contains(productionSlice, index => index % N > 128 >> level);
        }
    }

    /// <summary>
    ///     Quad by quad against the production checkerboard, <c>BuildSharedIndexBufferData(129,
    ///     AlternatingCheckerboard)</c>, which splits quad (c, r) south-west to north-east when c + r is even
    ///     (<c>TerrainMeshBuilder.cs:395-402</c>) and south-east to north-west when odd (:406-411): the south-west to
    ///     north-east buffer equals it at every even quad, the south-east to north-west buffer at every odd quad, and
    ///     each differs from it at the others (near miss: the SE-NW buffer used for a corner run differs at every even
    ///     quad). Both triangles of a SW-NE quad hold v00 and v11; both of a SE-NW quad hold v10 and v01.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void SouthwestNortheast_IsTheCheckerboardsEvenQuad(int level)
    {
        var checkerboard = QuadsOf(
            TerrainMeshBuilder.BuildSharedIndexBufferData(N, TerrainTriangleTopology.AlternatingCheckerboard));
        var southwest = QuadsOf(TerrainLodIndexBuffers.BuildCellMajor(level, true));
        var southeast = QuadsOf(TerrainLodIndexBuffers.BuildCellMajor(level, false));
        Assert.Equal(128 * 128, checkerboard.Count);
        Assert.Equal(128 * 128, southwest.Count);
        Assert.Equal(128 * 128, southeast.Count);

        for (var j = 0; j < 128; j++)
        {
            for (var i = 0; i < 128; i++)
            {
                var v00 = j * N + i;
                var even = ((i + j) & 1) == 0;
                Assert.Equal(even, checkerboard[v00].SequenceEqual(southwest[v00]));
                Assert.Equal(!even, checkerboard[v00].SequenceEqual(southeast[v00]));

                var sw = southwest[v00];
                Assert.Contains(v00, sw.AsSpan(0, 3).ToArray());
                Assert.Contains(v00 + N + 1, sw.AsSpan(0, 3).ToArray());
                Assert.Contains(v00, sw.AsSpan(3, 3).ToArray());
                Assert.Contains(v00 + N + 1, sw.AsSpan(3, 3).ToArray());
                var se = southeast[v00];
                Assert.Contains(v00 + 1, se.AsSpan(0, 3).ToArray());
                Assert.Contains(v00 + N, se.AsSpan(0, 3).ToArray());
                Assert.Contains(v00 + 1, se.AsSpan(3, 3).ToArray());
                Assert.Contains(v00 + N, se.AsSpan(3, 3).ToArray());
            }
        }
    }

    /// <summary>
    ///     Only BTD levels 1 to 4 have patches (level 0 stays the full-resolution path; the file stores nothing coarser
    ///     than 4), and a cell outside the patch has no range.
    /// </summary>
    [Fact]
    public void Levels_OutsideOneToFourAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodIndexBuffers.BuildCellMajor(0, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodIndexBuffers.BuildCellMajor(5, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodIndexBuffers.IndicesPerCell(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodIndexBuffers.CellRange(2, 4, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodIndexBuffers.CellRange(2, 0, -1));
        Assert.Equal((98_304 - 6_144, 6_144), TerrainLodIndexBuffers.CellRange(2, 3, 3));
    }

    private static List<(int A, int B, int C)> SortedTriangles(ushort[] indices)
    {
        var triangles = new List<(int A, int B, int C)>(indices.Length / 3);
        for (var t = 0; t < indices.Length; t += 3)
        {
            triangles.Add((indices[t], indices[t + 1], indices[t + 2]));
        }

        triangles.Sort();
        return triangles;
    }

    /// <summary>Each quad's six indices, keyed by its south-west vertex (the smallest of the six).</summary>
    private static Dictionary<int, int[]> QuadsOf(ushort[] indices)
    {
        var quads = new Dictionary<int, int[]>();
        for (var k = 0; k < indices.Length; k += 6)
        {
            var group = new int[6];
            for (var m = 0; m < 6; m++)
            {
                group[m] = indices[k + m];
            }

            quads.Add(group.Min(), group);
        }

        return quads;
    }
}
