using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall exteriors of the synthetic install (<see cref="DaggerfallWorldTestData" />) end to end: the catalog's
///     exterior entries and reasons; Test City's map (the composed automap, blocks, buildings and their inspection) and scene
///     (one instance per resolved block, the start, the bounds); and the agreement of the two through the block models the
///     RMB scene reader composes, each pinned against values worked out by hand from the fixture.
/// </summary>
/// <remarks>
///     Test City: 2 x 2, origin (3,620,864, 11,124,736), letter G. Slot 0 RESIAA07.RMB (column 0, row 0), slot 1
///     TEMPGAH0.RMB (1, 0), slot 2 WALLAL12.RMB (0, 1), slot 3 TVRNGL03.RMB (1, 1), which BLOCKS.BSA lacks. The diagnostic
///     colors are the golden-ratio hues <c>classic block export</c> draws, computed outside BMT by the package's census
///     script (receipt <c>exterior_census.json</c>, "colors"): code 3 (242, 84, 222), 7 (91, 242, 84), 19 (156, 84, 242),
///     22 (84, 150, 242); code 0 is (16, 16, 16) and a missing block's cell (0, 0, 0).
/// </remarks>
public sealed class DaggerfallExteriorWorldTests
{
    private const string City = "daggerfall/location/17/1";
    private const string CityExterior = "daggerfall/location/17/1/exterior";
    private const string ManorExterior = "daggerfall/location/0/0/exterior";
    private const string RuinExterior = "daggerfall/location/0/1/exterior";

    /// <summary>The block markers' labels, in slot order.</summary>
    private static readonly string[] BlockLabels =
        ["RESIAA07.RMB", "TEMPGAH0.RMB", "WALLAL12.RMB", "TVRNGL03.RMB (not found)"];

    /// <summary>Test Ruin's children: its exterior, its dungeon, then its wilderness.</summary>
    private static readonly string[] RuinChildren =
        [RuinExterior, "daggerfall/location/0/1/dungeon", "daggerfall/location/0/1/wilderness"];

    /// <summary>Test City's children: its exterior, then its wilderness.</summary>
    private static readonly string[] CityChildren = [CityExterior, City + "/wilderness"];

    /// <summary>
    ///     The scene's model keys, in slot order (the missing block places nothing), under the presentation-default climate
    ///     231 at the default moment, month 0, which sub_88A68 draws as winter for its class 5 (owner decision O-W4): the
    ///     install holds no CLIMATE.PAK unless asked for its rasters.
    /// </summary>
    private static readonly string[] ModelKeys =
    [
        "daggerfall/rmb/231-winter/RESIAA07.RMB", "daggerfall/rmb/231-winter/TEMPGAH0.RMB",
        "daggerfall/rmb/231-winter/WALLAL12.RMB"
    ];

    /// <summary>The map's layers, in drawing order: the textured top view first (the visible default, owner call O-1).</summary>
    private static readonly string[] Layers =
    [
        DaggerfallExteriorTopView.TopLayerId, DaggerfallExteriorMapBuilder.AutomapLayerId,
        DaggerfallExteriorMapBuilder.BlocksLayerId, DaggerfallExteriorMapBuilder.BuildingsLayerId
    ];

    /// <summary>
    ///     Every location lists its exterior first: Test City's with both views, its detail (the location's name, then 2 x 2,
    ///     three distinct blocks, one missing), its four slots, its frame and its default frame, the grid padded by 256 (-256,
    ///     -4,352, 8,704, 8,704); Test Manor's (header grid 0 x 0, the taverns' case) and Test Ruin's (its only block missing)
    ///     with no view and the reason.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryExterior_WithItsViewsOrItsReason()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root, 3);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var city = Entry(catalog, CityExterior);
        Assert.Equal("Exterior", city.Label);
        Assert.Equal(WorldEntryKind.Exterior, city.Kind);
        Assert.True(city.HasMap2D && city.HasScene3D);
        Assert.Equal(City, city.ParentId);
        Assert.Equal("Test City: 2 x 2 RMB blocks, 3 distinct, 1 not in BLOCKS.BSA", city.Detail);
        Assert.Equal(4L, city.ContentCount);
        Assert.Equal(new MapRectangle(-256, -4352, 8704, 8704), city.DefaultFrame);
        Assert.True(city.Coordinates!.HasSameFrame(DaggerfallExteriorFrame.Coordinates(CityExterior)));
        Assert.Equal(CityChildren, catalog.GetChildren(City).Select(static entry => entry.Id));

        var manor = Entry(catalog, ManorExterior);
        Assert.Equal(WorldCapabilities.None, manor.Capabilities);
        Assert.Equal("Test Manor: 0 x 0 RMB blocks (record header bytes 103 and 104)", manor.Detail);
        Assert.StartsWith("the record header gives a 0 x 0 block grid", manor.UnavailableReason, StringComparison.Ordinal);
        Assert.EndsWith("say 1 x 1", manor.UnavailableReason, StringComparison.Ordinal);
        var ruin = Entry(catalog, RuinExterior);
        Assert.Equal(WorldCapabilities.None, ruin.Capabilities);
        Assert.StartsWith("none of the 1 block name(s) resolves in BLOCKS.BSA (GRVEAA05.RMB: BLOCKS.BSA holds no entry",
            ruin.UnavailableReason, StringComparison.Ordinal);
        Assert.True(source.TryGetTarget(RuinExterior, out var target));
        Assert.Null(target.Document);
        Assert.Equal(RuinChildren, catalog.GetChildren("daggerfall/location/0/1").Select(static entry => entry.Id));

        var token = TestContext.Current.CancellationToken;
        var level = await source.LoadExteriorAsync(CityExterior, token);
        Assert.NotNull(level);
        Assert.Same(level, await source.LoadExteriorAsync(CityExterior, token));
        Assert.Equal(3, level.ResolvedCount);
        Assert.Null(await source.LoadExteriorAsync(ManorExterior, token));
    }

    /// <summary>
    ///     The composed automap is 128 x 128 over (0, -4,096, 8,192, 8,192), north up: the southern row's RESIAA07 code 19 at
    ///     its automap (0, 0) lands at image (0, 64), the bottom-left cell's top-left pixel; TEMPGAH0's code 22 at (20, 10) at
    ///     (84, 74); the northern row's WALLAL12 codes 3 at (3, 5) and 7 at (63, 63) at (3, 5) and (63, 63); code 0 is dark
    ///     grey and the missing TVRNGL03 cell, top right, is black. Without the row flip RESIAA07's code would sit at (0, 0),
    ///     which holds WALLAL12's code 0 here.
    /// </summary>
    [Fact]
    public async Task CityMap_ComposesTheAutomapNorthUp()
    {
        var map = await LoadCityMapAsync();

        var document = map.Document;
        Assert.Equal(Layers, document.Layers.Select(static layer => layer.Id));
        var automap = Assert.Single(Layer(document, DaggerfallExteriorMapBuilder.AutomapLayerId).Rasters);
        Assert.Equal(new MapRectangle(0, -4096, 8192, 8192), automap.Bounds);
        Assert.Equal(128, automap.Image.Width);
        Assert.Equal(128, automap.Image.Height);
        Assert.Equal((156, 84, 242, 255), Pixel(automap, 0, 64));
        Assert.Equal((84, 150, 242, 255), Pixel(automap, 84, 74));
        Assert.Equal((242, 84, 222, 255), Pixel(automap, 3, 5));
        Assert.Equal((91, 242, 84, 255), Pixel(automap, 63, 63));
        Assert.Equal((16, 16, 16, 255), Pixel(automap, 1, 64));
        Assert.Equal((16, 16, 16, 255), Pixel(automap, 0, 0));
        Assert.Equal((0, 0, 0, 255), Pixel(automap, 100, 10));
        Assert.Equal(DaggerfallWorldFrame.BlockUnits, document.Coordinates.Units);
        Assert.NotNull(document.Grid);
    }

    /// <summary>
    ///     Four block markers at the block centers (2,048, 2,048), (6,144, 2,048), (2,048, -2,048) and (6,144, -2,048), the last
    ///     missing; three buildings at their sub-blocks, each in its town automap class: RESIAA07's House1 at (1,000, 1,500)
    ///     a house and WeaponSmith at (3,000, 500) a shop, TEMPGAH0's Temple at (4,096 + 2,048, 2,048) among the guilds and
    ///     temples; identities pack category, slot and sub-block.
    /// </summary>
    [Fact]
    public async Task CityMap_PlacesBlocksAndBuildings()
    {
        var map = await LoadCityMapAsync();

        var blocks = Layer(map.Document, DaggerfallExteriorMapBuilder.BlocksLayerId);
        Assert.Equal(4, blocks.Shapes.Count);
        Assert.Equal(BlockLabels, blocks.Markers.Select(static marker => marker.Label));
        Assert.Equal(new MapPoint(2048, 2048), blocks.Markers[0].Position);
        Assert.Equal(new MapPoint(6144, 2048), blocks.Markers[1].Position);
        Assert.Equal(new MapPoint(2048, -2048), blocks.Markers[2].Position);
        Assert.Equal(new MapPoint(6144, -2048), blocks.Markers[3].Position);
        Assert.Equal(DaggerfallExteriorLegend.MissingBlock, blocks.Markers[3].CategoryIndex);
        Assert.Equal(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 2, 0), blocks.Markers[2].Id);

        var buildings = Layer(map.Document, DaggerfallExteriorMapBuilder.BuildingsLayerId).Markers;
        Assert.Equal(3, buildings.Count);
        AssertBuilding(buildings, DaggerfallExteriorLegend.House, 0, 0, new MapPoint(1000, 1500), "House1, quality 5");
        AssertBuilding(buildings, DaggerfallExteriorLegend.Shop, 0, 1, new MapPoint(3000, 500), "WeaponSmith, quality 9");
        AssertBuilding(buildings, DaggerfallExteriorLegend.Guild, 1, 0, new MapPoint(6144, 2048), "Temple, quality 12");
        Assert.True(map.Document.Bounds.Contains(new MapPoint(-200, -4300)));
    }

    /// <summary>
    ///     Inspection reads the exterior back: the temple block's slot, MAPS.BSA bytes, the namer's steps, its origin and
    ///     contents; the House1's building entry, its town automap class (by its type, its origin pixel being code 0, and in
    ///     BMT's hue, this install holding no PAL.RAW), its sub-block and why no MAPS.BSA building is paired; the missing
    ///     block's reason; engine positions add the location's origin.
    /// </summary>
    [Fact]
    public async Task CityMap_DescribesBlocksAndBuildings()
    {
        var map = await LoadCityMapAsync();
        var elements = map.ResolveElements()!;

        Assert.True(elements.TryGetTarget(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 1, 0),
            out var templeTarget));
        var temple = map.Describe!(templeTarget);
        Assert.Equal("TEMPGAH0.RMB", temple.DisplayName);
        Assert.Contains(Property("Slot", "1 of 2 x 2: column 1 (0 west), row 0 (0 south)"), temple.Properties);
        Assert.Contains(Property("MAPS.BSA bytes", "index 13, number 0, character 0x17; exterior byte +46 0x47"),
            temple.Properties);
        Assert.Contains(Property("Name rule",
            "TEMP (index 13), then 'G' (character bit 4 set: the location's exterior byte +46), then 'A' (size 0 = " +
            "(character >> 5) & 3), then 'H' and the number's first digit (the temple rule, index 13)"), temple.Properties);
        Assert.Contains(Property("Origin (X0, Z0)",
            "3624960, 11128832 (the block's north-west corner, where FALL.EXE places its contents)"), temple.Properties);
        Assert.Contains(Property("Contents", "1 sub-block(s) with 1 exterior model(s); 0 block model(s); 0 block flat(s)"),
            temple.Properties);
        Assert.Contains(Property("Engine position (X, Z)", "3627008, 11126784 (+X east, +Z north)"), temple.Properties);

        Assert.True(elements.TryGetTarget(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.House, 0, 0),
            out var houseTarget));
        var house = map.Describe(houseTarget).Properties;
        Assert.Contains(Property("Block", "RESIAA07.RMB (slot 0, column 0, row 0)"), house);
        Assert.Contains(Property("Sub-block", "0 of 2, stored at (1000, 1500), placed at (X0 + x, Z0 - z)"), house);
        Assert.Contains(Property("Building type", "House1"), house);
        Assert.Contains(Property("Town automap class",
            "Houses and palace: code 18 (the building type plus one) is PAL.RAW entry 0x4D in FALL.EXE's town automap table (0x17A103); the sub-block's origin holds code 0, which is skipped by the town automap (sub_27E4F skips 0, 250 and 251); drawn here in BMT's hue (the install holds no PAL.RAW)"),
            house);
        Assert.Contains(Property("Quality", "5"), house);
        Assert.Contains(Property("Faction", "7"), house);
        Assert.Contains(Property("Name seed", "300"), house);
        Assert.Contains(Property("Map position (x, y)", "1000, 1500"), house);
        Assert.Contains(house, static property =>
            property.Key == "MAPS.BSA building" && property.Value.StartsWith("not paired", StringComparison.Ordinal));

        Assert.True(elements.TryGetTarget(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.MissingBlock, 3, 0),
            out var missingTarget));
        Assert.Contains(map.Describe(missingTarget).Properties, static property =>
            property.Key == "Resolution" &&
            property.Value.StartsWith("BLOCKS.BSA holds no entry whose first 8 characters are TVRNGL03",
                StringComparison.Ordinal));
    }

    /// <summary>
    ///     The scene shares the map's frame and places one instance per resolved block, each carrying its block marker's
    ///     identity, its block's model key and the cell's translation: 0, 256 (4,096, 0, 0) and 256 (0, 0, -4,096). It opens
    ///     at the open automap pixel nearest the grid's center (4,096, 0): WALLAL12's (63, 63) holds code 7, so of the tied
    ///     pixels the first in image order is RESIAA07's (63, 0), map (4,064, 32), the eye 64 block units up at document
    ///     (1,040,384, 16,384, 8,192), facing north; no collision or motion; bounds the grid widened by 1,024 block units.
    /// </summary>
    [Fact]
    public async Task CityScene_PlacesOneInstancePerBlock_InTheMapsFrame()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, CityExterior);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadExteriorSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.True(document.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.Equal(DaggerfallRmbSceneUnits.Units, document.Units);
        Assert.Equal(ModelKeys, document.Instances.Select(static instance => instance.ModelKey));
        Assert.Equal(Layer(map.Document, DaggerfallExteriorMapBuilder.BlocksLayerId).Markers.Take(3)
                .Select(static marker => marker.Id),
            document.Instances.Select(static instance => instance.Id));
        Assert.Equal(Vector3.Zero, document.Instances[0].Transform.Translation);
        Assert.Equal(new Vector3(1_048_576, 0, 0), document.Instances[1].Transform.Translation);
        Assert.Equal(new Vector3(0, 0, -1_048_576), document.Instances[2].Transform.Translation);

        Assert.Equal(DaggerfallExteriorStartKind.OpenGround, scene.Start.Kind);
        Assert.Equal(new MapPoint(4064, 32), scene.Start.Position);
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(1_040_384, 16_384, 8_192), pose.Position);
        Assert.Equal(-Vector3.UnitZ, pose.Forward);
        Assert.Null(document.Collision);
        Assert.Null(document.MotionOptions);
        Assert.Equal(Vector3.UnitY, document.WorldUp);
        Assert.Equal(new Vector3(-262_144, -262_144, -1_310_720), document.Bounds.Minimum);
        Assert.Equal(new Vector3(2_359_296, 262_144, 1_310_720), document.Bounds.Maximum);
    }

    /// <summary>
    ///     The block models the content provider loads (the RMB scene reader's block documents) land on the map's markers:
    ///     RESIAA07's sub-block 0 model under the House1 marker (1,000, 1,500), TEMPGAH0's under the Temple marker (6,144,
    ///     2,048) once its instance is applied, and WALLAL12's block model, stored at (2,048, 0, -2,048), at map (2,048,
    ///     -2,048), engine (X0 + x, Z0 + z) in the northern row. A key BLOCKS.BSA does not list loads nothing.
    /// </summary>
    [Fact]
    public async Task CityScene_BlockModelsLandOnTheirMapMarkers()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var scene = await source.LoadExteriorSceneAsync(Entry(catalog, CityExterior), token);
        Assert.NotNull(scene);
        var content = scene.Document.Content!;
        var coordinates = scene.Document.Coordinates;

        Assert.Equal(new MapPoint(1000, 1500),
            await NodePointAsync(content, coordinates, scene.Document.Instances[0], "sub:0/model:0"));
        Assert.Equal(new MapPoint(6144, 2048),
            await NodePointAsync(content, coordinates, scene.Document.Instances[1], "sub:0/model:0"));
        Assert.Equal(new MapPoint(2048, -2048),
            await NodePointAsync(content, coordinates, scene.Document.Instances[2], "misc/model:0"));
        Assert.Null(await content.LoadModelAsync("daggerfall/rmb/231-winter/TVRNGL03.RMB", token));
        Assert.Null(await content.LoadModelAsync("daggerfall/rmb/231-winter/GRVEAA05.RMB", token));
        Assert.Null(await content.LoadModelAsync("daggerfall/rmb/RESIAA07.RMB", token));
    }

    /// <summary>
    ///     Test City's origin Z (11,124,736) puts no row's far edge one unit past a 32,768 boundary, so no slot is shifted
    ///     and its keys carry no segment (<see cref="ModelKeys" />); the content provider still honors the segment: the
    ///     <c>ground-shifted</c> key of RESIAA07 loads the block read with its ground stamped one row south (its scenery row
    ///     says so), the plain key the block as stored, and the same segment on a block BLOCKS.BSA lacks loads nothing.
    /// </summary>
    [Fact]
    public async Task ShiftedBlockKey_LoadsTheBlockStampedOneRowSouth()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var scene = await source.LoadExteriorSceneAsync(Entry(catalog, CityExterior), token);
        Assert.NotNull(scene);
        Assert.All(scene.Level.Layout.Slots, slot =>
            Assert.False(DaggerfallExteriorSceneBuilder.GroundShifted(scene.Level.Layout, slot)));
        var content = scene.Document.Content!;

        var shifted = await content.LoadModelAsync("daggerfall/rmb/231-winter/ground-shifted/RESIAA07.RMB", token);
        var stored = await content.LoadModelAsync("daggerfall/rmb/231-winter/RESIAA07.RMB", token);

        Assert.NotNull(shifted);
        Assert.NotNull(stored);
        Assert.True(GroundShifted(shifted));
        Assert.False(GroundShifted(stored));
        Assert.Null(await content.LoadModelAsync("daggerfall/rmb/231-winter/ground-shifted/TVRNGL03.RMB", token));
    }

    /// <summary>What a block model's scenery row says about its ground shift.</summary>
    private static bool GroundShifted(ModelDocument model)
    {
        using var scenery = JsonDocument.Parse(Assert.Single(model.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.SceneryKind).PayloadJson);
        return scenery.RootElement.GetProperty("groundShifted").GetBoolean();
    }

    /// <summary>
    ///     Explore's document source dispatches an exterior entry to the exterior scene and describes its block instances:
    ///     TEMPGAH0's instance names its block, slot and placement; a building's identity is no scene element. An entry with
    ///     no view opens nothing.
    /// </summary>
    [Fact]
    public async Task DocumentSource_OpensAndDescribesTheExteriorScene()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldDocumentSource.Open(install.Root, 6);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var presentation = await source.LoadSceneAsync(Entry(catalog, CityExterior), token);
        var map = await source.LoadMapAsync(Entry(catalog, CityExterior), token);

        Assert.NotNull(presentation);
        Assert.NotNull(map);
        Assert.Equal(3, presentation.Document.Instances.Count);
        var describe = presentation.DescribeElement!;
        var details = describe(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 1, 0));
        Assert.NotNull(details);
        Assert.Equal("Exterior: Test City, TEMPGAH0.RMB", details.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Category", DaggerfallExteriorInspection.BlockInstanceCategory),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Scene reader",
            "bmt.daggerfall.rmb, the block read alone, placed at 256 x (4096, 0, 0) document units"), details.Properties);
        Assert.Null(describe(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.House, 0, 0)));
        Assert.Null(describe(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.MissingBlock, 3, 0)));
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, ManorExterior), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, RuinExterior), token));
    }

    /// <summary>
    ///     With CLIMATE.PAK, an exterior's blocks are keyed and read under the location's climate set as FALL.EXE reads it
    ///     (RE-31: column (X &gt;&gt; 15) + 1 and row 499 - (Z &gt;&gt; 15) of the overlay): Test City's origin (3,620,864,
    ///     11,124,736) reads column 111, row 160, which the fixture fills with the ocean value 223, read as 228 (class 3), so
    ///     at the default moment (month 0) its blocks' keys carry <c>223-winter</c> (ground TEXTURE.403, nature TEXTURE.503:
    ///     sub_88A68, owner decision O-W4); the block document loaded by such a key states the set in
    ///     its presentation row, and the Inspection panel names the set and where it came from. Without CLIMATE.PAK the keys
    ///     carry the presentation default (<see cref="ModelKeys" />).
    /// </summary>
    [Fact]
    public async Task CityScene_KeysItsBlocksByTheLocationsClimate()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true);
        await using var source = DaggerfallWorldDocumentSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, CityExterior);

        var presentation = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(presentation);
        var instances = presentation.Document.Instances;
        Assert.Equal(ModelKeys.Select(static key => key.Replace("/231-winter/", "/223-winter/", StringComparison.Ordinal)),
            instances.Select(static instance => instance.ModelKey));
        var model = await presentation.Document.Content!.LoadModelAsync(instances[0].ModelKey, token);
        Assert.NotNull(model);
        var row = Assert.Single(model.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind);
        Assert.Contains("\"token\":\"223-winter\"", row.PayloadJson, StringComparison.Ordinal);
        var details = presentation.DescribeElement!(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 0, 0));
        Assert.NotNull(details);
        Assert.Contains(details.Properties, static property => property.Key == "Ground and scenery" &&
            property.Value.StartsWith("climate 223 (read as 228), winter: ground TEXTURE.403, nature TEXTURE.503",
                StringComparison.Ordinal) && property.Value.Contains("column 111, row 160", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Without BLOCKS.BSA the catalog still loads: Test City's exterior is listed with no view and says the install holds
    ///     no BLOCKS.BSA.
    /// </summary>
    [Fact]
    public async Task WithoutBlocksBsa_ExteriorsSayWhy()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        File.Delete(Path.Combine(install.Arena2, "BLOCKS.BSA"));
        await using var source = DaggerfallWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var city = Entry(catalog, CityExterior);
        Assert.Equal(WorldCapabilities.None, city.Capabilities);
        Assert.Contains("RESIAA07.RMB: the install holds no BLOCKS.BSA", city.UnavailableReason, StringComparison.Ordinal);
    }

    private static async Task<WorldMapPresentation> LoadCityMapAsync()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var presentation = await source.LoadMapAsync(Entry(catalog, CityExterior), token);
        Assert.NotNull(presentation);
        return presentation;
    }

    /// <summary>The map point under a placement node of an instance's block model.</summary>
    private static async Task<MapPoint> NodePointAsync(IWorldSceneContentProvider content, MapCoordinateSpace coordinates,
        WorldSceneInstance instance, string nodeName)
    {
        var model = await content.LoadModelAsync(instance.ModelKey, TestContext.Current.CancellationToken);
        Assert.NotNull(model);
        var node = Assert.Single(model.Nodes, candidate => candidate.Name == nodeName);
        var world = Vector3.Transform(node.LocalTransform.Translation, instance.Transform);
        Assert.True(coordinates.TryFromWorld(world, out var point));
        return point;
    }

    private static void AssertBuilding(IReadOnlyList<MapMarker> markers, int category, int slot, int ordinal,
        MapPoint position, string label)
    {
        var marker = Assert.Single(markers,
            candidate => candidate.Id == DaggerfallExteriorLegend.Element(category, slot, ordinal));
        Assert.Equal(category, marker.CategoryIndex);
        Assert.Equal(position, marker.Position);
        Assert.Equal(label, marker.Label);
    }

    private static (int R, int G, int B, int A) Pixel(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>A map layer by its identity (review DR-S3: layers are found by id, never by position).</summary>
    private static MapLayer Layer(MapDocument document, string id)
    {
        return Assert.Single(document.Layers, layer => layer.Id == id);
    }
}
