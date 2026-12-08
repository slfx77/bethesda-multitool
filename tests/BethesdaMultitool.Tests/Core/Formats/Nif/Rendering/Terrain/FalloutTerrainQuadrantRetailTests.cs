using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutTerrainQuadrantRetailTests
{
    [Theory]
    [InlineData("Fallout 3 goty", "Fallout3.esm", BethesdaGame.Fallout3, 0x3Cu, 0x1896u, 2, 14, 0x2FAE4u, 0x34156u)]
    [InlineData("Fallout New Vegas", "FalloutNV.esm", BethesdaGame.FalloutNewVegas, 0xDA726u, 0xDEA73u, 0, 4, 0x38A26u, 0x38A28u)]
    public async Task AdjacentMaterialStreamsKeepTheirExclusiveBaseAtOnePosition(string product, string master,
        BethesdaGame game, uint worldId, uint cellId, int westQ, int localRow, uint westTexture, uint eastTexture)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.SteamGameFile(product, Path.Combine("Data", master));
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage(product + " " + master));
        var parsed = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var world = Assert.Single(parsed.Records.Worldspaces, w => w.FormId == worldId);
        var cell = Assert.Single(world.Cells, c => c.FormId == cellId);
        var cpu = TerrainCellCpuBuilder.BuildCellCpu((cell.GridX!.Value, cell.GridY!.Value), cell, null, null,
            33, TerrainSurfaceTopology.ForGame(game), 0);
        Assert.False(cpu.Unusable);
        Assert.Equal(westTexture, cpu.TextureSet!.TextureIds(westQ)[0]);
        Assert.Equal(eastTexture, cpu.TextureSet.TextureIds(westQ + 1)[0]);
        var west = westQ * 289 + localRow * 17 + 16;
        var east = (westQ + 1) * 289 + localRow * 17;
        Assert.Equal(cpu.Grid.PositionOf(west, cpu.Vertices![west].Height),
            cpu.Grid.PositionOf(east, cpu.Vertices[east].Height));
        var stride = cpu.BlendQuadCount * 4;
        foreach (var index in new[] { west, east })
        {
            Assert.Equal(ushort.MaxValue, cpu.BlendWeights![index * stride]);
            for (var slot = 1; slot < stride; slot++)
                Assert.Equal((ushort)0, cpu.BlendWeights[index * stride + slot]);
        }
    }
}
