using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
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

    /// <summary>Retail FMAP_PAL.COL's SHA-256 (the map-marker investigation's receipt out/s08_travel_dot_colors.json).</summary>
    private const string FmapPalSha256 = "32aca196dc282d1941b4e6d3d452533d872b0fab1f7f018e5c233f57e2e8dcf4";

    /// <summary>The regions MAPS.BSA authors empty.</summary>
    private static readonly int[] EmptyRegions = [2, 3, 4, 6, 7, 8, 10, 12, 13, 14, 15, 24, 25, 27, 28, 29, 30];

    /// <summary>Locations by type, in the type's order.</summary>
    private static readonly int[] LocationsByType =
        [410, 1_200, 1_834, 1_841, 1_500, 1_043, 1_646, 843, 1_399, 475, 1_112, 1_158, 774, 14, 2];

    /// <summary>The legend category identity of each type, in the type's order.</summary>
    private static readonly string[] CategoryIdsByType =
    [
        "daggerfall.location.city", "daggerfall.location.hamlet", "daggerfall.location.village",
        "daggerfall.location.farm", "daggerfall.location.labyrinth", "daggerfall.location.temple",
        "daggerfall.location.tavern", "daggerfall.location.keep", "daggerfall.location.wealthy-home",
        "daggerfall.location.cult", "daggerfall.location.ruin", "daggerfall.location.poor-home",
        "daggerfall.location.graveyard", "daggerfall.location.coven", "daggerfall.location.ship"
    ];

    /// <summary>
    ///     The dot color of types 0 to 13 as the travel map shows retail FMAP_PAL.COL (the investigation's REPORT section 2,
    ///     its "Shown" column, TestOutput/owner-notes-20261021/daggerfall-markers).
    /// </summary>
    private static readonly (byte R, byte G, byte B)[] ShownColors =
    [
        (223, 178, 178), (190, 138, 138), (154, 105, 105), (166, 101, 69), (215, 117, 36), (178, 207, 255),
        (125, 81, 89), (190, 85, 24), (195, 134, 101), (69, 125, 195), (170, 48, 12), (142, 85, 52), (146, 12, 4),
        (12, 12, 12)
    ];

    /// <summary>
    ///     Daggerfall Unity's dot indices for types 0 to 13 (DaggerfallTravelMapWindow.cs, MIT, read for orientation by the
    ///     investigation's verifier, verify/v14_colors.py), the near miss.
    /// </summary>
    private static readonly byte[] UnityIndices = [33, 35, 37, 53, 237, 96, 39, 240, 51, 101, 243, 55, 246, 0];

    /// <summary>
    ///     The catalog lists the world, the 62 regions (the 17 empty ones with no children), the 15,251 locations (each a
    ///     child of its region, opening the world map), their 15,251 exteriors (each its location's first child; all but the
    ///     two width-0 taverns with both views), the 4,232 dungeons (each a child of its location, with both views) and the
    ///     15,251 wildernesses (each its location's last child, with both views: the install holds WOODS.WLD and REGFLAT.BIN):
    ///     50,048 entries; Daggerfall's and Wrothgarian Mountains' counts match the census.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryRetailRegionLocationAndDungeon()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1 + RetailRegions + 3 * RetailLocations + RetailDungeons, catalog.Entries.Count);
        var wildernesses = catalog.Entries.Where(static entry =>
            entry.Id.EndsWith(DaggerfallWorldIds.WildernessSuffix, StringComparison.Ordinal)).ToList();
        Assert.Equal(RetailLocations, wildernesses.Count);
        Assert.All(wildernesses, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D));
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
    ///     The world map places all 15,251 locations, one per map pixel, in their type's category with the census counts,
    ///     counted by the legend category's identity (city to ship, every count distinct, so a category given the wrong type
    ///     fails; near miss: counting by the builder's own ordinal, which any legend order passes); every region entry frames
    ///     all of its locations; the elevation shows over the 1,000 x 500 pixels and the two overlays over 1,001 x 500.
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
        var categories = map.Document.Legend.Categories;
        Assert.Equal(LocationsByType, CategoryIdsByType.Select(id => markers.Count(marker =>
            marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count &&
            categories[marker.CategoryIndex].Id == id)));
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
    ///     The location categories take FMAP_PAL.COL's dot colors as the travel map's DAC shows them: retail FMAP_PAL.COL
    ///     (776 bytes, its SHA-256 the investigation's) gives the investigation's "Shown" color for all 14 types. Near misses,
    ///     computed here from the same file: its stored 8-bit components differ on all 14 types, and Daggerfall Unity's
    ///     indices, shown the travel map's way, differ on 7. The ships, which the game never draws, keep BMT's hue.
    /// </summary>
    [Fact]
    public async Task WorldMap_ColorsEachTypeAsTheTravelMapShowsIt()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(source.InstallRoot, DaggerfallWorldInstall.TravelMapPaletteFileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(DaggerfallWorldInstall.TravelMapPaletteFileName));
        var file = await File.ReadAllBytesAsync(path, token);
        Assert.Equal(FmapPalSha256, Convert.ToHexStringLower(SHA256.HashData(file)));
        var stored = Palette.LoadDaggerfallCol(file);
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        Assert.Null(map.TravelColorsReason);
        var legend = map.Document.Legend;
        int storedDiffers = 0, unityDiffers = 0;
        for (var value = 0; value < ShownColors.Length; value++)
        {
            var type = (DaggerfallLocationType)value;
            var color = Bytes(legend.Categories[DaggerfallWorldLegend.Category(type)].Color);
            Assert.Equal((value, ShownColors[value]), (value, color));
            var index = Assert.NotNull(DaggerfallTravelMapColors.PaletteIndex(type));
            var (red, green, blue, _) = stored.GetEntry(index);
            storedDiffers += (red, green, blue) == color ? 0 : 1;
            unityDiffers += Shown(stored, UnityIndices[value]) == color ? 0 : 1;
        }

        Assert.Equal((14, 7), (storedDiffers, unityDiffers));
        Assert.Equal(DaggerfallWorldLegend.Swatch(185),
            legend.Categories[DaggerfallWorldLegend.Category(DaggerfallLocationType.HomeYourShips)].Color);
    }

    /// <summary>
    ///     The overlays, climate and political, lie one map pixel west of the heightmap
    ///     (<see cref="DaggerfallWorldFrame.OverlayBounds" />): under each of the 15,251 location markers the political
    ///     raster draws POLITIC.PAK's stored column x + 1, the location's own region (region + 128) on 15,248 (near misses on
    ///     the same file: column x, where the former placement drew it, 14,960; column x + 2, 15,009), while the elevation
    ///     raster draws WOODS.WLD's column x, at least 3 high under 15,247 (column x + 1: 15,154). Figures: the map-marker
    ///     investigation's verifier (verify/v18 and v23), reproduced by
    ///     TestOutput/daggerfall-map-colors-20261021/receipts/pak_columns.py.
    /// </summary>
    [Fact]
    public async Task WorldMap_PlacesTheOverlaysOnTheLocationsOwnPixels()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var politicFile = DaggerfallPakFile.Parse(
            await File.ReadAllBytesAsync(Path.Combine(source.InstallRoot, DaggerfallWorldInstall.PoliticFileName), token),
            DaggerfallWorldInstall.PoliticFileName);
        var woodsFile = DaggerfallWoodsFile.Parse(
            await File.ReadAllBytesAsync(Path.Combine(source.InstallRoot, DaggerfallWorldInstall.WoodsFileName), token),
            DaggerfallWorldInstall.WoodsFileName);
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var elevation = Assert.Single(map.Document.Layers[0].Rasters);
        var politic = Assert.Single(map.Document.Layers[2].Rasters);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, politic.Bounds);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, Assert.Single(map.Document.Layers[1].Rasters).Bounds);
        int own = 0, ownAtX = 0, ownAtX2 = 0, land = 0, landAtX1 = 0;
        foreach (var marker in map.Document.Layers[3].Markers)
        {
            Assert.True(DaggerfallWorldLegend.TryDecode(marker.Id, out var region, out _));
            var value = region + 128;
            var (column, row) = ImagePixel(politic, marker.Position);
            own += politicFile[column, row] == value ? 1 : 0;
            ownAtX += politicFile[column - 1, row] == value ? 1 : 0;
            ownAtX2 += politicFile[column + 1, row] == value ? 1 : 0;
            var (x, y) = ImagePixel(elevation, marker.Position);
            land += woodsFile.GetHeight(x, y) >= 3 ? 1 : 0;
            landAtX1 += woodsFile.GetHeight(x + 1, y) >= 3 ? 1 : 0;
        }

        Assert.Equal((15_248, 14_960, 15_009), (own, ownAtX, ownAtX2));
        Assert.Equal((15_247, 15_154), (land, landAtX1));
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

    /// <summary>A straight-alpha color's 8-bit channels, as the map view draws it.</summary>
    private static (byte R, byte G, byte B) Bytes(Vector4 color)
    {
        return ((byte)MathF.Round(color.X * 255), (byte)MathF.Round(color.Y * 255), (byte)MathF.Round(color.Z * 255));
    }

    /// <summary>
    ///     An entry of a COL palette as the travel map shows it, computed here: each stored component shifted right by 2,
    ///     then promoted as <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>.
    /// </summary>
    private static (byte R, byte G, byte B) Shown(Palette stored, int index)
    {
        var (red, green, blue, _) = stored.GetEntry(index);
        return (Promote(red), Promote(green), Promote(blue));

        static byte Promote(byte component)
        {
            var dac = component >> 2;
            return (byte)((dac << 2) | (dac >> 4));
        }
    }

    /// <summary>The image pixel a raster draws over a map point, from its placement.</summary>
    private static (int X, int Y) ImagePixel(MapRaster raster, MapPoint point)
    {
        var bounds = raster.Bounds;
        return ((int)Math.Floor((point.X - bounds.X) * raster.Image.Width / bounds.Width),
            (int)Math.Floor((point.Y - bounds.Y) * raster.Image.Height / bounds.Height));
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
