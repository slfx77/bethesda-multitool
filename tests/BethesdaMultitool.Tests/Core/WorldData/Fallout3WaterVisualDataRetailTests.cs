using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Fallout 3's companion of the New Vegas water census (<see cref="FnvGameDetectionCensusTests" />):
///     every Fallout3.esm water carries visual data and draws. Measured on the retail bytes: 53 waters, 41 with
///     the 196-byte DNAM, 11 with the legacy 186-byte DATA and LamplightWater with the 184-byte DNAM.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout3WaterVisualDataRetailTests
{
    [Fact]
    public async Task EveryWaterDecodesItsStoredFormAndDrawsAsTheEngineLoadsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        var loaded = await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken);
        var waters = loaded.Records.Water;
        var withVisual = waters.Count(static water => water.VisualProperties is not null);
        var appearances = waters.Count(static water => WaterAppearance.FromWaterRecord(water) is not null);
        var legacyData = waters.Count(static water =>
            ClassicWaterLoadRule.FormOf(water.VisualProperties) == ClassicWaterLoadRule.LegacyData186);
        var shortDnam = waters.Count(static water =>
            ClassicWaterLoadRule.FormOf(water.VisualProperties) == ClassicWaterLoadRule.Dnam184);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"game {loaded.Records.Game}; waters {waters.Count}; with visual data {withVisual}; "
            + $"appearances {appearances}; legacy DATA {legacyData}; 184-byte DNAM {shortDnam}");

        // The near miss is the reader before the older forms: 41 with visual data, 41 appearances.
        Assert.Equal(53, waters.Count);
        Assert.Equal(53, withVisual);
        Assert.Equal(53, appearances);
        Assert.Equal(11, legacyData);
        Assert.Equal(1, shortDnam);

        // MegatonWaterPlantWater 00033D19 (legacy DATA): the stored colors, which equal its Xbox 360 DNAM
        // twin's, and the layers FNV's TESWaterForm::Load leaves (UV scales 100, amplitude scales 1.0, 0.5,
        // 0.25; Fallout 3: Inferred from FNV's Load, and what its Xbox 360 twin stores, Measured).
        var megaton = Assert.Single(waters, static water => water.FormId == 0x00033D19);
        var megatonVisual = megaton.VisualProperties;
        Assert.NotNull(megatonVisual);
        Assert.Equal(0x0010131Bu, megatonVisual["ShallowColor"]);
        Assert.Equal(0x00070A0Au, megatonVisual["DeepColor"]);
        Assert.Equal(0x00212E25u, megatonVisual["ReflectionColor"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", megatonVisual.Keys);
        var megatonSurface = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(megaton)).Surface;
        Assert.Equal(100f, megatonSurface.Layer1.UvScale);
        Assert.Equal(1f, megatonSurface.Layer1.AmpScale);
        Assert.Equal(0.5f, megatonSurface.Layer2.AmpScale);
        Assert.Equal(0.25f, megatonSurface.Layer3.AmpScale);

        // LamplightWater 0002E318 (184-byte DNAM): its stored UV scales and the zero amplitudes its twins store.
        var lamplight = Assert.Single(waters, static water => water.FormId == 0x0002E318);
        Assert.Equal(ClassicWaterLoadRule.Dnam184, ClassicWaterLoadRule.FormOf(lamplight.VisualProperties));
        var lamplightAppearance = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(lamplight));
        Assert.Equal((R: (byte)0x0A, G: (byte)0x1A, B: (byte)0x00), lamplightAppearance.Shallow);
        Assert.Equal(100f, lamplightAppearance.Surface.Layer1.UvScale);
        Assert.Equal(0f, lamplightAppearance.Surface.Layer1.AmpScale);
        Assert.Equal(0f, lamplightAppearance.Surface.Layer2.AmpScale);
        Assert.Equal(0f, lamplightAppearance.Surface.Layer3.AmpScale);
    }
}
