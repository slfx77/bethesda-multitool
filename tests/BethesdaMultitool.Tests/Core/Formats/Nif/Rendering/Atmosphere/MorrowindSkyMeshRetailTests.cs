using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindSkyMeshRetailTests
{
    [Fact]
    public void AtmosphereNifRetainsTheOriginalTransformedVertexAndTriangleOrder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SteamGameFile("Morrowind", @"Data Files\Morrowind.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Morrowind.bsa"));
        using var archive = ArchiveReader.Open(path);
        var data = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky_atmosphere.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(data, nif));
        var shape = Assert.Single(model.Submeshes);
        Assert.Equal("Sky Atmosphere", shape.ShapeName);
        Assert.Equal(96, shape.Positions.Length);
        Assert.Equal(138, shape.Triangles.Length);
        Assert.InRange(shape.Positions[2], 799f, 801f);
        Assert.InRange(shape.Positions[5], 99f, 101f);
        Assert.Equal(14, shape.Triangles.Chunk(3).Count(tri => tri.All(i => i % 2 == 0)));
    }
}
