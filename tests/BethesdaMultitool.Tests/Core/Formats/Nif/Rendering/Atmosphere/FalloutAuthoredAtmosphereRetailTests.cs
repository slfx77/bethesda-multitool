using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutAuthoredAtmosphereRetailTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 339, 73, 120)]
    [InlineData(BethesdaGame.FalloutNewVegas, 389, 49, 72)]
    public void FixedDomeDecodesWithItsWeightsAndCoverage(
        BethesdaGame game, int vertices, int pureRed, int translucent)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var title = game == BethesdaGame.Fallout3 ? "Fallout 3 goty" : "Fallout New Vegas";
        var dataDirectory = RealAssetPaths.SteamGameDirectory(title, "Data");
        Assert.SkipUnless(dataDirectory is not null, RealAssetPaths.SkipMessage(title));
        var path = Path.Combine(dataDirectory, "Fallout - Meshes.bsa");
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(path));

        using var archive = ArchiveReader.Open(path);
        var bytes = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\Atmosphere.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            bytes, nif, skipSkinning: true, treatRootsAsIdentity: true));
        var dome = Assert.Single(model.Submeshes, static mesh => mesh.SkyType == SkyObjectType.Sky);
        Assert.Equal(vertices * 3, dome.Positions.Length);
        Assert.NotEmpty(dome.Triangles);
        var colors = Assert.IsType<byte[]>(dome.VertexColors);
        Assert.Equal(vertices * 4, colors.Length);
        var rgba = colors.Chunk(4).ToArray();
        Assert.Equal(pureRed, rgba.Count(static c => c[0] == 255 && c[1] == 0 && c[2] == 0));
        Assert.Equal(translucent, rgba.Count(static c => c[3] is > 0 and < 255));
        Assert.Single(rgba, static c => c[3] == 0);
    }
}
