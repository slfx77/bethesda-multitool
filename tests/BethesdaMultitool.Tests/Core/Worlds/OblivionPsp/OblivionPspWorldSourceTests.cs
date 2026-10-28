using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP world source over a synthetic UMD tree (<see cref="OblivionPspWorldTestData.CreateInstall" />): the
///     catalog's groups, entries, details, reasons and joins, and a zone's map, scene, model and inspection end to end through
///     the strict entry readers, the world reader and the texture dictionary reader.
/// </summary>
public sealed class OblivionPspWorldSourceTests
{
    private static readonly string[] CatalogOrder =
    [
        "oblivion-psp/zone/gamma", "oblivion-psp/zone/delta", "oblivion-psp/zone/alpha", "oblivion-psp/zone/beta"
    ];

    private static readonly string[] AreaGroups =
        ["oblivion-psp.area/-", "oblivion-psp.area/prison", "oblivion-psp.area/testarea"];

    private static readonly string[] AreaLabels = ["(area not read)", "Prison", "TestArea"];

    private static readonly string[] AlphaLinks = ["Entrance 2", "Entrance 1", "To beta (entrance 1)"];
    private static readonly string[] BetaDelta = ["Beta", "Delta"];
    private static readonly string[] RockOnly = ["rock"];
    private static readonly string[] RockMoss = ["rock", "moss"];
    private static readonly int[] QuadIndices = [0, 1, 2, 0, 2, 3];

    /// <summary>
    ///     The catalog lists the four zones (not the boot sequence, which declares no CZone, nor the loose dictionary),
    ///     grouped under the install's build by the area their world's authoring path names, ordered by area and name.
    ///     Alpha and Beta offer both views and say how they read; Delta finds its textures in its loose dictionary; Gamma,
    ///     whose CZone attaches nothing, opens nothing and says why. Entry names hash to the OPAK FormIDs the record source
    ///     gives (computed in Python by the hash's documented rule).
    /// </summary>
    [Fact]
    public async Task Catalog_ListsZonesByArea_WithDetailsReasonsAndLinks()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root, 3);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        var root = Assert.Single(catalog.RootGroups);
        Assert.Equal(OblivionPspWorldIds.BuildGroup, root.Id);
        Assert.Equal(Path.GetFileName(install.Root), root.Label);
        var areas = catalog.Groups.Where(static group => group.ParentId == OblivionPspWorldIds.BuildGroup).ToArray();
        Assert.Equal(AreaGroups, areas.Select(static group => group.Id));
        Assert.Equal(AreaLabels, areas.Select(static group => group.Label));

        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alpha));
        Assert.Equal("Alpha", alpha.Label);
        Assert.Equal(WorldEntryKind.Zone, alpha.Kind);
        Assert.Equal("oblivion-psp.area/testarea", alpha.GroupId);
        Assert.True(alpha.HasMap2D && alpha.HasScene3D);
        Assert.Equal(8L, alpha.ContentCount);
        Assert.Equal(new MapRectangle(0, 0, 8, 4), alpha.DefaultFrame);
        Assert.Equal("oblivion-psp/zone/alpha", alpha.Coordinates?.WorldId);
        Assert.Equal(
            "GR.ARC entry 1; world: 2 sectors, 4 triangles, 8 vertices, textured, prelit (flags 0x4001007D); " +
            "collision: the render world (CZoneCollision attaches it); textures: 1 of 2 in the entry, 1 unresolved " +
            "(1 names; drawn untextured); exits: beta (1); entrances: 2, 1; OPAK 0x4F026849", alpha.Detail);

        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/beta", out var beta));
        Assert.Equal(
            "GR.ARC entry 2; world: 1 sectors, 2 triangles, 4 vertices, greybox (flags 0x40000071); collision: a " +
            "separate world of 2 triangles (not walked yet); exits: Alpha (2); entrances: 1; OPAK 0x4F9C0C9B",
            beta.Detail);

        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/delta", out var delta));
        Assert.Contains("textures: 0 of 2 in the entry, 2 in Delta.txd", delta.Detail, StringComparison.Ordinal);
        Assert.Equal("oblivion-psp.area/prison", delta.GroupId);

        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/gamma", out var gamma));
        Assert.Equal(WorldCapabilities.None, gamma.Capabilities);
        Assert.Equal("its CZone entity attaches no rwID_WORLD resource of the entry", gamma.UnavailableReason);
        Assert.Equal("GR.ARC entry 3; OPAK 0x4F7D3557", gamma.Detail);
        Assert.Null(gamma.Coordinates);

        var result = source.CatalogResult!;
        var link = Assert.Single(result.Links, static candidate => candidate.FromKey == "alpha");
        Assert.Equal(("beta", false, true), (link.ResolvedKey, link.ExactCase, link.EntranceFound));
        var back = Assert.Single(result.Links, static candidate => candidate.FromKey == "beta");
        Assert.Equal(("alpha", true, true), (back.ResolvedKey, back.ExactCase, back.EntranceFound));
        Assert.Equal(BetaDelta, result.Elsewhere("moss", "Alpha"));
        Assert.Empty(result.Elsewhere("nothing", "Alpha"));
    }

    /// <summary>
    ///     Alpha's map: the world from above at 64 pixels a unit (512 x 256 over x 0 to 8, z 0 to 4), every pixel covered;
    ///     the ground quad textured with rock times the prelit color (texel (0, 1), index 1: red 16, green 160, blue 32, times
    ///     255, 128, 64), the raised quad untextured (moss is unresolved) in the prelit color itself; the entrances and exit
    ///     on their own layer, the other placed entities on the entity layer, all sharing the scene's frame.
    /// </summary>
    [Fact]
    public async Task Alpha_Map_DrawsTheWorldFromAboveWithItsMarkers()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alpha));

        var map = await source.LoadMapAsync(alpha, token);

        Assert.NotNull(map);
        Assert.Equal(64.0, map.Picture.PixelsPerUnit);
        Assert.Equal(512L * 256, map.Picture.CoveredPixels);
        Assert.Equal(new MapRectangle(0, 0, 8, 4), map.Picture.Bounds);
        var image = map.Picture.Image;
        Assert.Equal((512, 256), (image.Width, image.Height));
        Assert.Equal(new byte[] { 16, 80, 8, 255 }, Pixel(image, 10, 30));
        Assert.Equal(new byte[] { 255, 128, 64, 255 }, Pixel(image, 400, 100));

        var layers = map.Document.Layers;
        Assert.Equal(OblivionPspWorldMapBuilder.PrelitLabel,
            layers.Single(static layer => layer.Id == OblivionPspWorldMapBuilder.SurfaceLayerId).Label);
        var links = layers.Single(static layer => layer.Id == OblivionPspWorldMapBuilder.LinksLayerId).Markers;
        Assert.Equal(AlphaLinks, links.Select(static marker => marker.Label));
        Assert.Equal(new MapPoint(2, 2), links[1].Position);
        var entities = layers.Single(static layer => layer.Id == OblivionPspWorldMapBuilder.EntitiesLayerId).Markers;
        Assert.Equal(5, entities.Count);
        Assert.Contains(entities, static marker =>
            marker.Label == "p0" && marker.CategoryIndex == OblivionPspWorldLegend.PatrolPoint &&
            marker.Position == new MapPoint(1, 1));
        Assert.Contains(entities, static marker => marker.CategoryIndex == OblivionPspWorldLegend.Light);
        Assert.Equal(OblivionPspWorldLegend.Element(3), links[1].Id);
        Assert.Equal("oblivion-psp/zone/alpha", map.Document.Coordinates.WorldId);
    }

    /// <summary>
    ///     Alpha's scene opens at the spawner named "1" (the second spawner in the entry), feet at (2, 0, 2), facing its
    ///     matrix's at row (+X), the eye the zone's camera height 1.75 above; Alpha places no object, so its one instance
    ///     is the zone's world part (key <c>oblivion-psp/zone/alpha/world</c>) at the identity, and the map and scene share
    ///     one frame. The model is the world as stored: two primitives (rock textured, moss untextured with a diagnostic
    ///     naming where moss lives), prelit vertex colors in linear, unlit, single-sided.
    /// </summary>
    [Fact]
    public async Task Alpha_SceneAndModel_FollowTheWorldAsStored()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alpha));

        var scene = await source.LoadSceneAsync(alpha, token);
        var map = await source.LoadMapAsync(alpha, token);

        Assert.NotNull(scene);
        Assert.NotNull(map);
        Assert.True(scene.Document.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.Equal(OblivionPspWorldStartKind.FirstEntrance, scene.Start.Kind);
        Assert.Equal(3, scene.Start.EntityOrdinal);
        Assert.Equal(new Vector3(2, 0, 2), scene.Start.Feet);
        Assert.Equal(Vector3.UnitX, scene.Start.Forward);
        Assert.Equal(1.75f, scene.Start.EyeHeight);
        Assert.True(scene.Start.EyeFromCamera);
        Assert.NotNull(scene.Document.StartPose);
        Assert.Equal(new Vector3(2, 1.75f, 2), scene.Document.StartPose.Position);
        Assert.Equal(1.75f, scene.Document.MotionOptions!.EyeHeight, 4);
        Assert.Equal(Vector3.UnitY, scene.Document.WorldUp);
        var instance = Assert.Single(scene.Document.Instances);
        Assert.Equal("oblivion-psp/zone/alpha/world", instance.ModelKey);
        Assert.Equal(OblivionPspWorldLegend.GeometryElement, instance.Id);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Empty(scene.Instances);

        var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal(OblivionPspWorldModelBuilder.FormatId, model.SourceFormat);
        Assert.Equal(RockOnly, model.Images.Select(static image => image.Name));
        Assert.Equal(2, model.Materials.Count);
        Assert.NotNull(model.Materials[0].Texture);
        Assert.Null(model.Materials[1].Texture);
        Assert.All(model.Materials, static material => Assert.True(material.Unlit && !material.DoubleSided));
        Assert.Equal(SceneAlphaMode.Opaque, model.Materials[0].AlphaMode);
        var primitives = Assert.Single(model.Meshes).Primitives;
        Assert.Equal(2, primitives.Count);
        Assert.Equal(QuadIndices, primitives[0].Indices);
        Assert.Equal(new Vector3(0, 0, 4), primitives[0].Vertices[1].Position);
        Assert.Equal(new Vector2(0, 1), primitives[0].Vertices[1].TexCoord);
        Assert.Equal(1f, primitives[0].Vertices[0].Color.X);
        Assert.Equal(0.21586f, primitives[0].Vertices[0].Color.Y, 4);
        Assert.Equal(0.05127f, primitives[0].Vertices[0].Color.Z, 4);
        var diagnostic = Assert.Single(model.Diagnostics);
        Assert.Equal(OblivionPspWorldModelBuilder.TextureUnresolvedCode, diagnostic.Code);
        Assert.Contains("only Beta, Delta",
            diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
        Assert.Equal(Vector3.UnitY, model.SourceBasis!.Up);
    }

    /// <summary>
    ///     Beta is a greybox with no light entity, so its one sector takes the GE's unlit branch: the model bakes the flat
    ///     material color (100, 150, 200) into its vertex colors, unlit (the near miss, the viewer's light on the stored
    ///     normals, is what the adapter drew before the EBOOT rules); its map shades by slope (a flat ground quad: the
    ///     material color itself). Delta opens at its "initial" spawner with the default eye height, its textures coming
    ///     from its loose dictionary.
    /// </summary>
    [Fact]
    public async Task Greybox_And_LooseDictionary_Zones()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/beta", out var beta));
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/delta", out var delta));

        var betaMap = await source.LoadMapAsync(beta, token);
        var betaModel = await source.LoadModelAsync("oblivion-psp/zone/beta", token);
        var deltaScene = await source.LoadSceneAsync(delta, token);
        var deltaModel = await source.LoadModelAsync("oblivion-psp/zone/delta", token);

        Assert.NotNull(betaMap);
        Assert.Equal(OblivionPspWorldMapBuilder.ShadedLabel, betaMap.Document.Layers
            .Single(static layer => layer.Id == OblivionPspWorldMapBuilder.SurfaceLayerId).Label);
        Assert.Equal(new byte[] { 100, 150, 200, 255 }, Pixel(betaMap.Picture.Image, 100, 100));
        Assert.NotNull(betaModel);
        var material = Assert.Single(betaModel.Materials);
        Assert.True(material.Unlit);
        Assert.Null(material.Texture);
        var primitive = Assert.Single(Assert.Single(betaModel.Meshes).Primitives);
        Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        Assert.Equal(0.127438f, primitive.Vertices[0].Color.X, 5);
        Assert.Equal(0.304987f, primitive.Vertices[0].Color.Y, 5);
        Assert.Equal(0.577580f, primitive.Vertices[0].Color.Z, 5);

        Assert.NotNull(deltaScene);
        Assert.Equal(OblivionPspWorldStartKind.Initial, deltaScene.Start.Kind);
        Assert.Equal(OblivionPspWorldSceneBuilder.DefaultEyeHeight, deltaScene.Start.EyeHeight);
        Assert.False(deltaScene.Start.EyeFromCamera);
        Assert.NotNull(deltaModel);
        Assert.Equal(RockMoss, deltaModel.Images.Select(static image => image.Name));
        Assert.Empty(deltaModel.Diagnostics);
        Assert.Null(await source.LoadModelAsync("oblivion-psp/zone/gamma", token));
        Assert.Null(await source.LoadModelAsync("oblivion-psp/zone/nothing", token));
    }

    /// <summary>
    ///     The inspection reads the entities back: Alpha's spawner "2" is reached from Beta's exit; its exit says where it
    ///     leads (Beta, matched ignoring case, entrance 1 found); the scene's one element is the render world.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesLinksAndTheWorld()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var documents = OblivionPspWorldDocumentSource.Open(install.Root, 0);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alpha));
        var map = await documents.LoadMapAsync(alpha, token);
        var scene = await documents.LoadSceneAsync(alpha, token);
        Assert.NotNull(map);
        Assert.NotNull(scene);
        var zone = documents.Source.CatalogResult!.Zones["alpha"];
        var links = map.Document.Layers.Single(static layer => layer.Id == OblivionPspWorldMapBuilder.LinksLayerId)
            .Markers;

        var spawner = OblivionPspWorldInspection.DescribeMarker(zone, documents.Source.CatalogResult, map.Document,
            links[0]);
        var exit = OblivionPspWorldInspection.DescribeMarker(zone, documents.Source.CatalogResult, map.Document,
            links[2]);
        var world = scene.DescribeElement!(OblivionPspWorldLegend.GeometryElement);

        Assert.Equal("Entrance 2", spawner.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Reached from", "Beta"), spawner.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Position (x, y, z)", "6, 2, 2"), spawner.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Leads to", "Beta (the name differs in case), entrance 1"),
            exit.Properties);
        Assert.NotNull(world);
        Assert.Equal("Alpha", world.DisplayName);
        Assert.Contains(world.Properties, static property => property.Key == "Opens at" &&
                                                             property.Value.Contains("named '1'",
                                                                 StringComparison.Ordinal));
        Assert.Null(scene.DescribeElement!(OblivionPspWorldLegend.Element(0)));
    }

    private static byte[] Pixel(Slfx77.Multitool.Core.Media.DecodedImage image, int x, int y)
    {
        return image.Pixels.Slice((y * image.Width + x) * 4, 4).ToArray();
    }
}
