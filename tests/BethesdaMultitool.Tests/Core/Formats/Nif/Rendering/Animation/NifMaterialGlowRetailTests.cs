using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Playing emission on New Vegas models. The expected values come from a separate Python reader and Hermite sampler
///     over the same archive (2026-12-15), not from this code.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifMaterialGlowRetailTests
{
    private const string MeshesBsaRelative =
        @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa";

    public NifMaterialGlowRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    [Fact]
    public void TheTopsSlotMachineLightsPlayWithItsIdle()
    {
        var (data, nif) = Read(@"meshes\clutter\casino\slot_machine01tops.nif");
        var glow = NifMaterialGlowCollector.Collect(data, nif);
        Assert.Equal([68, 88, 105], glow.Keys.Order());

        AssertGlow(glow[88], 0, 0.0689f, 0.0689f, 0.0689f, 3f);
        AssertGlow(glow[88], 5.5, 0.5437f, 0.4971f, 0.2365f, 3f);
        AssertGlow(glow[105], 1, 0.1724f, 0.1474f, 0.067f, 3f);
        AssertGlow(glow[105], 5.5, 0.248f, 0.2155f, 0.093f, 3f);
        AssertGlow(glow[105], 22.6333, 0.1724f, 0.1474f, 0.067f, 3f); // one second into the second round
        AssertGlow(glow[68], 21, 0.0804f, 0.0804f, 0.0804f, 2f);

        // Reading the curves without binding them to the shapes would leave the lights as they were.
        var model = NifGeometryExtractor.Extract(data, nif, treatRootsAsIdentity: true, collectBillboards: true);
        Assert.NotNull(model);
        Assert.Equal(3, model.Submeshes.Select(static submesh => submesh.MaterialGlow)
            .Where(static value => value is not null).Distinct().Count());
    }

    [Fact]
    public void TheMainframeLightsPlayThoughTheirControllersAreStoredInactive()
    {
        var (data, nif) = Read(@"meshes\clutter\consoles\mainframe01.nif");
        var glow = NifMaterialGlowCollector.Collect(data, nif);
        Assert.Equal([42, 47, 52, 60], glow.Keys.Order());
        AssertGlow(glow[42], 1.3, 0.1532f, 0.1532f, 0.1532f, 1.5f);
        AssertGlow(glow[52], 2.7, 0.1733f, 0.1733f, 0.1733f, 1.5f);
    }

    [Fact]
    public void TheAcesSignBlinksOnceAndHoldsItsLastKey()
    {
        var (data, nif) = Read(@"meshes\architecture\strip\nv_acessign.nif");
        var glow = NifMaterialGlowCollector.Collect(data, nif);
        Assert.Equal([6, 14, 22, 30], glow.Keys.Order());
        Assert.Equal(2f, glow[6].Sample(0.4, true).Multiplier, 3);
        Assert.Equal(1f, glow[6].Sample(9.1, true).Multiplier, 3);
        Assert.Equal(1f, glow[30].Sample(2.7, true).Multiplier, 3);
        Assert.Equal(0f, glow[30].Sample(9.1, true).Multiplier, 3);
    }

    private static void AssertGlow(
        NifMaterialGlowAnimation animation, double time, float red, float green, float blue, float multiplier)
    {
        var glow = animation.Sample(time, true);
        // The expected values were written down with four decimals; one step of the last one is the limit.
        Assert.Equal(red, glow.Color.X, 0.0001f);
        Assert.Equal(green, glow.Color.Y, 0.0001f);
        Assert.Equal(blue, glow.Color.Z, 0.0001f);
        Assert.Equal(multiplier, glow.Multiplier, 0.0001f);
    }

    private static (byte[] Data, NifInfo Nif) Read(string path)
    {
        var archive = SampleFileFixture.FindSamplePath(MeshesBsaRelative);
        Assert.SkipWhen(archive is null, "FNV PC final meshes BSA not available");
        using var meshes = MeshArchiveSet.Open(archive, null, false);
        Assert.True(meshes.TryExtractFile(path, out var data, out _));
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }
}
