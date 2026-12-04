// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardFxBillboardRetailTests
{
    [Fact]
    public async Task DemoIslandPlacesAll576NamedBillboardsAndShowsSourceFrameZero()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string install = @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";
        var root = RealAssetPaths.SampleDirectory(install);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(install));
        var token = TestContext.Current.CancellationToken;
        await using var source = ClassicWorldAdapters.TryOpen(ClassicGameLocator.DetectFromDirectory(root), root, 0);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/ISLAND", out var island));
        var scene = await source.LoadSceneAsync(island, token);
        Assert.NotNull(scene);
        var content = scene.Document.Content;
        Assert.NotNull(content);
        var flats = scene.Document.Instances.Where(v => RedguardWorldLegend.TryDecode(v.Id, out var kind, out _) &&
            kind == RedguardWorldLegend.Flat).ToDictionary(v => v.Id);
        Assert.Equal(576, flats.Count);
        var models = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        var names = new string[576];
        for (var index = 0; index < names.Length; index++)
        {
            var instance = flats[RedguardWorldLegend.Element(RedguardWorldLegend.Flat, index)];
            if (!models.TryGetValue(instance.ModelKey, out var model))
            {
                model = await content.LoadModelAsync(instance.ModelKey, token);
                Assert.NotNull(model);
                models.Add(instance.ModelKey, model);
            }
            var material = Assert.Single(model.Materials);
            var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
            names[index] = material.Name;
            Assert.Equal(material.Name, model.Images[binding.ImageIndex].Name);
        }
        Assert.Equal(13, models.Count);
        // SHA-256 of the six-character ASCII TEXBSI names in original MPSF order, separated by LF.
        Assert.Equal("4885f750deeca0b5037dab3dcc84454076f1095e5451812e61e0f29fab896814",
            Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join('\n', names)))));
        Check(0, "D50002", (45402, -787, 58496), 64, 46, 256, 255, 27, 0, [8, 28, 0, 255]);
        Check(140, "D52000", (30449, -308, 55578), 41, 89, 128, 221, 20, 36, [128, 20, 8, 255]);
        Check(473, "D51007", (39544, -926, 42328), 33, 75, 163, 255, 13, 3, [48, 24, 24, 255]);
        Check(433, "D54000", (35680, -267, 44314), 61, 46, 256, 151, 29, 1, [252, 252, 252, 255]);

        void Check(int ordinal, string name, (int X, int Y, int Z) position, int width, int height, int scale,
            int opacity, int x, int y, byte[] rgba)
        {
            var instance = flats[RedguardWorldLegend.Element(RedguardWorldLegend.Flat, ordinal)];
            Assert.Equal(new Vector3(position.X * 256, -position.Y * 256, -position.Z * 256), instance.Transform.Translation);
            var model = models[instance.ModelKey];
            var material = Assert.Single(model.Materials);
            Assert.Equal(name, material.Name);
            Assert.Equal(opacity == 255 ? SceneAlphaMode.Mask : SceneAlphaMode.Blend, material.AlphaMode);
            Assert.Equal(opacity / 255f, material.BaseColor.W);
            var quad = Assert.Single(Assert.Single(model.Meshes).Primitives);
            Assert.Equal(new Vector3(width * scale * -.5f, height * scale * .5f, 0), quad.Vertices[0].Position);
            var bitmap = PngImageDecoder.Decode(Assert.Single(model.Images).LegacyContent);
            Assert.Equal((width, height), (bitmap.Width, bitmap.Height));
            Assert.Equal(0, bitmap.Pixels[3]);
            var offset = (y * width + x) * 4;
            Assert.Equal(rgba, bitmap.Pixels[offset..(offset + 4)]);
        }
    }
}
