using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimSeEffectBlendRetailTests
{
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData(@"meshes\traps\oillamptrap\oillampprojectile.nif", 1, "LampBase01", 1f, false)]
    [InlineData(@"meshes\traps\largetrap180\largetrap01dwe180.nif", 21, "EditorMarker", 0.7000003f, true)]
    public void StaticEffectWithNoAlphaProperty_UsesTheMaterialOpacity(
        string path, int block, string sourceName, float alpha, bool blend)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Skyrim Special Edition", @"Data\Skyrim - Meshes1.bsa");
        Assert.SkipWhen(!File.Exists(archivePath), "Skyrim Special Edition meshes archive unavailable.");
        using var archive = ArchiveReader.Open(archivePath!);
        var bytes = Assert.IsType<byte[]>(archive.ReadFile(path));
        SkyrimEffectBlendRetailFixture.AssertEffect(bytes, 100, block, sourceName, alpha, blend);
    }
}
