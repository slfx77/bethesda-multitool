using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

public sealed class RedguardFxWorldTests
{
    [Fact]
    public async Task HardwareWorldDrawsStaticInSourceUnitsAndUsesEachRegisteredWorldPalette()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry));
        install.Write("maps/TEST.RGM", RedguardSceneTestData.Rgm(("MPSO", RedguardSceneTestData.Static())));
        var triangle = Redguard3dfxMeshReaderTests.Mesh("v5.0", material: 0xfff05500);
        install.Write("fxart/test.rob", RedguardSceneTestData.Rob(
            ("WALL", 0, triangle), ("UNUSED", 0, new byte[1])));
        var day = new byte[768];
        day[85 * 3] = 23;
        var night = new byte[768];
        night[85 * 3 + 1] = 42;
        install.Write("fxart/TEST.COL", day);
        install.Write("fxart/NIGHT.COL", night);
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        (string Id, Vector4 Rgb)[] cases =
        [
            ("redguard/map/TEST", new Vector4(XnGineModelTextures.SrgbToLinear(92), 0, 0, 1)),
            ("redguard/world/7", new Vector4(0, XnGineModelTextures.SrgbToLinear(168), 0, 1))
        ];
        foreach (var (id, rgb) in cases)
        {
            Assert.True(catalog.TryGetEntry(id, out var entry));
            Assert.True(entry.Capabilities.HasFlag(WorldCapabilities.Scene3D));
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            var instance = Assert.Single(scene.Document.Instances);
            Assert.Equal(RedguardWorldLegend.Element(RedguardWorldLegend.Static, 0), instance.Id);
            Assert.Equal(new Vector3(2560, -5120, -7680), instance.Transform.Translation);
            var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
            Assert.NotNull(model);
            var primitive = Assert.Single(Assert.Single(model.Meshes).Primitives);
            Assert.Equal(3, primitive.Indices.Count);
            Assert.Contains(primitive.Vertices, vertex => vertex.Position == new Vector3(256, -256, 0));
            Assert.Equal(rgb, model.Materials[primitive.MaterialIndex!.Value].BaseColor);
        }
    }

    [Fact]
    public async Task ActorResolvesItsEmptyRobMemberToTheLooseCompiledRestFrame()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry));
        AnimatedObject actor = new("AVIK", [(@"3dart\actor.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]);
        var placement = new RedguardSceneTestData.ObjectRow(1, "AVIK", "", false, (1024, 0, 512), (0, 0, 0));
        install.Write("maps/TEST.RGM", Rgm([actor], ("MPOB", RedguardSceneTestData.Objects(placement))));
        install.Write("fxart/TEST.ROB", RedguardSceneTestData.Rob(("ACTOR", 512, Array.Empty<byte>())));
        install.Write("fxart/ACTOR.3DC",
            Redguard3dfxMeshReaderTests.Mesh("v5.0", frameCount: 2, flags: 1, compiled: true));
        install.Write("3dart/ACTOR.3DC", Redguard3dfxMeshReaderTests.Mesh("v5.0"));
        install.Write("fxart/TEST.COL", XnGineTestTextureBuilder.Rgb768(static _ => (13, 17, 21)));
        install.Write("fxart/TEXBSI.161", RedguardTexBsiFileTests.Build(
            RedguardTexBsiFileTests.Still("B61001", 4, 2, 15),
            RedguardTexBsiFileTests.Still("B61000", 1, 1, 0)));

        var model = await LoadOnlyPart(install, "redguard/map/TEST");
        var primitive = Assert.Single(Assert.Single(model.Meshes).Primitives);
        Assert.Equal(3, primitive.Indices.Count);
        // Frame zero starts at the origin. Compiled frame one applies (-1,+2,0) signed-byte deltas
        // with the native sign convention before the world's Y/Z axis change and 256 scale.
        Assert.Equal(new Vector3(256, 512, 0), primitive.Vertices[0].Position);
        Assert.Equal(new Vector3(-0.6f, 0, -0.8f), primitive.Vertices[0].Normal);
        Assert.Equal(new Vector2(0.25f, 1), primitive.Vertices[0].TexCoord);
        var material = model.Materials[Assert.IsType<int>(primitive.MaterialIndex)];
        Assert.Equal("B61001", material.Name);
        var image = model.Images[Assert.IsType<SceneTextureBinding>(material.Texture).ImageIndex];
        Assert.Equal("B61001", image.Name);
        var pixels = PngImageDecoder.Decode(image.LegacyContent);
        Assert.Equal((4, 2), (pixels.Width, pixels.Height));
        Assert.Equal(new byte[] { 52, 68, 84, 255 }, pixels.Pixels[..4]);
    }

    [Fact]
    public async Task TerrainSelectsTexBsiImagesByNameAndUploadsTheWorldPalette()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry));
        install.Write("maps/TEST.RGM", RedguardSceneTestData.Rgm());
        var wld = RedguardWorldTestData.Wld(static (_, _) => 0,
            static (x, z) => (x, z) switch { (3, 5) => 0xc5, (4, 5) => 6, _ => 0 });
        // RGFX uses its fixed set 302. The software route would follow each tile header to 301.
        for (var tileIndex = 0; tileIndex < 4; tileIndex++)
        {
            var offset = BinaryPrimitives.ReadInt32LittleEndian(wld.AsSpan(144 + 4 * tileIndex));
            BinaryPrimitives.WriteUInt16LittleEndian(wld.AsSpan(offset + 6), 301);
        }

        install.Write("maps/TEST.WLD", wld);
        install.Write("fxart/TEST.ROB", RedguardSceneTestData.Rob(("UNUSED", 0, new byte[1])));
        var rgb = XnGineTestTextureBuilder.Rgb768(static i => i == 15 ? ((byte)107, (byte)165, (byte)247) : ((byte)191, (byte)73, (byte)219));
        install.Write("fxart/TEST.COL", XnGineTestTextureBuilder.ColFile(rgb));
        // Record 5 is physically first. An ordinal lookup selects the wrong image or loses the material.
        install.Write("fxart/TEXBSI.302", RedguardTexBsiFileTests.Build(
            RedguardTexBsiFileTests.Still("D02005", 2, 1, 15),
            RedguardTexBsiFileTests.Still("D02000", 1, 1, 0)));

        var terrain = await LoadOnlyPart(install, "redguard/map/TEST");
        var primitives = terrain.Meshes.SelectMany(static mesh => mesh.Primitives).ToArray();
        var tile = Assert.Single(primitives, p => terrain.Materials[Assert.IsType<int>(p.MaterialIndex)].Name == "D02005");
        Assert.Equal(6, tile.Indices.Count);
        var material = terrain.Materials[Assert.IsType<int>(tile.MaterialIndex)];
        var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
        var image = terrain.Images[binding.ImageIndex];
        Assert.Equal("D02005", image.Name);
        var pixels = PngImageDecoder.Decode(image.LegacyContent);
        Assert.Equal((2, 1), (pixels.Width, pixels.Height));
        Assert.Equal(new byte[] { 104, 164, 244, 255, 104, 164, 244, 255 }, pixels.Pixels);

        var zero = Assert.Single(terrain.Materials, static m => m.Name == "D02000");
        var zeroImage = terrain.Images[Assert.IsType<SceneTextureBinding>(zero.Texture).ImageIndex];
        Assert.Equal("D02000", zeroImage.Name);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, PngImageDecoder.Decode(zeroImage.LegacyContent).Pixels);
        Assert.Null(Assert.Single(terrain.Materials, static m => m.Name == "D02006").Texture);
        Assert.Contains(terrain.Diagnostics, static d => d.Code == RedguardSceneDiagnostics.FxMaterialMissing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnregisteredMapUsesTheFxStartupBankWhenPresent(bool hasStartup)
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry));
        install.Write("maps/LOOSE.RGM", RedguardSceneTestData.Rgm(("MPSO", RedguardSceneTestData.Static())));
        var triangle = Redguard3dfxMeshReaderTests.Mesh("v5.0", material: 0xfff05500);
        install.Write("fxart/LOOSE.ROB", RedguardSceneTestData.Rob(("WALL", 0, triangle)));
        install.Write("3dart/REDGUARD.COL", XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static _ => (192, 16, 244))));
        if (hasStartup)
        {
            var rgb = XnGineTestTextureBuilder.Rgb768(static i => i == 85 ? ((byte)107, (byte)165, (byte)247) : ((byte)0, (byte)0, (byte)0));
            install.Write("fxart/REDGUARD.COL", XnGineTestTextureBuilder.ColFile(rgb));
        }

        var model = await LoadOnlyPart(install, "redguard/map/LOOSE");
        var part = Assert.Single(Assert.Single(model.Meshes).Primitives);
        var color = model.Materials[Assert.IsType<int>(part.MaterialIndex)].BaseColor;
        if (hasStartup)
        {
            Assert.Equal(new Vector4(XnGineModelTextures.SrgbToLinear(107), XnGineModelTextures.SrgbToLinear(165),
                XnGineModelTextures.SrgbToLinear(247), 1), color);
            Assert.DoesNotContain(model.Diagnostics, static d => d.Code == RedguardSceneDiagnostics.FxMaterialMissing);
        }
        else
        {
            Assert.Equal(Vector4.One, color);
            Assert.Contains(model.Diagnostics, static d => d.Code == RedguardSceneDiagnostics.FxMaterialMissing);
        }
    }

    private static async Task<ModelDocument> LoadOnlyPart(RedguardWorldTestData.Install install, string mapId)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(mapId, out var entry));
        Assert.True(entry.Capabilities.HasFlag(WorldCapabilities.Scene3D));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var instance = Assert.Single(scene.Document.Instances);
        return Assert.IsType<ModelDocument>(await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token));
    }

    [Fact]
    public async Task SoftwareArchiveWinsWhenBothArtBanksContainTheMap()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        install.Write("fxart/HALL.ROB", RedguardSceneTestData.Rob(("WALL", 0, new byte[4])));
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/HALL", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        Assert.Null(scene.Level.Map.FxArtDirectory);
        var instance = Assert.Single(scene.Document.Instances,
            item => item.Id == RedguardWorldLegend.Element(RedguardWorldLegend.Static, 0));
        Assert.NotNull(await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token));
    }
}
