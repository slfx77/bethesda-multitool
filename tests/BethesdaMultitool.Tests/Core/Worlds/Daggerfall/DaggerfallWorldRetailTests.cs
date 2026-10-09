using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Daggerfall world adapter on the retail Steam install, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, independent Python walks of MAPS.BSA, BLOCKS.BSA, WOODS.WLD and the PAK overlays;
///         <c>TestOutput/daggerfall-world-adapter-20261008/receipts/dagger_census.json</c>,
///         <c>dagger_overlay_controls.json</c> and <c>dagger_start_markers.json</c>): 62 regions, 17 of them authored empty
///         (2, 3, 4, 6, 7, 8, 10, 12, 13, 14, 15, 24, 25, 27, 28, 29, 30); 15,251 locations on 15,251 distinct map pixels;
///         4,232 dungeons, every one attached to its location and every one with exactly one start slot and one start marker
///         (TEXTURE.199 record 10) in that slot's block. Locations by type: 410 cities, 1,200 hamlets, 1,834 villages, 1,841
///         farms, 1,500 labyrinths, 1,043 temples, 1,646 taverns, 843 keeps, 1,399 wealthy homes, 475 cults, 1,112 ruins,
///         1,158 poor homes, 774 graveyards, 14 covens and 2 ships. Daggerfall (region 17) holds 1,331 locations and 268
///         dungeons, Wrothgarian Mountains (16) 1,833 and 685.
///     </para>
///     <para>
///         Privateer's Hold (region 17, location 179, map pixel (109, 158)): five blocks, S0000999.RDB the start block at (0,
///         0); 359 models, 6 models with an action, 130 flats, 56 editor flats (one the start marker, at block position (1,135,
///         -1,559, 496)), 71 lights, nothing unloaded and nothing deleted (its one 70300 sits in its origin block). That
///         matches the dungeon scene oracle the scene reader's retail tests pin (365 models, 186 flats of which 56 editor, 71
///         lights). Wayrest's dungeon: 21 blocks, 1,802 models, 7 the engine never loads and 6 70300s it deletes off the grid
///         origin, 1,789 kept (the same oracle, version 4).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallWorldRetailTests
{
    private const int RetailRegions = 62;
    private const int RetailLocations = 15_251;
    private const int RetailDungeons = 4_232;
    private const string PrivateersHold = "daggerfall/location/17/179";

    /// <summary>The regions MAPS.BSA authors empty.</summary>
    private static readonly int[] EmptyRegions = [2, 3, 4, 6, 7, 8, 10, 12, 13, 14, 15, 24, 25, 27, 28, 29, 30];

    /// <summary>Locations by type, in the type's (the legend's) order.</summary>
    private static readonly int[] LocationsByType =
        [410, 1_200, 1_834, 1_841, 1_500, 1_043, 1_646, 843, 1_399, 475, 1_112, 1_158, 774, 14, 2];

    /// <summary>
    ///     The catalog lists the world, the 62 regions (the 17 empty ones with no children), the 15,251 locations (each a
    ///     child of its region, opening the world map), their 15,251 exteriors (each its location's first child; all but the
    ///     two width-0 taverns with both views) and the 4,232 dungeons (each a child of its location, with both views): 34,797
    ///     entries; Daggerfall's and Wrothgarian Mountains' counts match the census.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryRetailRegionLocationAndDungeon()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1 + RetailRegions + 2 * RetailLocations + RetailDungeons, catalog.Entries.Count);
        Assert.Equal(RetailRegions, catalog.Entries.Count(static entry => entry.Kind == WorldEntryKind.Zone));
        var locations = catalog.Entries.Where(static entry =>
            entry.ParentId?.StartsWith(DaggerfallWorldIds.RegionPrefix, StringComparison.Ordinal) == true).ToList();
        Assert.Equal(RetailLocations, locations.Count);
        Assert.All(locations, static entry => Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities));
        var exteriors = catalog.Entries.Where(static entry =>
            entry.Id.EndsWith(DaggerfallWorldIds.ExteriorSuffix, StringComparison.Ordinal)).ToList();
        Assert.Equal(RetailLocations, exteriors.Count);
        Assert.Equal(RetailLocations - 2, exteriors.Count(static entry => entry.HasMap2D && entry.HasScene3D));
        var dungeons = catalog.Entries.Where(static entry => entry.Kind == WorldEntryKind.Interior).ToList();
        Assert.Equal(RetailDungeons, dungeons.Count);
        Assert.All(dungeons, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id));
        Assert.Equal(RetailLocations, Assert.Single(catalog.Entries, static entry => entry.Id == "daggerfall/world")
            .ContentCount);
        Assert.Equal(EmptyRegions, Enumerable.Range(0, RetailRegions)
            .Where(region => catalog.GetChildren(DaggerfallWorldIds.Region(region)).Count == 0));
        Assert.Equal(1_331, catalog.GetChildren("daggerfall/region/17").Count);
        Assert.Equal(268, catalog.GetChildren("daggerfall/region/17").Count(child => catalog.GetChildren(child.Id)
            .Any(static grandchild => grandchild.Id.EndsWith(DaggerfallWorldIds.DungeonSuffix, StringComparison.Ordinal))));
        Assert.Equal(1_833, catalog.GetChildren("daggerfall/region/16").Count);
        Assert.True(catalog.TryGetEntry(PrivateersHold, out var hold));
        Assert.Equal("Privateer's Hold", hold.Label);
    }

    /// <summary>
    ///     The world map places all 15,251 locations, one per map pixel, in their type's category with the census counts;
    ///     every region entry frames all of its locations; the elevation shows over the 1,000 x 500 pixels and the two
    ///     overlays over 1,001 x 500.
    /// </summary>
    [Fact]
    public async Task WorldMap_PlacesEveryLocation_AndEveryRegionFramesItsOwn()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var layers = map.Document.Layers;
        Assert.Equal(1000, Assert.Single(layers[0].Rasters).Image.Width);
        Assert.Equal(1001, Assert.Single(layers[1].Rasters).Image.Width);
        Assert.Equal(1001, Assert.Single(layers[2].Rasters).Image.Width);
        var markers = layers[3].Markers;
        Assert.Equal(RetailLocations, markers.Count);
        Assert.Equal(RetailLocations, markers.Select(static marker => marker.Position).Distinct().Count());
        Assert.Equal(LocationsByType, Enumerable.Range(0, LocationsByType.Length)
            .Select(category => markers.Count(marker => marker.CategoryIndex == category)));
        foreach (var group in markers.GroupBy(static marker =>
                 {
                     Assert.True(DaggerfallWorldLegend.TryDecode(marker.Id, out var region, out _));
                     return region;
                 }))
        {
            Assert.True(catalog.TryGetEntry(DaggerfallWorldIds.Region(group.Key), out var region));
            Assert.NotNull(region.DefaultFrame);
            var frame = region.DefaultFrame.GetValueOrDefault();
            Assert.All(group, marker => Assert.True(frame.Contains(marker.Position), region.Label));
            Assert.Equal(catalog.GetChildren(region.Id).Count, group.Count());
        }
    }

    /// <summary>
    ///     Privateer's Hold: its dungeon entry names its start block; its map holds five blocks and the census's objects by
    ///     category, the start marker at map (1,135, 1,552); its scene opens there, at document 256 (1,135, 1,559, 1,552);
    ///     its model, through the scene reader and the companions, places 365 models and 130 flats (its 56 TEXTURE.199 flats
    ///     are marker rows since B12, no nodes; 186 flat nodes before), the start marker's row over the marker's map point.
    /// </summary>
    [Fact]
    public async Task PrivateersHold_MapSceneAndModel()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(PrivateersHold + "/dungeon", out var entry));
        Assert.Equal("Privateer's Hold: Human stronghold, 5 RDB blocks, start S0000999.RDB", entry.Detail);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(5, markers.Count(static marker => marker.CategoryIndex is DaggerfallDungeonLegend.Block
            or DaggerfallDungeonLegend.StartBlock));
        Assert.Equal("S0000999.RDB (start)", Assert.Single(markers,
            static marker => marker.CategoryIndex == DaggerfallDungeonLegend.StartBlock).Label);
        Assert.Equal(359, Count(markers, DaggerfallDungeonLegend.Model));
        Assert.Equal(6, Count(markers, DaggerfallDungeonLegend.ActionModel));
        Assert.Equal(130, Count(markers, DaggerfallDungeonLegend.Flat));
        Assert.Equal(55, Count(markers, DaggerfallDungeonLegend.EditorFlat));
        Assert.Equal(71, Count(markers, DaggerfallDungeonLegend.Light));
        Assert.Equal(0, Count(markers, DaggerfallDungeonLegend.Unloaded));
        Assert.Equal(0, Count(markers, DaggerfallDungeonLegend.Deleted));
        var start = Assert.Single(markers, static marker => marker.CategoryIndex == DaggerfallDungeonLegend.StartMarker);
        Assert.Equal(new MapPoint(1135, 1552), start.Position);
        Assert.Equal(DaggerfallDungeonStartKind.StartMarker, scene.Start.Kind);
        Assert.Equal(new Vector3(290_560, 399_104, 397_312), scene.Document.StartPose?.Position);
        Assert.True(scene.Document.Coordinates.HasSameFrame(map.Document.Coordinates));

        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal(365, model.Nodes.Count(static node => IsPlacement(node.Name, "/object:")));
        Assert.Equal(130, model.Nodes.Count(static node => IsPlacement(node.Name, "/flat:")));
        Assert.True(DaggerfallDungeonLegend.TryDecode(start.Id, out _, out var slot, out var ordinal));
        var name = string.Create(CultureInfo.InvariantCulture, $"block:{slot}/flat:{ordinal}");
        Assert.DoesNotContain(model.Nodes, candidate => candidate.Name == name);
        var (position, role) = DaggerfallSceneTestSupport.Marker(model, slot, ordinal);
        Assert.Equal("Start", role);
        Assert.True(map.Document.Coordinates.TryFromWorld(position, out var point));
        Assert.Equal(start.Position, point);
    }

    /// <summary>
    ///     Wayrest's dungeon maps the seven models FALL.EXE never loads in their own category, the six 70300s it deletes off
    ///     the grid origin in theirs (the scene oracle's version-4 count), and 1,789 kept.
    /// </summary>
    [Fact]
    public async Task Wayrest_MapsTheModelsTheEngineNeverLoads()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var wayrest = Assert.Single(catalog.GetChildren("daggerfall/region/23"),
            static child => child.Label == "Wayrest" && child.Detail?.StartsWith("City", StringComparison.Ordinal) == true);
        var entry = Assert.Single(catalog.GetChildren(wayrest.Id),
            static child => child.Id.EndsWith(DaggerfallWorldIds.DungeonSuffix, StringComparison.Ordinal));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(21, markers.Count(static marker => marker.CategoryIndex is DaggerfallDungeonLegend.Block
            or DaggerfallDungeonLegend.StartBlock));
        Assert.Equal(7, Count(markers, DaggerfallDungeonLegend.Unloaded));
        Assert.Equal(6, Count(markers, DaggerfallDungeonLegend.Deleted));
        Assert.Equal(1_789, Count(markers, DaggerfallDungeonLegend.Model) +
                            Count(markers, DaggerfallDungeonLegend.ActionModel));
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameRoot</c> over the directory holding ARENA2
    ///     names Daggerfall; the registry's source over it finds the world map by its browsed MAPS.BSA, and describes
    ///     Privateer's Hold's marker, whose identity is its DLOC FormID 0x111100B3 (the records list's), from MAPS.BSA.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensTheWorldMapThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var root = Path.GetDirectoryName(Path.GetFullPath(arena2).TrimEnd(Path.DirectorySeparatorChar))!;
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.True(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.True(catalog.TryGetEntry(source.EntryForAsset(@"ARENA2\MAPS.BSA")!, out var world));
        var map = await source.LoadMapAsync(world, token);
        Assert.NotNull(map);
        Assert.True(map.ResolveElements()!.TryGetTarget(0x1111_00B3UL, out var target));
        var details = map.Describe!(target);
        Assert.Equal("Privateer's Hold", details.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Map pixel (x, y)", "109, 158"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Dungeon", "Privateer's Hold: Human stronghold, 5 RDB blocks"),
            details.Properties);
        Assert.Contains(details.Properties, static property =>
            property.Key == "Region" && property.Value.StartsWith("Daggerfall (region 17,", StringComparison.Ordinal));
        Assert.Equal(DaggerfallRecordSource.LocationDomain, ClassicFormIdScheme.DomainOf(0x1111_00B3));
    }

    private static int Count(IEnumerable<MapMarker> markers, int category)
    {
        return markers.Count(marker => marker.CategoryIndex == category);
    }

    /// <summary>Whether a node name is a dungeon placement root of the given kind: <c>block:N/object:K</c> or <c>/flat:K</c>.</summary>
    private static bool IsPlacement(string name, string kind)
    {
        return name.StartsWith("block:", StringComparison.Ordinal) && name.Contains(kind, StringComparison.Ordinal) &&
               name.IndexOf('/', StringComparison.Ordinal) == name.LastIndexOf('/');
    }

    private static DaggerfallWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "MAPS.BSA")), RealAssetPaths.SkipMessage("MAPS.BSA"));
        return DaggerfallWorldSource.Open(arena2);
    }
}
