using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall wildernesses of the synthetic install (<see cref="DaggerfallWorldTestData" />, with its rasters and
///     its wilderness files) end to end: one wilderness entry per location after its exterior and dungeon (owner decision
///     O-W3 S1), its reason without WOODS.WLD, Test City's scene (the ground, 16 scenery chunks and its three resolved
///     blocks objects only, the start on FALL.EXE's height, the terrain's ground collision, the exterior's sky state) and
///     map (layers and bounds), Test Manor's sky, and the model keys, which rebuild their level on a source that has loaded
///     none (review WR-06).
/// </summary>
/// <remarks>
///     Test City arrives at its own pixel (110, 160), slot 0 of the block (110, 160) to (111, 161); CLIMATE.PAK holds 223
///     there, which the default moment (month 0) draws as winter, ground TEXTURE.403 and nature TEXTURE.503 (owner
///     decision O-W4), and whose sky the install cannot draw (it holds no SKY24.DAT, as its exterior says). The region
///     table is region 17's (Test Hold, then Test City: keys 158109 and 160110, ascending); Test City's rectangle is
///     column 70, row 39, 24 x 24 (the fixture's remarks). Test Manor (613, 382) reads 231 there (winter, ground
///     TEXTURE.303, nature TEXTURE.505), whose SKY16.DAT the install holds; its exterior grid is 0 x 0, so no block loads.
/// </remarks>
public sealed class DaggerfallWildernessWorldTests
{
    private const string City = "daggerfall/location/17/1";
    private const string CityWilderness = "daggerfall/location/17/1/wilderness";
    private const string Hold = "daggerfall/location/17/0";
    private const string ManorWilderness = "daggerfall/location/0/0/wilderness";
    private const string GroundKey = "daggerfall/wilderness/17/1/110,160/223-winter/ground";

    private static readonly string[] BlockKeys =
    [
        "daggerfall/rmb/223-winter/objects/RESIAA07.RMB", "daggerfall/rmb/223-winter/objects/TEMPGAH0.RMB",
        "daggerfall/rmb/223-winter/objects/WALLAL12.RMB"
    ];

    private static readonly string[] MapLayers =
    [
        DaggerfallWildernessTopView.TopLayerId, DaggerfallWildernessMapBuilder.HeightsLayerId,
        DaggerfallWildernessMapBuilder.PixelsLayerId, DaggerfallWildernessMapBuilder.PlateausLayerId,
        DaggerfallWildernessMapBuilder.LocationsLayerId
    ];

    /// <summary>
    ///     ⚑ Every location gains a wilderness child after its exterior and dungeon: Test City's children are its exterior and
    ///     its wilderness, Test Hold's its exterior, dungeon and wilderness. The entry: label "Wilderness", kind wilderness,
    ///     both views, its detail opening with the location's name and naming the resident block, four pixels, its own frame,
    ///     the block's bounds. Without WOODS.WLD (no rasters) every wilderness is listed with no view and the reason.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsOneWildernessPerLocation()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal([City + "/exterior", CityWilderness], catalog.GetChildren(City).Select(static entry => entry.Id));
        Assert.Equal([Hold + "/exterior", Hold + "/dungeon", Hold + "/wilderness"],
            catalog.GetChildren(Hold).Select(static entry => entry.Id));
        Assert.Equal(4, catalog.Entries.Count(static entry => entry.Id.EndsWith("/wilderness", StringComparison.Ordinal)));
        var wilderness = Entry(catalog, CityWilderness);
        Assert.Equal(DaggerfallWorldCatalogBuilder.WildernessLabel, wilderness.Label);
        Assert.Equal(WorldEntryKind.Wilderness, wilderness.Kind);
        Assert.True(wilderness.HasMap2D && wilderness.HasScene3D);
        Assert.Equal("Test City: map pixels (110, 160) to (111, 161) as FALL.EXE keeps them on arrival", wilderness.Detail);
        Assert.Equal(4L, wilderness.ContentCount);
        Assert.Equal(CityWilderness, wilderness.Coordinates?.WorldId);
        Assert.Equal(new MapRectangle(0, 0, 65_536, 65_536), wilderness.DefaultFrame);

        using var bare = DaggerfallWorldTestData.CreateInstall();
        await using var bareSource = DaggerfallWorldSource.Open(bare.Root);
        var bareCatalog = await bareSource.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var none = Entry(bareCatalog, CityWilderness);
        Assert.Equal(WorldCapabilities.None, none.Capabilities);
        Assert.Contains("WOODS.WLD", none.UnavailableReason, StringComparison.Ordinal);
        Assert.StartsWith("Test City:", none.Detail, StringComparison.Ordinal);
        Assert.True(bareSource.TryGetTarget(CityWilderness, out var target));
        Assert.Null(target.Document);
    }

    /// <summary>
    ///     ⚑ Test City's scene: the ground, the 16 scenery chunks and its three resolved blocks (TVRNGL03 is missing), each
    ///     block read objects only at the plateau's level; the start is the exterior's start with its feet on FALL.EXE's
    ///     height query there and the eye 64 above; the ground collision is the terrain's over <c>scene.terrain</c>; the sky is
    ///     the exterior's: both are declined for the same reason (climate 223 asks for SKY24.DAT, which the install lacks).
    ///     ⚠ Near miss: the exterior's flat ground (y = 0) under the start. The ground's native row and every scenery chunk's
    ///     state the scenario they show (owner decision O-W2, review PB-01): the ground's its four pixels, build order, plateau,
    ///     three stamps, the four terrain rules and the approximations that apply (A4 on the plateau, no A13); a chunk's the
    ///     same scenario.
    /// </summary>
    [Fact]
    public async Task CityScene_PlacesTheTerrainItsSceneryAndTheTown()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true, sky: true,
            palRaw: DaggerfallSkyTestData.PalRaw());
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadWildernessSceneAsync(Entry(catalog, CityWilderness), token);
        var exterior = await source.LoadExteriorSceneAsync(Entry(catalog, City + "/exterior"), token);

        Assert.NotNull(scene);
        Assert.NotNull(exterior);
        var document = scene.Document;
        var keys = document.Instances.Select(static instance => instance.ModelKey).ToList();
        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount + 3, keys.Count);
        Assert.Equal(GroundKey, keys[0]);
        Assert.Equal("daggerfall/wilderness/17/1/110,160/223-winter/scenery/0", keys[1]);
        Assert.Equal(BlockKeys, keys.Skip(17));
        var level = scene.Level;
        Assert.Equal(new DaggerfallRmbClimate(223, DaggerfallRmbGroundVariant.Winter), level.Climate);
        var plateau = Assert.IsType<DaggerfallTerrainPlateau>(level.Plateau);
        Assert.Equal((0, 70, 39, 24, 24), (plateau.Slot, plateau.Column, plateau.Row, plateau.Width, plateau.Height));
        Assert.All(level.CityBlocks, block => Assert.Equal(plateau.LevelUnits, block.GroundUnits));
        Assert.Equal(3, level.Arrival.StampCounts.Count);
        var start = level.Start;
        Assert.StartsWith("the exterior scene's start", start.Rule, StringComparison.Ordinal);
        Assert.Equal(level.HeightAt(start.X, start.Z), start.Feet);
        Assert.True(start.Feet > 0);
        Assert.NotNull(document.StartPose);
        Assert.Equal(256f * (start.Feet + DaggerfallWildernessStart.EyeHeight), document.StartPose.Position.Y);
        var collision = Assert.IsType<WorldSceneGroundCollision>(document.GroundCollision);
        Assert.Equal(SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Terrain, collision.LayerSetId);
        Assert.Null(document.ScreenBackground);
        Assert.Null(exterior.Document.ScreenBackground);
        Assert.Equal("the install holds no SKY24.DAT", scene.SkyReason);
        Assert.Equal(exterior.SkyReason, scene.SkyReason);

        var ground = await document.Content!.LoadModelAsync(GroundKey, token);
        Assert.NotNull(ground);
        Assert.Contains(ground.Nodes, static node => node.Name == DaggerfallWildernessGround.NodeName);
        using (var groundRow = JsonDocument.Parse(Assert.Single(ground.NativeStates,
                   static state => state.Kind == DaggerfallWildernessGround.GroundKind).PayloadJson))
        {
            var wilderness = groundRow.RootElement.GetProperty("wilderness");
            Assert.Equal(level.Scenario.Describe(), wilderness.GetProperty("scenario").GetString());
            Assert.Equal(DaggerfallWildernessScenario.RecommendedProvenance,
                wilderness.GetProperty("scenarioProvenance").GetString());
            Assert.Equal(4, wilderness.GetProperty("pixels").GetArrayLength());
            Assert.Equal(4, wilderness.GetProperty("buildOrder").GetArrayLength());
            Assert.Equal(3, wilderness.GetProperty("stamps").GetArrayLength());
            Assert.Equal(70, wilderness.GetProperty("plateau").GetProperty("column").GetInt32());
            Assert.Equal(
                [
                    DaggerfallTerrainBuilder.RuleId, DaggerfallTerrainLocations.RuleId, DaggerfallTerrainArrival.RuleId,
                    DaggerfallTerrainQuery.RuleId
                ],
                wilderness.GetProperty("rules").EnumerateArray()
                    .Select(static rule => rule.GetProperty("rule").GetString()).ToArray());
            var approximations = wilderness.GetProperty("approximations").EnumerateArray()
                .Select(static text => text.GetString()).ToList();
            Assert.Contains(DaggerfallWildernessInspection.ApproximationA4, approximations);
            Assert.Contains(DaggerfallWildernessInspection.ApproximationA10, approximations);
            Assert.DoesNotContain(DaggerfallWildernessInspection.ApproximationA13, approximations);
        }

        var chunk = await document.Content.LoadModelAsync(keys[1], token);
        Assert.NotNull(chunk);
        using (var chunkRow = JsonDocument.Parse(Assert.Single(chunk.NativeStates,
                   static state => state.Kind == DaggerfallWildernessScenery.ChunkKind).PayloadJson))
        {
            Assert.Equal(level.Scenario.Describe(),
                chunkRow.RootElement.GetProperty("wilderness").GetProperty("scenario").GetString());
        }

        var block = await document.Content.LoadModelAsync(BlockKeys[0], token);
        Assert.NotNull(block);
        Assert.DoesNotContain(block.Nodes, static node => node.Name == DaggerfallRmbSceneGround.PlacementIdentity);
        using var presentation = JsonDocument.Parse(Assert.Single(block.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind).PayloadJson);
        Assert.True(presentation.RootElement.GetProperty("objectsOnly").GetBoolean());
    }

    /// <summary>
    ///     ⚑ Test Manor's wilderness (climate 231, class 5) declares FALL.EXE's sky at the default moment, as an exterior of
    ///     that climate would (<see cref="DaggerfallSkyState.Recommended" />), and its ground's Inspection shows it on its
    ///     Background line. The manor's exterior grid is 0 x 0, so no block loads: the scene holds the ground and the chunks
    ///     alone, nothing is stamped, its plateau (slot 1, column 78, row 31, 24 x 24) is flattened all the same, and it opens
    ///     at the arrival pixel's center. ⚠ Near miss: the sky of Test City's climate (223, read as 228) asks for SKY24.DAT,
    ///     which the install lacks, and draws nothing.
    /// </summary>
    [Fact]
    public async Task ManorScene_DrawsTheSkyOfItsClimate()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true, sky: true,
            palRaw: DaggerfallSkyTestData.PalRaw());
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, ManorWilderness);

        var scene = await source.LoadWildernessSceneAsync(entry, token);

        Assert.NotNull(scene);
        var background = Assert.IsType<DaggerfallSkyBackground>(scene.Document.ScreenBackground);
        Assert.Same(scene.Sky, background.Renderer);
        Assert.Null(scene.SkyReason);
        Assert.Equal(DaggerfallSkyState.Recommended(231), background.Renderer.State);
        var level = scene.Level;
        Assert.Equal("231-winter", level.Climate.Token);
        var exterior = Entry(catalog, "daggerfall/location/0/0/exterior");
        Assert.Equal(WorldCapabilities.None, exterior.Capabilities);
        Assert.Equal("Test Manor: 0 x 0 RMB blocks (record header bytes 103 and 104)", exterior.Detail);
        Assert.NotNull(exterior.UnavailableReason);
        Assert.Null(level.Exterior);
        Assert.Empty(level.CityBlocks);
        Assert.Empty(level.Arrival.StampCounts);
        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount, scene.Document.Instances.Count);
        var plateau = Assert.IsType<DaggerfallTerrainPlateau>(level.Plateau);
        Assert.Equal((1, 78, 31, 24, 24), (plateau.Slot, plateau.Column, plateau.Row, plateau.Width, plateau.Height));
        Assert.Equal((613 * 32_768 + 16_384, (500 - 382) * 32_768 - 16_384), (level.Start.X, level.Start.Z));
        Assert.StartsWith("the arrival pixel's center", level.Start.Rule, StringComparison.Ordinal);
        var details = DaggerfallWorldInspection.ScenePresentation(entry, scene).DescribeElement!(
            DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.Ground, 0, 0));
        Assert.NotNull(details);
        Assert.Contains(new KeyValuePair<string, string>(DaggerfallWorldSky.PropertyName, background.Renderer.Summary()),
            details.Properties);
        var stated = Assert.Single(details.Properties, static property => property.Key == "Approximations").Value;
        Assert.StartsWith(DaggerfallWildernessInspection.ApproximationA5, stated, StringComparison.Ordinal);
        Assert.Contains(DaggerfallWildernessInspection.ApproximationA6, stated, StringComparison.Ordinal);
        Assert.Contains(DaggerfallWildernessInspection.ApproximationA8, stated, StringComparison.Ordinal);
        Assert.Contains(DaggerfallWildernessInspection.ApproximationA10, stated, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test City's map: the top view, the diagnostic heights (hidden), the four pixels, the plateau and the locations in
    ///     the block (Test City alone: Test Hold's pixel (109, 158) lies outside), over the block's bounds in the scene's frame.
    ///     ⚠ Near miss: listing the region's locations instead of the block's shows Test Hold too.
    /// </summary>
    [Fact]
    public async Task CityMap_LayersAndBounds()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, CityWilderness);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadWildernessSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        Assert.Equal(MapLayers, map.Document.Layers.Select(static layer => layer.Id));
        Assert.NotNull(map.Document.Layers[0].TileSource);
        Assert.False(map.Document.Layers[1].Visible);
        Assert.Equal(new MapRectangle(0, 0, 65_536, 65_536), map.Document.Bounds);
        Assert.True(map.Document.Coordinates.HasSameFrame(scene.Document.Coordinates));
        Assert.Equal(4, map.Document.Layers[2].Markers.Count);
        Assert.Single(map.Document.Layers[3].Markers);
        Assert.Single(map.Document.Layers[4].Markers);
    }

    /// <summary>
    ///     ⚑ A wilderness model key names its level completely (region, index, arrival, climate and part), so a source that
    ///     has loaded no level rebuilds it from the key (review WR-06), and a key whose climate token disagrees with the
    ///     rebuilt level loads nothing.
    /// </summary>
    [Fact]
    public async Task ModelKeys_RebuildTheirLevel()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        Assert.NotNull(await source.Content.LoadModelAsync(GroundKey, token));
        Assert.NotNull(await source.Content.LoadModelAsync(
            "daggerfall/wilderness/17/1/110,160/223-winter/scenery/15", token));
        Assert.Null(await source.Content.LoadModelAsync("daggerfall/wilderness/17/1/110,160/231-winter/ground", token));
        Assert.Null(await source.Content.LoadModelAsync("daggerfall/wilderness/17/1/111,160/223-winter/ground", token));
        Assert.Null(await source.Content.LoadModelAsync("daggerfall/wilderness/17/9/110,160/223-winter/ground", token));
        Assert.True(DaggerfallWorldIds.TryParseWildernessModel(GroundKey, out var region, out var index, out var scenario,
            out var climate, out var chunk));
        Assert.NotNull(scenario);
        Assert.NotNull(climate);
        Assert.Equal((17, 1, "110,160", "223-winter", -1), (region, index, scenario, climate.Token, chunk));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        return Assert.Single(catalog.Entries, entry => entry.Id == id);
    }
}
