using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

internal static class FalloutLandQuadrantMesh
{
    internal const int VertexEdge = LandTextureLayer.VtxtGridEdge;
    internal const int Intervals = VertexEdge - 1;
    internal const int VerticesPerQuadrant = VertexEdge * VertexEdge;
    internal const int VertexCount = 4 * VerticesPerQuadrant;
    private const int GridSize = 2 * Intervals + 1;

    internal static bool Applies(int gridSize, TerrainTriangleTopology topology) =>
        topology == TerrainTriangleTopology.FalloutLandQuadrants && gridSize == GridSize;

    internal static (int I, int J) GridIndexOf(int index)
    {
        var quadrant = index / VerticesPerQuadrant;
        var local = index % VerticesPerQuadrant;
        return ((quadrant % 2) * Intervals + local % VertexEdge,
                (quadrant / 2) * Intervals + local / VertexEdge);
    }

    internal static void ExpandVertices(ReadOnlySpan<TerrainVertex> grid, Span<TerrainVertex> vertices)
    {
        for (var first = 0; first < VertexCount; first += VertexEdge)
        {
            var (i, j) = GridIndexOf(first);
            grid.Slice(j * GridSize + i, VertexEdge).CopyTo(vertices.Slice(first, VertexEdge));
        }
    }
}
