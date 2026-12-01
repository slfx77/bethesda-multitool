namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     The vertex and index layout Morrowind's terrain is drawn with: one 5 x 5 mesh per 512-unit texture square, as
///     Morrowind.exe builds it (0x412bf0: 16 block nodes of 16 NiTriShapes, 25 vertices and 32 triangles each). A
///     vertex on a square's edge is repeated in every square that shares it, so each square carries its own decal
///     alphas (<see cref="MorrowindLandTexturing" />) and a texture junction the engine leaves hard stays hard. Heights,
///     normals and colours are the LAND grid's, so the surface itself is unchanged.
///     <para>
///         Vertex <c>square * 25 + row * 5 + column</c>, with <c>square = sy * squaresPerEdge + sx</c> (west to east,
///         south to north), sits on grid vertex <c>(sx * 4 + column, sy * 4 + row)</c>. The terrain vertex shader
///         (<c>terrain_textured.vert.hlsl</c>, through the grid's <c>uSquareQuads</c> root constant) and
///         <see cref="TerrainCellGrid.PositionOf" /> invert that mapping, so the vertices still carry no X or Y.
///     </para>
/// </summary>
internal static class MorrowindLandSquareMesh
{
    /// <summary>
    ///     Whether a <paramref name="gridSize" /> grid divides into whole texture squares, an even number along each
    ///     edge so the four quadrant ranges split it (Morrowind's 65 grid: 16).
    /// </summary>
    internal static bool Supports(int gridSize)
    {
        return gridSize > 1 && (gridSize - 1) % (2 * MorrowindLandTexturing.SquareQuads) == 0;
    }

    /// <summary>Texture squares along an edge of a <paramref name="gridSize" /> grid (16 for Morrowind's 65).</summary>
    internal static int SquaresPerEdge(int gridSize)
    {
        return (gridSize - 1) / MorrowindLandTexturing.SquareQuads;
    }

    /// <summary>Vertices of a <paramref name="gridSize" /> cell drawn square by square (6,400 for 65).</summary>
    internal static int VertexCountFor(int gridSize)
    {
        var squares = SquaresPerEdge(gridSize);
        return squares * squares * MorrowindLandTexturing.VerticesPerSquare;
    }

    /// <summary>The LAND grid vertex (column, row from the south-west) that square-mesh vertex <paramref name="vertexIndex" /> repeats.</summary>
    internal static (int I, int J) GridIndexOf(int vertexIndex, int gridSize)
    {
        var squaresPerEdge = SquaresPerEdge(gridSize);
        var square = vertexIndex / MorrowindLandTexturing.VerticesPerSquare;
        var corner = vertexIndex % MorrowindLandTexturing.VerticesPerSquare;
        return (
            square % squaresPerEdge * MorrowindLandTexturing.SquareQuads + corner % MorrowindLandTexturing.SquareVertexEdge,
            square / squaresPerEdge * MorrowindLandTexturing.SquareQuads + corner / MorrowindLandTexturing.SquareVertexEdge);
    }

    /// <summary>
    ///     Copies each square's 25 vertices out of the row-major <paramref name="gridSize" /> grid
    ///     <paramref name="grid" /> (index <c>j * gridSize + i</c>) into <paramref name="vertices" />.
    /// </summary>
    internal static void ExpandVertices(ReadOnlySpan<TerrainVertex> grid, int gridSize, Span<TerrainVertex> vertices)
    {
        var count = VertexCountFor(gridSize);
        if (grid.Length < gridSize * gridSize || vertices.Length < count)
        {
            throw new ArgumentException(
                $"A {gridSize} grid needs {gridSize * gridSize} grid vertices and room for {count} square vertices.");
        }

        for (var vertex = 0; vertex < count; vertex++)
        {
            var (i, j) = GridIndexOf(vertex, gridSize);
            vertices[vertex] = grid[j * gridSize + i];
        }
    }

    /// <summary>
    ///     The index buffer every cell of a <paramref name="gridSize" /> worldspace shares: the squares in the four
    ///     quadrant ranges the shared grid uses (south-west, south-east, north-west, north-east; each quadrant's
    ///     squares row by row), so <c>LandQuadrants.VisibleIndexRanges</c> still names a quadrant's triangles. Each
    ///     quad is split by <see cref="TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal" /> on its grid
    ///     position, which for squares of 4 x 4 quads is the engine's per-square rule (column + row even).
    /// </summary>
    internal static void FillIndices(Span<ushort> indices, int gridSize, TerrainTriangleTopology topology)
    {
        var squaresPerEdge = SquaresPerEdge(gridSize);
        var mid = squaresPerEdge / 2;
        var k = 0;
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            var sxStart = (quadrant & 1) == 0 ? 0 : mid;
            var syStart = (quadrant & 2) == 0 ? 0 : mid;
            for (var sy = syStart; sy < syStart + mid; sy++)
            {
                for (var sx = sxStart; sx < sxStart + mid; sx++)
                {
                    k = FillSquare(indices, k, sy * squaresPerEdge + sx, sx, sy, topology);
                }
            }
        }
    }

    private static int FillSquare(Span<ushort> indices, int k, int square, int sx, int sy,
        TerrainTriangleTopology topology)
    {
        const int edge = MorrowindLandTexturing.SquareVertexEdge;
        var first = square * MorrowindLandTexturing.VerticesPerSquare;
        for (var r = 0; r < MorrowindLandTexturing.SquareQuads; r++)
        {
            for (var c = 0; c < MorrowindLandTexturing.SquareQuads; c++)
            {
                // The shared grid's corner naming and CCW winding (TerrainMeshBuilder.FillIndices).
                var v00 = (ushort)(first + r * edge + c);
                var v10 = (ushort)(v00 + 1);
                var v01 = (ushort)(v00 + edge);
                var v11 = (ushort)(v01 + 1);
                if (TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology,
                        sx * MorrowindLandTexturing.SquareQuads + c, sy * MorrowindLandTexturing.SquareQuads + r))
                {
                    indices[k++] = v00;
                    indices[k++] = v10;
                    indices[k++] = v11;
                    indices[k++] = v00;
                    indices[k++] = v11;
                    indices[k++] = v01;
                }
                else
                {
                    indices[k++] = v00;
                    indices[k++] = v10;
                    indices[k++] = v01;
                    indices[k++] = v01;
                    indices[k++] = v10;
                    indices[k++] = v11;
                }
            }
        }

        return k;
    }
}
