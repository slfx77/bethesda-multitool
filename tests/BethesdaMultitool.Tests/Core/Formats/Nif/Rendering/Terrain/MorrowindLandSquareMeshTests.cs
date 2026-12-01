using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Morrowind's terrain drawn as Morrowind.exe draws it: one 5 x 5 mesh per 512-unit texture square with its own
///     vertices (0x412bf0), each quad split south-west to north-east when column + row is even (0x4ca3c0), and the
///     texture set that weighs each square vertex by its square's decal alpha.
/// </summary>
public sealed class MorrowindLandSquareMeshTests
{
    private const int GridSize = 65;

    [Fact]
    public void Counts_RepeatEverySquareEdgeVertex()
    {
        // Near miss: the shared 65 x 65 grid (4,225 vertices), which gives two squares one vertex and so one alpha.
        Assert.Equal(6400, TerrainMeshBuilder.VertexCountFor(GridSize, TerrainTriangleTopology.MorrowindTextureSquares));
        Assert.Equal(4225, TerrainMeshBuilder.VertexCountFor(GridSize, TerrainTriangleTopology.AlternatingCheckerboard));
        Assert.Equal(24576, TerrainMeshBuilder.IndexCountFor(GridSize));
        Assert.Equal(6400, new TerrainCellGrid(0f, 0f, 128f, GridSize, TextureSquares: true).VertexCount);
        Assert.Equal(4, new TerrainCellGrid(0f, 0f, 128f, GridSize, TextureSquares: true).SquareQuads);
        Assert.Equal(0, new TerrainCellGrid(0f, 0f, 128f, GridSize).SquareQuads);
        // An odd number of squares along an edge cannot split into the four quadrant ranges: such a grid keeps the
        // shared layout (13 = 3 squares).
        Assert.Equal(169, TerrainMeshBuilder.VertexCountFor(13, TerrainTriangleTopology.MorrowindTextureSquares));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(24, 4, 4)]
    [InlineData(25, 4, 0)]
    [InlineData(16 * 25, 0, 4)]
    [InlineData(17 * 25 + 7, 6, 5)]
    [InlineData(6399, 64, 64)]
    public void GridIndexOf_MapsSquareVerticesOntoTheGrid(int vertex, int i, int j)
    {
        Assert.Equal((i, j), MorrowindLandSquareMesh.GridIndexOf(vertex, GridSize));
    }

    [Fact]
    public void ExpandVertices_CopiesEachSquaresGridVertices()
    {
        var grid = new TerrainVertex[GridSize * GridSize];
        for (var index = 0; index < grid.Length; index++)
        {
            grid[index] = new TerrainVertex(index, Vector3.UnitZ, TerrainVertex.PackColor(1, 2, 3));
        }

        var vertices = new TerrainVertex[MorrowindLandSquareMesh.VertexCountFor(GridSize)];
        MorrowindLandSquareMesh.ExpandVertices(grid, GridSize, vertices);

        for (var vertex = 0; vertex < vertices.Length; vertex++)
        {
            var (i, j) = MorrowindLandSquareMesh.GridIndexOf(vertex, GridSize);
            Assert.Equal((float)(j * GridSize + i), vertices[vertex].Height);
        }
    }

    [Fact]
    public void PositionOf_PutsARepeatedVertexOnTheSamePoint()
    {
        // The shader and the CPU rebuild X and Y from the index the same way; the two copies of a square-edge vertex
        // must land on one exact point or the terrain cracks between squares.
        var grid = new TerrainCellGrid(-8192f, 16384f, 128f, GridSize, TextureSquares: true);
        var eastEdgeOfSquare0 = grid.PositionOf(4, 0f);
        var westEdgeOfSquare1 = grid.PositionOf(25, 0f);
        Assert.Equal(eastEdgeOfSquare0, westEdgeOfSquare1);
        Assert.Equal(new Vector3(-8192f + 512f, 16384f, 0f), eastEdgeOfSquare0);
        Assert.Equal(new Vector3(-8192f + 8192f, 16384f + 8192f, 7f), grid.PositionOf(6399, 7f));
    }

    [Fact]
    public void Indices_KeepEachTriangleInOneSquareAndEachQuadrantInItsRange()
    {
        var indices = TerrainMeshBuilder.BuildSharedIndexBufferData(GridSize, TerrainTriangleTopology.MorrowindTextureSquares);
        Assert.Equal(TerrainMeshBuilder.IndexCountFor(GridSize), indices.Length);
        var perQuadrant = indices.Length / 4;
        for (var k = 0; k < indices.Length; k += 3)
        {
            var square = indices[k] / MorrowindLandTexturing.VerticesPerSquare;
            Assert.Equal(square, indices[k + 1] / MorrowindLandTexturing.VerticesPerSquare);
            Assert.Equal(square, indices[k + 2] / MorrowindLandTexturing.VerticesPerSquare);

            // LandQuadrants.VisibleIndexRanges reads quadrant q as the q-th quarter: 0 SW, 1 SE, 2 NW, 3 NE.
            var quadrant = k / perQuadrant;
            Assert.Equal((quadrant & 1) == 1, square % 16 >= 8);
            Assert.Equal((quadrant & 2) == 2, square / 16 >= 8);
        }
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(0, 3, false)]
    [InlineData(2, 2, true)]
    public void Indices_SplitEachQuadByItsParity(int column, int row, bool southWestToNorthEast)
    {
        // Square 0 is the first square of the south-west quadrant, so its quads open the buffer, row by row.
        var indices = TerrainMeshBuilder.BuildSharedIndexBufferData(GridSize, TerrainTriangleTopology.MorrowindTextureSquares);
        var quad = indices.AsSpan((row * 4 + column) * 6, 6).ToArray();
        var v00 = row * 5 + column;
        var diagonal = southWestToNorthEast ? new[] { v00, v00 + 6 } : new[] { v00 + 1, v00 + 5 };
        foreach (var corner in diagonal)
        {
            Assert.Equal(2, quad.Count(index => index == corner));
        }
    }

    [Fact]
    public void TextureSet_WeighsEachSquareVertexByItsDecalAlpha()
    {
        const uint s = 0x0F000101u, x = 0x0F000202u;
        var own = new uint[MorrowindLandTexturing.SquareCount];
        Array.Fill(own, s);
        own[6 * 16 + 5] = x;
        // Neighbours of the same texture, so no edge fades to the default texture.
        var neighbour = new uint[MorrowindLandTexturing.SquareCount];
        Array.Fill(neighbour, s);
        var texturing = MorrowindLandTexturing.Build(own, neighbour, neighbour, neighbour, northLandExists: true,
            westLandExists: true);
        var set = CellTerrainTextureSet.FromMorrowindSquares(texturing);

        Assert.NotNull(set);
        Assert.True(set.InMeshVertexOrder);
        Assert.Equal(6400, set.CellVertexCount);
        Assert.Equal(new[] { s, x }, set.SlotFormIds.Take(set.ActiveSlotCount));

        // Square (5, 5) has only its north neighbour differing: v22 (row 4) is all partner, v21 half, v0 all base.
        var square = (5 * 16 + 5) * MorrowindLandTexturing.VerticesPerSquare;
        AssertWeights(set, square + 22, 0f, 1f);
        AssertWeights(set, square + 21, 128f / 255f, 127f / 255f);
        AssertWeights(set, square, 1f, 0f);
        // Square (5, 6), the X square, fades to S along its own north and west edges ("N = W = NW": v0 is all S) and
        // takes nothing from its south neighbour: v2 (row 0, column 2) is all X.
        var xSquare = (6 * 16 + 5) * MorrowindLandTexturing.VerticesPerSquare;
        AssertWeights(set, xSquare, 1f, 0f);
        AssertWeights(set, xSquare + 2, 0f, 1f);
    }

    [Fact]
    public void TextureSet_IsNullForACellThatIsDefaultThroughout()
    {
        Assert.Null(CellTerrainTextureSet.FromMorrowindSquares(
            MorrowindLandTexturing.Build(new uint[MorrowindLandTexturing.SquareCount], null, null, null,
                northLandExists: false, westLandExists: false)));
    }

    private static void AssertWeights(CellTerrainTextureSet set, int vertex, float slot0, float slot1)
    {
        var weights = set.VertexWeights[vertex * CellTerrainTextureSet.SlotVectors];
        Assert.Equal(slot0, weights.X, 5);
        Assert.Equal(slot1, weights.Y, 5);
    }
}
