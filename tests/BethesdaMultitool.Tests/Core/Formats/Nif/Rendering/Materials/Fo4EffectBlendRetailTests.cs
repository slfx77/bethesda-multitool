using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fo4EffectBlendRetailTests
{
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData(@"meshes\architecture\buildings\hightech\props\hitextskylightastraight01.nif", false)]
    [InlineData(@"meshes\architecture\buildings\hightech\lobby\hitextlobbyapanelwindowcornerb01.nif", true)]
    public void SameGlassMaterial_PreservesTheAuthoredBlendDistinction(string path, bool blends)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dir = Environment.GetEnvironmentVariable("FALLOUT4_DATA_DIR") ??
            RealAssetPaths.SteamGameDirectory("Fallout 4", @"Data");
        Assert.SkipWhen(dir is null, "Fallout 4 data directory unavailable.");
        var meshes = Path.Combine(dir, "Fallout4 - Meshes.ba2");
        var materials = Path.Combine(dir, "Fallout4 - Materials.ba2");
        Assert.SkipUnless(File.Exists(meshes) && File.Exists(materials), "Fallout 4 meshes and materials required.");
        using var archive = ArchiveReader.Open(meshes);
        using var resolver = new NifTextureResolver(materials);
        var bytes = Assert.IsType<byte[]>(archive.ReadFile(path));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var result = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, nif, resolver,
            skipSkinning: true, treatRootsAsIdentity: true));
        var shape = Assert.Single(result.Submeshes, item => item.SourceBlockIndex == 6);
        Assert.Equal(@"materials\architecture\buildings\hightech\hittechglassexterior01na.bgem",
            shape.ShaderMetadata?.MaterialPath, true);
        Assert.Equal(1f, shape.MaterialAlpha);
        Assert.Equal(blends, shape.HasAlphaBlend);
        Assert.Equal(blends, shape.HasAlphaTest);
    }
}
