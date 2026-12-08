using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionWaterMaterialRetailTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OblivionMasterDistinguishesMaterialNamesAndAuthoredBlack(bool console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = console ? RealAssetPaths.Consoles.OblivionX360Master() : RealAssetPaths.Masters.Oblivion();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        WaterAppearance Appearance(uint id) =>
            Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(loaded.Records.Water.Single(water => water.FormId == id)));

        var citadel = Appearance(0xCD4EA);
        Assert.True(citadel.IsLava);
        Assert.Equal(((byte)0, (byte)0, (byte)0), citadel.Shallow);
        Assert.Equal(citadel.Shallow, citadel.Deep);

        var test = Appearance(0x39D98);
        Assert.True(test.IsLava);
        Assert.Equal(((byte)79, (byte)12, (byte)2), test.Shallow);
        Assert.Equal(((byte)184, (byte)29, (byte)12), test.Deep);

        foreach (var id in new uint[] { 0x3AFD3, 0x3AFD4, 0x90DDC })
        {
            var water = Appearance(id);
            Assert.False(water.IsLava);
            Assert.Equal(((byte)0, (byte)128, (byte)128), water.Shallow);
            Assert.False(string.IsNullOrEmpty(water.SurfaceTexture));
        }
    }
}
