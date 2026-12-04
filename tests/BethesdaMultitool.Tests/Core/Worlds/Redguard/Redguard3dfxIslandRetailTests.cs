// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Redguard3dfxIslandRetailTests
{
    [Fact]
    public async Task DemoOpensItsPlacedHardwareIslandThroughTheMapsAdapter()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string install = @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";
        var root = RealAssetPaths.SampleDirectory(install);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(install));
        await using var source = ClassicWorldAdapters.TryOpen(ClassicGameLocator.DetectFromDirectory(root), root, 0);
        Assert.NotNull(source);
        await CheckIsland(source);
    }

    [Fact]
    public async Task CdHardwareOnlyInstallUsesTheCdMapArchiveAndWorldPalette()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var art = RealAssetPaths.Classics.RedguardDisc1FxArt();
        Assert.SkipWhen(art is null, RealAssetPaths.SkipMessage("Redguard Disc 1 fxart"));
        var cd = Path.GetDirectoryName(art)!;
        using var install = CliExeRunner.CreateTempDirectory();
        File.Copy(Path.Combine(cd, "WORLD.INI"), Path.Combine(install.Path, "WORLD.INI"));
        var maps = Directory.CreateDirectory(Path.Combine(install.Path, "maps")).FullName;
        foreach (var name in new[] { "ISLAND.RGM", "ISLAND.WLD" })
        {
            File.Copy(Path.Combine(cd, "maps", name), Path.Combine(maps, name));
        }
        var fxart = Directory.CreateDirectory(Path.Combine(install.Path, "fxart")).FullName;
        foreach (var name in new[] { "ISLAND.ROB", "ISLAND.COL", "REDGUARD.COL", "TEXBSI.261", "TEXBSI.277",
                     "TEXBSI.357", "TEXBSI.302", "TEXBSI.072", "TEXBSI.350", "TEXBSI.351", "TEXBSI.352", "TEXBSI.354" })
        {
            File.Copy(Path.Combine(art, name), Path.Combine(fxart, name));
        }
        await using var source = RedguardWorldDocumentSource.Open(install.Path, 0);
        await CheckIsland(source);
    }

    private static async Task CheckIsland(IWorldDocumentSource source)
    {
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/ISLAND", out var island));
        Assert.True(island.HasScene3D);
        var scene = await source.LoadSceneAsync(island, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.NotNull(document.Content);
        var terrain = Assert.Single(document.Instances, static instance => instance.Id == 0x4000_0000_0000_0000UL);
        var ground = await document.Content.LoadModelAsync(terrain.ModelKey, token);
        Assert.NotNull(ground);
        var surface = Assert.Single(ground.Meshes.SelectMany(static mesh => mesh.Primitives),
            part => part.MaterialIndex is int i && ground.Materials[i].Name == "D02005");
        Assert.Equal(102 * 6, surface.Indices.Count);
        var binding = Assert.IsType<SceneTextureBinding>(ground.Materials[Assert.IsType<int>(surface.MaterialIndex)].Texture);
        var tile = ground.Images[binding.ImageIndex];
        Assert.Equal("D02005", tile.Name); // Low six WLD bits = 5. The image is at ordinal 57 in TEXBSI.302.
        var groundPixels = PngImageDecoder.Decode(tile.LegacyContent);
        Assert.Equal((64, 64), (groundPixels.Width, groundPixels.Height));
        var groundOffset = (groundPixels.Width + 1) * 4;
        Assert.Equal([160, 116, 76, 255], groundPixels.Pixels[groundOffset..(groundOffset + 4)]);

        var palm = Assert.Single(document.Instances, static instance => instance.Id == 0x0A00_0000_0000_0001UL);
        var model = await document.Content.LoadModelAsync(palm.ModelKey, token);
        Assert.NotNull(model);
        var parts = model.Meshes.SelectMany(static mesh => mesh.Primitives).ToArray();
        Assert.Equal(102 * 3, parts.Sum(static part => part.Indices.Count));
        var vertices = parts.SelectMany(static part => part.Vertices).Select(static vertex => vertex.Position)
            .Distinct().ToArray();
        Assert.Equal(72, vertices.Length);
        var first = new Vector3(-8960, -32768, -3072); // MPSO row 1, first PALMTR01 face corner, in model axes.
        Assert.Contains(first, vertices);
        var world = Vector3.Transform(first, palm.Transform);
        Assert.InRange(Vector3.Distance(world, new Vector3(11926402f, 166368.56f, -15266479f)), 0f, 2f);
        var placed = vertices.Select(point => Vector3.Transform(point, palm.Transform)).ToArray();
        Assert.InRange(Vector3.Distance(placed.Aggregate(Vector3.Min),
            new Vector3(11870374f, 102737.24f, -15327575f)), 0f, 2f);
        Assert.InRange(Vector3.Distance(placed.Aggregate(Vector3.Max),
            new Vector3(11975249f, 233156.24f, -15214569f)), 0f, 2f);

        var fish = Assert.Single(document.Instances, static instance => instance.Id == 0x0500_0000_0000_0007UL);
        var fishModel = await document.Content.LoadModelAsync(fish.ModelKey, token);
        Assert.NotNull(fishModel);
        var fishLocal = new Vector3(47616, -42240, -243968); // MPOB row 7, MEGAFISH, Y angle 512.
        Assert.Contains(fishModel.Meshes.SelectMany(static mesh => mesh.Primitives)
            .SelectMany(static part => part.Vertices), vertex => vertex.Position == fishLocal);
        Assert.InRange(Vector3.Distance(Vector3.Transform(fishLocal, fish.Transform),
            new Vector3(8189696, -206080, -4184576)), 0f, 1f);

        var building = Assert.Single(document.Instances, static instance => instance.Id == 0x0A00_0000_0000_025FUL);
        var buildingModel = await document.Content.LoadModelAsync(building.ModelKey, token);
        Assert.NotNull(buildingModel);
        var primitive = Assert.Single(buildingModel.Meshes.SelectMany(static mesh => mesh.Primitives),
            part => part.MaterialIndex is int i && buildingModel.Materials[i].Name == "C77041");
        Assert.Equal(6, primitive.Indices.Count);
        var materialIndex = Assert.IsType<int>(primitive.MaterialIndex);
        var texture = Assert.IsType<SceneTextureBinding>(buildingModel.Materials[materialIndex].Texture);
        var image = buildingModel.Images[texture.ImageIndex];
        Assert.Equal("C77041", image.Name);
        var decoded = PngImageDecoder.Decode(image.LegacyContent);
        Assert.Equal((16, 16), (decoded.Width, decoded.Height));
        var offset = (2 * decoded.Width + 2) * 4;
        Assert.Equal([104, 164, 244, 255], decoded.Pixels[offset..(offset + 4)]);
    }
}
