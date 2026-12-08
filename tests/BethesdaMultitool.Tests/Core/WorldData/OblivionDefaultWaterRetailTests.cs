using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionDefaultWaterRetailTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TamrielSuppliesItsWaterToBrumaAndInteriorsUseTheStockNumericDefault(bool console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = console ? RealAssetPaths.Consoles.OblivionX360Master() : RealAssetPaths.Masters.Oblivion();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = loaded.Records;
        var waters = records.Water.ToDictionary(water => water.FormId);
        var bruma = records.Worldspaces.Single(world => world.FormId == 0x1C318);
        var catalog = WorldWaterCatalog.Create(records.Worldspaces, BethesdaGame.Oblivion);
        var exterior = WaterAppearanceSelectionResolver.Resolve(null, bruma, waters, BethesdaGame.Oblivion,
            worldWaterCatalog: catalog);
        Assert.Equal(0x3Cu, exterior.WorldWater!.SourceFormId);
        Assert.Equal(WaterAppearanceSelectionSource.WorldspaceNam2, exterior.Source);
        Assert.Same(waters[0x18], exterior.Water);

        var interior = WaterAppearanceSelectionResolver.Resolve(null, null, waters, BethesdaGame.Oblivion, isInterior: true);
        Assert.Equal(WaterAppearanceSelectionSource.EngineDefault, interior.Source);
        Assert.Same(waters[0x18], interior.Water);
        var water = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(interior.Water));
        Assert.Equal(((byte)2, (byte)21, (byte)30), water.Shallow);
        Assert.Equal(((byte)32, (byte)46, (byte)53), water.Deep);
        Assert.Equal((byte)100, waters[0x18].Opacity);
    }
}
