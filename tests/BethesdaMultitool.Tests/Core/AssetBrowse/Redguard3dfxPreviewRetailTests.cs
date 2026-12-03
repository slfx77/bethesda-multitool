using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Redguard3dfxPreviewRetailTests
{
    // These bounds and fan counts come from the retail face lists and the first pose's signed points.
    // Loose examples use the startup palette. ROB examples use the WORLD.INI palette's 6-bit upload.
    [Theory]
    [InlineData(true, null, "XBUCKETF.3D", 40, -3398, 3398, "D71008", 16, 16, 115, 122, 147)]
    [InlineData(true, null, "AVIKA001.3DC", 400, -15063, 14814, "E47021", 38, 23, 147, 110, 72)]
    [InlineData(false, null, "CRAK0000.3D", 47, -2048, 90624, "B64001", 256, 256, 35, 31, 6)]
    [InlineData(false, null, "NCROCK00.3D", 30, 34816, 68608, "C64013", 128, 128, 66, 54, 37)]
    // All 12 beam faces select REDGUARD.COL entry 0x55 through the same indexed flat word.
    [InlineData(false, null, "BEAMA001.3DC", 12, 0, 524288, "flat/FFF05500", 1, 1, 189, 187, 2)]
    // C65017 starts at index 159. ISLAND.COL stores (12,5,5), which RGFX uploads as (12,4,4).
    [InlineData(true, "ISLAND.ROB", "XEAR.3D", 12, -2221, 2221, "C65017", 32, 64, 12, 4, 4)]
    // C06005 starts at index 11, magenta in REDGUARD.COL. CATACOMB.COL stores (116,101,81).
    [InlineData(false, "CATACOMB.ROB", "CTBLOCK1.3D", 6, -65536, 65536, "C06005", 128, 128, 116, 100, 80)]
    public void ExploreReadsTheAuthoredGeometryAndMaterial(bool demo, string? archive, string name,
        int triangles, int minX, int maxX, string material, int width, int height, int red, int green, int blue)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = demo
            ? RealAssetPaths.SampleDirectory(@"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\3DFX_Art\fxart")
            : RealAssetPaths.Classics.RedguardDisc1FxArt();
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(demo ? "Redguard demo fxart" : "Redguard Disc 1 fxart"));

        var token = TestContext.Current.CancellationToken;
        using var session = archive is null
            ? AssetBrowseSession.OpenFolder(folder)
            : AssetBrowseSession.OpenArchive(Path.Combine(folder, archive), cancellationToken: token);
        var node = Assert.Single(session.Root.Children,
            child => child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.True(ClassicMeshPreviewSource.CanPreview(session, node));
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, token);
        Assert.NotNull(scene);
        Assert.Equal(triangles * 3, scene.MeshParts.Sum(part => part.Submesh.Triangles.Length));

        var x = scene.MeshParts.SelectMany(part => part.Submesh.Positions.Where((_, index) => index % 3 == 0)).ToArray();
        Assert.Equal(minX / 256f, x.Min());
        Assert.Equal(maxX / 256f, x.Max());

        // C64013 is at ordinal 12 in TEXBSI.264. C65017 is at ordinal 16 in TEXBSI.265.
        var path = $"redguard/fxart/{material}";
        Assert.Contains(scene.MeshParts, part => string.Equals(part.Submesh.DiffuseTexturePath, path, StringComparison.OrdinalIgnoreCase));
        Assert.True(scene.TryGetGeneratedTexture(path, out var texture));
        Assert.NotNull(texture);
        Assert.Equal((width, height), (texture.Width, texture.Height));
        Assert.Equal(((byte)red, (byte)green, (byte)blue), (texture.Pixels[0], texture.Pixels[1], texture.Pixels[2]));
    }
}
