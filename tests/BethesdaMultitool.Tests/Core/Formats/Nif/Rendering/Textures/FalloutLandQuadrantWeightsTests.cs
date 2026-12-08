using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

public sealed class FalloutLandQuadrantWeightsTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 33, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 33, true)]
    [InlineData(BethesdaGame.Oblivion, 33, false)]
    [InlineData(BethesdaGame.Skyrim, 33, false)]
    [InlineData(BethesdaGame.Unknown, 33, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 65, false)]
    public void OnlyTheReadGamesUseFourNativeQuadrants(BethesdaGame game, int edge, bool expected)
        => Assert.Equal(expected, FalloutLandQuadrantWeights.Applies(game, edge));

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void TrianglesAtTheCentralCrossKeepTheirOwnBaseAndTheirOwnCopyOfThePaint(BethesdaGame game)
    {
        var surface = Surface(game);
        var weights = new FalloutLandQuadrantWeights();
        // The four VTXT positions describe the same world vertex from the four native shapes.
        // SW q0 deliberately has a different ATXT strength from NW q2.
        weights.Build([
            Base(0, 10), Base(1, 20), Base(2, 30), Base(3, 40),
            Paint(0, 0, 11, 288, 0.75f), Paint(2, 5, 31, 16, 0.5f)
        ]);

        // All four samples are inside adjacent real triangles, with a non-zero contribution from their central vertex.
        // Each sample lies a quarter interval down a drawn diagonal from the central vertex.
        var sw = Sample(surface, weights, 15.75f, 15.75f);
        Assert.Equal(2, sw.Count);
        Assert.Equal(0.5625f, sw[11]);
        Assert.Equal(0.4375f, sw[10]);
        Assert.Equal(new LayerWeight(20, 1f), Assert.Single(SampleEntries(surface, weights, 16.25f, 15.75f)));
        var nw = Sample(surface, weights, 15.75f, 16.25f);
        Assert.Equal(2, nw.Count);
        Assert.Equal(0.375f, nw[31]);
        Assert.Equal(0.625f, nw[30]);
        Assert.Equal(new LayerWeight(40, 1f), Assert.Single(SampleEntries(surface, weights, 16.25f, 16.25f)));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, (byte)2, (byte)3, 30, 0x0002FAE4u, 0x00034156u)]
    [InlineData(BethesdaGame.FalloutNewVegas, (byte)0, (byte)1, 4, 0x00038A26u, 0x00038A28u)]
    public void TwoCopiesOfOneShippedBoundaryVertexHaveDifferentExclusiveBases(BethesdaGame game,
        byte westQuadrant, byte eastQuadrant, int row, uint westId, uint eastId)
    {
        // Both recovered vertices have zero positive VTXT in their respective quadrants. Other positions in the
        // original LAND carry paint. Giving only the shared vertex weight one avoids depending on their colours.
        var surface = Surface(game);
        var weights = new FalloutLandQuadrantWeights();
        weights.Build([Base(westQuadrant, westId), Base(eastQuadrant, eastId)]);
        var shared = 33 * row + 16;
        Assert.Equal(new LayerWeight(westId, 1f), ReadBoundary(15.75f));
        Assert.Equal(new LayerWeight(eastId, 1f), ReadBoundary(16.25f));

        LayerWeight ReadBoundary(float x)
        {
            Assert.True(surface.TryLocate(x * 128f, row * 128f, out var i0, out var i1, out var i2,
                out _, out _, out _));
            var combined = new LayerWeight[7];
            var count = weights.Accumulate(i0, i1, i2, i0 == shared ? 1f : 0f, i1 == shared ? 1f : 0f,
                i2 == shared ? 1f : 0f, combined);
            Assert.Equal(1, count);
            return combined[0];
        }
    }

    [Fact]
    public void AnEdgeReadsItsSouthernRowAndPhysicalSlotAndNormalizesBeforeInterpolation()
    {
        var surface = Surface(BethesdaGame.FalloutNewVegas);
        var weights = new FalloutLandQuadrantWeights();
        // WastelandNV LAND 000DF5EC has these two bases across its q0/q1 edge at row 4.
        // Add two artificial q1 paints to distinguish the raw address, slot limits, overwrite, and normalization order.
        weights.Build([
            Base(0, 0x38A26), Base(1, 0x38A28), Paint(1, 5, 101, 68, 0.25f) with
            {
                BlendEntries = [new(68, 0, 0, 0.25f), new(68, 0, 0, 1.5f), new(289, 0, 0, 1f)]
            },
            Paint(1, 1, 102, 68, 0.5f), Paint(1, 6, 103, 68, 2f), Paint(4, 2, 104, 68, 2f)
        ]);

        Assert.Equal(new LayerWeight(0x38A26, 1f), Assert.Single(SampleEntries(surface, weights, 15.75f, 4f)));
        var east = Sample(surface, weights, 16.25f, 4f);
        Assert.Equal(3, east.Count);
        Assert.Equal(0.25f, east[0x38A28]);
        Assert.Equal(0.5625f, east[101]);
        Assert.Equal(0.1875f, east[102]);
        Assert.Equal(new LayerWeight(0x38A28, 1f), Assert.Single(SampleEntries(surface, weights, 16.25f, 12f)));
        // A bare quadrant takes the engine default, even on the outer north/east border.
        Assert.Equal(new LayerWeight(0, 1f), Assert.Single(SampleEntries(surface, weights, 32f, 32f)));

        weights.Build([Base(1, 201)]);
        Assert.Equal(new LayerWeight(201, 1f), Assert.Single(SampleEntries(surface, weights, 16.25f, 4f)));
        Assert.Equal(new LayerWeight(0, 1f), Assert.Single(SampleEntries(surface, weights, 15.75f, 4f)));
    }

    [Fact]
    public void BothMapViewsUseOnlyTheOwningCellsQuadrantTableForTheseGames()
    {
        var app = SourceContract.ReadAppSource("WorldMapTextureBlitter.cs");
        var dispatch = SourceContract.Extract(app, "if (FalloutLandQuadrantWeights.Applies(game, surface.Edge))",
            "var rgba = new byte[");
        SourceContract.AssertOrder(dispatch, "if (layers is { Count: > 0 })", "quadrants.Build(layers);",
            "else", "table = SharedWeightTable(");
        Assert.DoesNotContain("NeighborLayers(", dispatch, StringComparison.Ordinal);
        SourceContract.AssertOrder(app, "new BlendedAlbedo(table, quadrants, surface, palette)",
            "if (!_surface.TryLocate(", "_quadrants.Accumulate(i0, i1, i2, b0, b1, b2, _combined)");
    }

    private static LandTextureLayer Base(byte quadrant, uint id)
        => new() { Kind = LandTextureLayerKind.Base, Quadrant = quadrant, TextureFormId = id };

    private static LandTextureLayer Paint(byte quadrant, ushort layer, uint id, ushort position, float weight)
        => new()
        {
            Kind = LandTextureLayerKind.Alpha, Quadrant = quadrant, Layer = layer, TextureFormId = id,
            BlendEntries = [new(position, 0, 0, weight)]
        };

    private static DrawnTerrainSurface Surface(BethesdaGame game)
    {
        var cell = new CellRecord
        {
            FormId = 1, GridX = 0, GridY = 0, CellWorldSize = 4096f,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = new float[33, 33] }
        };
        return Assert.IsType<DrawnTerrainSurface>(DrawnTerrainSurface.Create(
            cell, DecodedTerrainCell.Decode(cell), game, 4096f));
    }

    private static Dictionary<uint, float> Sample(DrawnTerrainSurface surface, FalloutLandQuadrantWeights weights,
        float x, float y)
        => SampleEntries(surface, weights, x, y).ToDictionary(static entry => entry.FormId, static entry => entry.Weight);

    private static LayerWeight[] SampleEntries(DrawnTerrainSurface surface, FalloutLandQuadrantWeights weights,
        float x, float y)
    {
        Assert.True(surface.TryLocate(x * 128f, y * 128f, out var i0, out var i1, out var i2,
            out var b0, out var b1, out var b2));
        var combined = new LayerWeight[7];
        var count = weights.Accumulate(i0, i1, i2, b0, b1, b2, combined);
        return combined[..count];
    }
}
