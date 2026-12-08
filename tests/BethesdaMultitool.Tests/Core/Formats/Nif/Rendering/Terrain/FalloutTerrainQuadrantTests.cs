using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

public sealed class FalloutTerrainQuadrantTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void FourIndependentCornersRepeatOnePhysicalGridVertex(BethesdaGame game)
    {
        var heights = new float[33, 33];
        var colors = new byte[33 * 33 * 3];
        var normals = new byte[colors.Length];
        heights[16, 16] = 128;
        colors[3 * (16 * 33 + 16)] = 42;
        normals[3 * (16 * 33 + 16)] = 127;
        var cell = new CellRecord
        {
            FormId = 1, GridX = 0, GridY = 0, HiddenLandQuadrants = 2,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights },
            LandVisualData = new LandVisualData { VertexColors = colors, VertexNormals = normals }
        };
        var topology = TerrainSurfaceTopology.ForGame(game);
        Assert.Equal(1156, TerrainMeshBuilder.VertexCountFor(33, topology));
        var vertices = new TerrainVertex[1156];
        Assert.True(TerrainMeshBuilder.TryBuildVertices(cell, vertices, null, topology, out var grid));
        Assert.Equal(16, grid.SquareQuads);
        var indices = TerrainMeshBuilder.BuildSharedIndexBufferData(33, topology);
        Assert.Equal(6144, indices.Length);
        // SW northeast corner, SE northwest corner, NW southeast corner, NE southwest corner.
        int[] center = [288, 561, 594, 867];
        for (var q = 0; q < 4; q++)
        {
            var i = center[q];
            var v = vertices[i];
            Assert.Equal(new Vector3(2048, 2048, 128), grid.PositionOf(i, v.Height));
            Assert.True(v.Normal.X > 0.99f);
            Assert.Equal(TerrainVertex.PackColor(42, 0, 0), v.Color);
            var range = indices.AsSpan(q * 1536, 1536).ToArray();
            Assert.Contains((ushort)i, range);
            Assert.All(range, index => Assert.InRange((int)index, q * 289, (q + 1) * 289 - 1));
        }
        var cache = new WorldRenderCache { Game = game };
        Assert.True(TerrainRaycaster.RaycastNearest(cell, new Vector3(2048, 2048, 256),
            -Vector3.UnitZ, out var t, cache));
        Assert.Equal(128f, t, 4);
        Assert.False(TerrainRaycaster.RaycastNearest(cell, new Vector3(2112, 1984, 256),
            -Vector3.UnitZ, out _, cache));
    }

    [Fact]
    public void TwentyEightBoundResourcesShareSevenLocalSlots()
    {
        var layers = new List<LandTextureLayer>();
        for (byte q = 0; q < 4; q++)
        {
            var firstId = (uint)(100 + 7 * q);
            layers.Add(new LandTextureLayer { Kind = LandTextureLayerKind.Base, Quadrant = q, TextureFormId = firstId });
            for (ushort slot = 0; slot < 6; slot++)
                layers.Add(new LandTextureLayer
                {
                    Kind = LandTextureLayerKind.Alpha, Quadrant = q, Layer = slot, TextureFormId = firstId + slot + 1u,
                    BlendEntries = [new(0, 0, 0, 0.25f)]
                });
        }
        var weights = new FalloutLandQuadrantWeights();
        weights.Build(layers);
        var set = CellTerrainTextureSet.FromFalloutQuadrants(weights);
        Assert.Equal(4, set.BindingCount);
        Assert.Equal(7, set.ActiveSlotCount);
        Assert.Equal(1156, set.CellVertexCount);
        Assert.True(set.InMeshVertexOrder);
        for (var q = 0; q < 4; q++)
        {
            var ids = set.TextureIds(q).ToArray();
            Assert.Equal(7, ids.Length);
            Assert.Equal((uint)(106 + 7 * q), ids[6]);
            var first = 289 * q * CellTerrainTextureSet.SlotVectors;
            Assert.Equal(0f, set.VertexWeights[first].X);
            Assert.Equal(1f / 6f, set.VertexWeights[first + 1].Z, 6);
        }
        weights.Build([]);
        set = CellTerrainTextureSet.FromFalloutQuadrants(weights);
        Assert.Equal(new uint[] { 0 }, set.TextureIds(3).ToArray());
        Assert.Equal(1f, set.VertexWeights[867 * CellTerrainTextureSet.SlotVectors].X);
    }
}
