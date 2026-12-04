// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

public sealed class RedguardFxBillboardTests
{
    [Theory]
    [InlineData(163, 244.5f, 163f)]
    [InlineData(0, 384f, 256f)]
    public async Task WorldBindsNamedCenteredCameraBillboardsWithMapOpacityAndPaletteKey(
        int scale, float halfWidth, float halfHeight)
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry));
        var settings = new byte[1027];
        BinaryPrimitives.WriteUInt16LittleEndian(settings.AsSpan(2 * 350), 1);
        settings[1024] = 42;
        settings[1026] = 220;
        install.Write("maps/TEST.RGM", RedguardSceneTestData.Rgm(("FLAT", settings),
            ("MPSF", RedguardSceneTestData.Flats(((2, -3, 5), 350, 42), ((7, -11, 13), 350, 42)))));
        install.Write("fxart/test.rob", RedguardSceneTestData.Rob(
            ("WALL", 0, Redguard3dfxMeshReaderTests.Mesh("v5.0"))));
        var palette = new byte[768];
        palette[6] = 31;
        palette[7] = 15;
        palette[8] = 7;
        install.Write("fxart/TEST.COL", palette);
        var sprite = RedguardTexBsiFileTests.Still("D50042", 3, 2, 2);
        var headerOffset = sprite.AsSpan().IndexOf("BHDR"u8) + 8;
        BinaryPrimitives.WriteInt16LittleEndian(sprite.AsSpan(headerOffset), 300); // atlas X, ignored for placement
        BinaryPrimitives.WriteInt16LittleEndian(sprite.AsSpan(headerOffset + 22), checked((short)scale));
        var dataOffset = sprite.AsSpan().IndexOf("DATA"u8) + 8;
        sprite[dataOffset] = 0;
        sprite[dataOffset + 1] = 1; // another slot with the same black as the key
        install.Write("fxart/TEXBSI.350", RedguardTexBsiFileTests.Build(
            RedguardTexBsiFileTests.Still("D50000", 1, 1, 1), sprite));
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/TEST", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var first = Assert.Single(scene.Document.Instances,
            v => v.Id == RedguardWorldLegend.Element(RedguardWorldLegend.Flat, 0));
        var second = Assert.Single(scene.Document.Instances,
            v => v.Id == RedguardWorldLegend.Element(RedguardWorldLegend.Flat, 1));
        Assert.Equal(first.ModelKey, second.ModelKey);
        Assert.Equal(new Vector3(512, 768, -1280), first.Transform.Translation);
        var model = await scene.Document.Content!.LoadModelAsync(first.ModelKey, token);
        Assert.NotNull(model);
        var facing = Assert.IsType<SceneBillboard>(Assert.Single(model.Nodes).Billboard);
        Assert.Equal(SceneBillboardAim.CameraPlane, facing.Aim);
        Assert.Equal(SceneBillboardRoll.Camera, facing.Roll);
        Assert.Null(facing.LockedAxis);
        var quad = Assert.Single(Assert.Single(model.Meshes).Primitives);
        Assert.Equal(new Vector3(-halfWidth, halfHeight, 0), quad.Vertices[0].Position);
        Assert.Equal(new Vector3(halfWidth, -halfHeight, 0), quad.Vertices[2].Position);
        var material = Assert.Single(model.Materials);
        Assert.Equal("D50042", material.Name);
        Assert.Equal(SceneAlphaMode.Blend, material.AlphaMode);
        Assert.Equal(221f / 255f, material.BaseColor.W);
        var sampler = Assert.Single(model.Samplers);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MinFilter);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MagFilter);
        var image = PngImageDecoder.Decode(Assert.Single(model.Images).LegacyContent);
        Assert.Equal((3, 2), (image.Width, image.Height));
        Assert.Equal(0, image.Pixels[3]);
        Assert.Equal(0, image.Pixels[7]);
        Assert.Equal([124, 60, 28, 255], image.Pixels[8..12]);
    }
}
