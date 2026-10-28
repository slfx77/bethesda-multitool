using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>The declared undefined-roof presentation on legacy export and preview, independent of source art.</summary>
public sealed class ArenaLevelUndefinedRoofTests
{
    private const string InfText = "@FLOORS\r\nFLOOR.IMG\r\n@WALLS\r\nWALL.IMG\r\n";

    /// <summary>The saved GLB keeps the roof black, opaque and unlit without a palette; ordinary walls stay lit.</summary>
    [Fact]
    public void GlbExport_DeclaresBlackUnlitRoofWithoutSourceArt()
    {
        using var install = new ArenaWorldTestData.Install();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        var textures = ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "TEST.INF"));
        var assembly = ArenaSceneAssembler.Assemble(
            ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, 0x0202)]), textures, ArenaMapKind.City, "ROOF");
        var provider = library.TextureProviderFor(textures);
        Assert.Null(provider(ArenaSceneAssembler.TextureArchive + 1, ArenaSceneAssembler.UndefinedRoofRecord));

        var bytes = XnGineMeshGlbExporter.WriteSceneToBytes("ROOF", assembly.Instances, provider,
            XnGineGlbFrame.ArenaYFlip);
        var model = ModelRoot.ParseGLB(bytes);
        var roof = Assert.Single(model.LogicalMaterials,
            static material => material.Name == ArenaLevelLibrary.UndefinedRoofPresentation);
        Assert.True(roof.Unlit);
        Assert.Equal(AlphaMode.OPAQUE, roof.Alpha);
        var channel = roof.FindChannel("BaseColor");
        Assert.True(channel.HasValue);
        var texture = channel.Value.Texture;
        Assert.NotNull(texture);
        var image = PngImageDecoder.Decode(texture.PrimaryImage.Content.Content.ToArray());
        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, image.Pixels.ToArray());
        var walls = model.LogicalMaterials.Where(static material =>
            material.Name != ArenaLevelLibrary.UndefinedRoofPresentation).ToArray();
        Assert.NotEmpty(walls);
        Assert.All(walls, static material => Assert.False(material.Unlit));
    }

    /// <summary>Both preview discovery branches retain the synthetic pixels and disable lighting only for roofs.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Preview_RetainsBlackRoofWithOrWithoutAnInstall(bool hasInstall)
    {
        using var install = new ArenaWorldTestData.Install();
        if (hasInstall)
        {
            install.Write(ArenaLevelLibrary.GlobalArchiveName,
                ArenaSceneTestData.GlobalBsa((ArenaLevelLibrary.DefaultCityInf, ArenaSceneTestData.EncipheredInf())));
        }

        var map = new ArenaSceneTestData.Map(1, 1);
        map.AddLevel(info: null).SetMap1Voxel(0, 0, 0x0202);
        var generated = new Dictionary<string, DecodedTexture>();
        var instances = ArenaLevelPreview.Assemble(ArchiveReader.Opener, map.Build(), "ROOF.MIF", install.Root,
            generated, out var provider);
        Assert.NotNull(provider);
        var roof = provider(ArenaSceneAssembler.TextureArchive, ArenaSceneAssembler.UndefinedRoofRecord);
        Assert.NotNull(roof);
        Assert.True(roof.Unlit);
        Assert.Equal(ArenaLevelLibrary.UndefinedRoofPresentation, roof.Path);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, generated[roof.Path].Pixels);
        Assert.Null(provider(ArenaSceneAssembler.TextureArchive + 1, ArenaSceneAssembler.UndefinedRoofRecord));

        var viewer = XnGineViewerSceneAdapter.ToViewerScene("ROOF", instances, provider, XnGineGlbFrame.ArenaYFlip);
        var roofPart = Assert.Single(viewer.MeshParts,
            static part => part.Submesh.DiffuseTexturePath == ArenaLevelLibrary.UndefinedRoofPresentation);
        Assert.True(roofPart.Submesh.IsEmissive);
        var walls = viewer.MeshParts.Where(part => !ReferenceEquals(part, roofPart)).ToArray();
        Assert.NotEmpty(walls);
        Assert.All(walls, static part => Assert.False(part.Submesh.IsEmissive));
    }
}
