using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Stormhold and Dawnstar world adapter on the retail JARs and the
///     trees unpacked from them, against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-13, independent BIG-endian Python walks of the JARs,
///         <c>TestOutput/travels-world-adapters-20261013/scratch/travels-world/</c>: <c>out_graph.txt</c>,
///         <c>out_layout.txt</c>, <c>out_retail_pins.json</c>): both games ship the same 222-byte <c>geomin.dat</c>
///         (sha256 8a9aaa5a..., also in the second Stormhold JAR, Dawnstar.jar and both unpacked trees); its 80 links
///         are all reciprocal (40 pairs) and place the 37 maps on an 11 x 11 slot grid with no contradiction and no two
///         slot neighbors unlinked; four arms of nine run from the hub; 36 pairs are passages and four (2 west 30, 3
///         south 11, 12 west 20, 21 north 29) open no doorway; 72 doorways (32 onward, 36 return, 4 hub openings); the
///         layout spans cells (-175, -175) to (210, 210); maps 10, 19, 28 and 37 lie 9 passages from the hub.
///         Stormhold's <c>dungnamesin.dat</c> names all 37 (ASCII apostrophes only); Dawnstar's 37 names are the string
///         list its i.class stores (TestOutput DAWN-NAMES probe, joined SHA-256 8c90fb5a..., <see cref="DawnstarRetailNames" />).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsWorldRetailTests
{
    private const string Layout = "travels/dungeons";
    private static readonly int[] DungeonSlotIds = [1, 2, 10, 11, 19, 20, 28, 29, 37];

    // Dawnstar's town: Confirmed against the game's own generator (run of 2026-11-15): the SHA-256 of the 361 bytes
    // (order 19 x + y) of the specification's 19 rows equals the town digest in the game's own dump. Retained record:
    // docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Dated pointer:
    // TRAVELS-3D/mirror/out-extra-2.txt line 94, 2026-11-15.
    private const string DawnstarHubDigest = "3898ea8df61451968df53f8d9d25826c3bd28f1bb56fd322587f258217682d54";

    // Stormhold's camp: From the written rules (two independent readings and a third derivation). Not compared with the
    // game. The SHA-256 of the specification's 19 rows; dated pointer: TRAVELS-3D/mirror/out-extra-2.txt line 95,
    // 2026-11-15.
    private const string StormholdHubDigest = "b9f0d7d8a8358edfbd6ce72ec1f00aa4700b0ab8baa23acff1d580df0435158c";

    /// <summary>Stormhold's 37 map names, in id order (<c>dungnamesin.dat</c>, the two lines joined).</summary>
    private static readonly string[] StormholdNames =
    [
        "Dungeon Camp", "North Slope", "The Digs", "The Toils", "Grey Rock Bend", "Grey Blade", "Sister's Revenge",
        "Overseer Slope", "Overseer Haven", "Trouble's Warren", "Back Breaker", "Cripple Bend", "Stone Tears",
        "Manor Halls", "Shadow Wing", "Death Wing", "The Tatters", "Blood Rags", "Hopes Forlorn", "Madknife Halls",
        "Madknife Descent", "Sanity's End", "Dignity's Tomb", "Bloody Streak", "The Stains", "Squires' Fall",
        "Nobles' Stand", "Ladies' Fall", "Charred Walls", "Charnel House", "The Ashes", "Acolyte's Plea", "Priest Hole",
        "Last Rites", "Stormhold Refuge", "All's Lost", "Varus' Victory"
    ];

    /// <summary>Retail map details from the census (<c>out_retail_pins.json</c>), Stormhold's.</summary>
    private static readonly (int Id, string Detail)[] StormholdDetails =
    [
        (1, "map 1, the hub, 19 x 19 cells, slot (0, 0), openings north to 2, east to 11, south to 20, west to 29, " +
            "SGEO 0x40080000"),
        (2, "map 2, 35 x 35 cells, slot (0, -1), onward east to 3, return south to 1, 1 step from the hub, " +
            "SGEO 0x40080001"),
        (10, "map 10, 35 x 35 cells, slot (4, -5), no onward doorway, return south to 9, 9 steps from the hub, " +
             "SGEO 0x40080009"),
        (19, "map 19, 35 x 35 cells, slot (5, 4), no onward doorway, return west to 18, 9 steps from the hub, " +
             "SGEO 0x40080012"),
        (20, "map 20, 35 x 35 cells, slot (0, 1), onward west to 21, return north to 1, 1 step from the hub, " +
             "SGEO 0x40080013"),
        (28, "map 28, 35 x 35 cells, slot (-4, 5), no onward doorway, return north to 27, 9 steps from the hub, " +
             "SGEO 0x4008001B"),
        (29, "map 29, 35 x 35 cells, slot (-1, 0), onward north to 30, return east to 1, 1 step from the hub, " +
             "SGEO 0x4008001C"),
        (37, "map 37, 35 x 35 cells, slot (-5, -4), no onward doorway, return east to 36, 9 steps from the hub, " +
             "SGEO 0x40080024")
    ];

    /// <summary>
    ///     Stormhold, from both v1.0.10 JARs and the unpacked tree: the layout (2D) and the 37 maps (2D and 3D),
    ///     each labeled
    ///     with its <c>dungnamesin.dat</c> name; the layout's detail and frame, and eight maps' details from the
    ///     census.
    /// </summary>
    [Fact]
    public async Task Stormhold_ListsItsNamedMaps()
    {
        foreach (var root in StormholdRoots())
        {
            await using var source = TravelsWorldDocumentSource.OpenStormhold(root, 0);
            var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

            Assert.Equal(38, catalog.Entries.Count);
            Assert.Equal(WorldCapabilities.Map2D, Entry(catalog, Layout).Capabilities);
            Assert.All(catalog.GetChildren(Layout), static entry =>
                Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));
            Assert.Equal(StormholdNames, catalog.GetChildren(Layout).Select(static entry => entry.Label));
            var layout = Entry(catalog, Layout);
            Assert.Equal(
                "geomin.dat: 37 maps (the hub and 36 dungeons), 40 links (36 passages), 11 x 11 slots, names from " +
                "dungnamesin.dat, floor plans, monsters, chests and people generated from the game's rules",
                layout.Detail);
            Assert.Equal(new MapRectangle(-175, -175, 385, 385), layout.DefaultFrame);
            foreach (var (id, detail) in StormholdDetails)
            {
                Assert.Equal(detail, Entry(catalog, MapId(id)).Detail);
            }
        }
    }

    /// <summary>
    ///     Dawnstar, from its JAR (the graph read out of <c>datfiles.lmp</c>) and the unpacked tree: the same layout,
    ///     its maps named from the list its i.class stores (<see cref="DawnstarRetailNames" />), its FormIDs DGEO's.
    /// </summary>
    [Fact]
    public async Task Dawnstar_ListsTheSameLayout_Named()
    {
        foreach (var root in DawnstarRoots())
        {
            await using var source = TravelsWorldDocumentSource.OpenDawnstar(root, 0);
            var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

            Assert.Equal(38, catalog.Entries.Count);
            Assert.Equal(WorldCapabilities.Map2D, Entry(catalog, Layout).Capabilities);
            Assert.All(catalog.GetChildren(Layout), static entry =>
                Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));
            Assert.Equal<string>(DawnstarRetailNames.Names, catalog.GetChildren(Layout).Select(static entry => entry.Label));
            Assert.Equal(
                "geomin.dat: 37 maps (the hub and 36 dungeons), 40 links (36 passages), 11 x 11 slots, names from " +
                "i.class (compiled into the MIDlet), floor plans, monsters, chests and people generated from the game's " +
                "rules", Entry(catalog, Layout).Detail);
            foreach (var (id, detail) in StormholdDetails)
            {
                Assert.Equal(detail.Replace("SGEO 0x40", "DGEO 0x44", StringComparison.Ordinal),
                    Entry(catalog, MapId(id)).Detail);
            }
        }
    }

    /// <summary>
    ///     The layout, from the census: slots of the hub and the arms' first and last maps, the four links no doorway
    ///     opens, 36 passages, 72 doorways by kind, the bounds, and the farthest maps.
    /// </summary>
    [Fact]
    public async Task Layout_PlacesTheFourArms()
    {
        await using var source = OpenStormholdJar();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(Layout, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var layout = await LayoutAsync(source);

        Assert.True(layout.IsPlaced);
        Assert.All(layout.Links, static link => Assert.True(link.Reciprocal));
        Assert.Equal(40, layout.Links.Count);
        Assert.Equal(36, layout.Links.Count(static link => link.Kind == TravelsLinkKind.Passage));
        Assert.Equal(
        [
            (2, TravelsEdge.West, 30), (3, TravelsEdge.South, 11), (12, TravelsEdge.West, 20),
            (21, TravelsEdge.North, 29)
        ], layout.Links.Where(static link => link.Kind == TravelsLinkKind.NoDoorway)
            .Select(static link => (link.FromId, link.Edge, link.ToId)));
        Assert.DoesNotContain(layout.Links, static link => link.Kind == TravelsLinkKind.OneSided);
        Assert.Equal((72, 32, 36, 4), (layout.Doorways.Count,
            layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.Onward),
            layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.Return),
            layout.Doorways.Count(static doorway => doorway.Kind == TravelsDoorwayKind.HubOpening)));
        Assert.Equal(
            [
                (1, 0, 0), (2, 0, -1), (10, 4, -5), (11, 1, 0), (19, 5, 4), (20, 0, 1), (28, -4, 5), (29, -1, 0),
                (37, -5, -4)
            ],
            DungeonSlotIds
                .Select(id => (id, layout.Map(id)!.SlotX, layout.Map(id)!.SlotY)));
        Assert.Equal([10, 19, 28, 37], Enumerable.Range(1, 37).Where(id => layout.StepsFromHub(id) == 9));
        Assert.Equal(9, Enumerable.Range(1, 37).Max(id => layout.StepsFromHub(id) ?? -1));

        Assert.Equal(new MapRectangle(-175, -175, 385, 385), map.Document.Bounds);
        // 72 doorways and 37 maps, then the objects: 36 dungeons x 15 monsters (Stormhold keeps every monster record),
        // 36 x 5 chests and the camp's 6 people (design 2.7).
        Assert.Equal(72 + 37 + 540 + 180 + 6, map.Document.Domain.TargetCount);
        Assert.Equal(37, Layer(map.Document, TravelsWorldMapBuilder.FootprintsLayerId).Shapes.Count);
        Assert.Equal(36, Layer(map.Document, TravelsWorldMapBuilder.PassagesLayerId).Shapes.Count);
        Assert.Equal(4, Layer(map.Document, TravelsWorldMapBuilder.UnopenedLinksLayerId).Shapes.Count);
    }

    /// <summary>
    ///     The floor plans of each retail JAR are the game's grids: 37 pictures, every map generated, the 36 dungeons'
    ///     digests those of <see cref="TravelsWallGeneratorRetailTests" />, the hub's the specification's rows, the
    ///     label the full one, the target count 109 and the objects: 835 Stormhold (540 monsters, 180 chests, 6
    ///     people), 838 Dawnstar (540 monsters, 180 chests, 5 town people, 4 champions). Control: the wrong profile for
    ///     a JAR; a refused retail map.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FloorPlans_AreTheGamesGrids(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        var token = TestContext.Current.CancellationToken;
        await using var source = dawnstar
            ? TravelsWorldDocumentSource.OpenDawnstar(jar, 0)
            : TravelsWorldDocumentSource.OpenStormhold(jar, 0);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(Layout, out var layout));
        var result = await source.Source.LoadMapAsync(layout, token);
        Assert.NotNull(result);
        var digests = dawnstar
            ? TravelsWallGeneratorRetailTests.DawnstarDigests
            : TravelsWallGeneratorRetailTests.StormholdDigests;
        var plans = Layer(result.Document, TravelsWorldMapBuilder.InteriorLayerId);

        Assert.Equal(37, plans.Rasters.Count);
        Assert.Equal(TravelsWorldMapBuilder.InteriorLabel, plans.Label);
        Assert.Equal(37, result.Interiors.GeneratedCount);
        for (var id = 2; id <= 37; id++)
        {
            var grid = result.Interiors.Map(id).Grid;
            Assert.NotNull(grid);
            Assert.Equal(digests[id - 2], grid.Sha256);
        }

        var hub = result.Interiors.Map(1).Grid;
        Assert.NotNull(hub);
        Assert.Equal(dawnstar ? DawnstarHubDigest : StormholdHubDigest, hub.Sha256);
        // Dawnstar's 540 monster records and 180 chest records are the game's own generator run's
        // (TRAVELS-3D/spec/README.md line 30); Stormhold keeps 36 x 15 monsters and has 36 x 5 chests (design 2.7).
        Assert.Equal(dawnstar ? 109 + 540 + 180 + 5 + 4 : 109 + 540 + 180 + 6, result.Document.Domain.TargetCount);
    }

    /// <summary>
    ///     The labels and FormIDs are the records': Stormhold's record source over the same JAR builds 37 SGEO records
    ///     whose full names are the labels and whose FormIDs the details carry.
    /// </summary>
    [Fact]
    public async Task Stormhold_AgreesWithItsRecords()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        var records = new RecordCollection();
        using (var files = GameFileSystem.OpenArchive(jar))
        {
            StormholdRecordSource.Populate(files, records, TestContext.Current.CancellationToken);
        }

        await using var source = TravelsWorldDocumentSource.OpenStormhold(jar, 0);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var dungeons = records.GenericRecords.Where(static candidate =>
            candidate.RecordType == StormholdRecordSource.DungeonRecordType).ToList();
        Assert.Equal(37, dungeons.Count);
        for (var id = 1; id <= 37; id++)
        {
            var formId = TravelsWorldGame.Stormhold.DungeonFormId(id);
            var dungeon = Assert.Single(dungeons, candidate => candidate.FormId == formId);
            var entry = Entry(catalog, MapId(id));
            Assert.Equal(dungeon.FullName, entry.Label);
            Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $", SGEO 0x{formId:X8}"), entry.Detail,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The labels and FormIDs are the records': Dawnstar's record source over the same JAR builds 37 DGEO records
    ///     whose full names are the measured names (<see cref="DawnstarRetailNames" />) and the labels, and whose
    ///     FormIDs the details carry.
    /// </summary>
    [Fact]
    public async Task Dawnstar_AgreesWithItsRecords()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        var records = new RecordCollection();
        using (var files = GameFileSystem.OpenArchive(jar))
        {
            DawnstarRecordSource.Populate(files, records, TestContext.Current.CancellationToken);
        }

        await using var source = TravelsWorldDocumentSource.OpenDawnstar(jar, 0);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var dungeons = records.GenericRecords.Where(static candidate =>
            candidate.RecordType == DawnstarRecordSource.DungeonRecordType).ToList();
        Assert.Equal(37, dungeons.Count);
        for (var id = 1; id <= 37; id++)
        {
            var formId = TravelsWorldGame.Dawnstar.DungeonFormId(id);
            var dungeon = Assert.Single(dungeons, candidate => candidate.FormId == formId);
            var entry = Entry(catalog, MapId(id));
            Assert.Equal(DawnstarRetailNames.Names[id - 1], dungeon.FullName);
            Assert.Equal(dungeon.FullName, entry.Label);
            Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $", DGEO 0x{formId:X8}"), entry.Detail,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The inspection of map 2, North Slope, from the census: its name lines, its slot, its sealed west edge (map
    ///     30, Charnel House, which no doorway opens) and its record.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesNorthSlope()
    {
        await using var source = OpenStormholdJar();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(MapId(2), out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.NotNull(map.Describe);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget((1UL << 56) | 2, out var target));

        var details = map.Describe(target);

        Assert.Equal("North Slope", details.DisplayName);
        Assert.Contains(Property("Name", "North Slope (dungnamesin.dat lines \"North\" and \"Slope\")"),
            details.Properties);
        Assert.Contains(Property("Layout position", "slot (0, -1); cells x 0 to 34, y -35 to -1"), details.Properties);
        Assert.Contains(Property("Beyond the west edge", "30 (Charnel House), neither map opens the shared edge"),
            details.Properties);
        Assert.Contains(Property("Onward doorway", "east edge (code 2), to 3 (The Digs)"), details.Properties);
        Assert.Contains(Property("Record", "SGEO 0x40080001"), details.Properties);
    }

    /// <summary>
    ///     The inspection of Dawnstar's map 2, North Creek: its name and the class it comes from, its sealed west edge (map
    ///     30, Glacier Run 2: geomin.dat is Stormhold's, whose test pins the same edge), its onward doorway to map 3 by
    ///     name, and its record.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesNorthCreek()
    {
        await using var source = OpenDawnstarJar();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(MapId(2), out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.NotNull(map.Describe);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget((1UL << 56) | 2, out var target));

        var details = map.Describe(target);

        Assert.Equal("North Creek", details.DisplayName);
        Assert.Contains(Property("Name", "North Creek (i.class: name 2 of the 37 compiled into the MIDlet)"),
            details.Properties);
        Assert.Contains(Property("Beyond the west edge", "30 (Glacier Run 2), neither map opens the shared edge"),
            details.Properties);
        Assert.Contains(Property("Onward doorway", "east edge (code 2), to 3 (North Creek 2)"), details.Properties);
        Assert.Contains(Property("Record", "DGEO 0x44080001"), details.Properties);
    }

    /// <summary>
    ///     Explore's own path reaches the source for both JARs: <c>AssetBrowseSession.TryOpenGameArchive</c> names each
    ///     JAR's game, the registry's source offers 3D views (its layout entry none), lists the 38 entries and
    ///     opens the layout from a
    ///     browsed <c>geomin.dat</c>.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensBothJarsThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        foreach (var (jar, game) in new[]
                 {
                     (RealAssetPaths.Travels.StormholdJar(), BethesdaGame.Stormhold),
                     (RealAssetPaths.Travels.DawnstarJar(), BethesdaGame.Dawnstar)
                 })
        {
            Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: " + game));
            using var session = AssetBrowseSession.TryOpenGameArchive(jar);
            Assert.NotNull(session);
            Assert.Equal(game, session.Profile?.Game);

            await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
            Assert.NotNull(source);
            Assert.True(source.OffersScenes);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.Equal(38, catalog.Entries.Count);
            Assert.True(catalog.TryGetEntry(source.EntryForAsset("geomin.dat")!, out var layout));
            var map = await source.LoadMapAsync(layout, token);
            Assert.NotNull(map);
            Assert.Null(await source.LoadSceneAsync(layout, token));
        }
    }

    /// <summary>The layout a source loaded, through its catalog result.</summary>
    private static async Task<TravelsDungeonLayout> LayoutAsync(TravelsWorldDocumentSource source)
    {
        var result = await source.Source.LoadCatalogResultAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(result.Layout);
        return result.Layout;
    }

    /// <summary>Both Stormhold JARs and the unpacked tree, each that is staged; skips when none is.</summary>
    private static List<string> StormholdRoots()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var roots = new[]
        {
            RealAssetPaths.Travels.StormholdJar(), RealAssetPaths.Travels.StormholdAlternateJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(roots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return roots;
    }

    /// <summary>The Dawnstar JAR and the unpacked tree, each that is staged; skips when neither is.</summary>
    private static List<string> DawnstarRoots()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var roots = new[]
        {
            RealAssetPaths.Travels.DawnstarJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(roots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        return roots;
    }

    private static TravelsWorldDocumentSource OpenStormholdJar()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return TravelsWorldDocumentSource.OpenStormhold(jar, 0);
    }

    private static TravelsWorldDocumentSource OpenDawnstarJar()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        return TravelsWorldDocumentSource.OpenDawnstar(jar, 0);
    }

    private static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
