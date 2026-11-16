using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Fallout world adapter on retail data. Content is pinned on the original
///     Interplay CDs staged under <c>Sample/Builds</c>, the corpus's vanilla references; the Steam installs carry the
///     high-resolution patch and are checked for structure only.
/// </summary>
/// <remarks>
///     <para>
///         The figures were measured outside the C# code (2026-10-08, independent Python walks of the DATs through a mount
///         in the profiles' precedence, applying the adapter's documented rules:
///         <c>TestOutput/fallout-world-adapter-20261008/receipts/retail_pins.json</c> and <c>map_census_full.json</c>).
///         Fallout 1 (1997 CD): 72 maps, 148 entries (76 elevation children), 19 groups, the automap names of MAP.MSG in
///         its map order and "Other maps" holding HUBMIS1 (map 65, which MAP.MSG gives no automap name) and the six maps
///         it does not name. Fallout 2 (1998 CD): 155 maps, 267 entries (112 children), 42 groups from CITY.TXT (Random
///         first, holding map 0), the nine maps MAPS.TXT does not name last.
///     </para>
///     <para>
///         Documents: HALLDED elevation 0 (Sewers), the player's: 1 start, 18 exit grids (the first to WATRSHD elevation
///         0), 21 critters, 1 item, 150 scenery, 1,066 walls, 501 other objects, 7,948 drawn tiles. ARCAVES elevation 0:
///         1 start, 31 exit grids (the first to ARCAVES elevation 1), 10 critters, 2 items, 157 scenery, 1,145 walls, 497
///         other, 4,595 tiles. NewR1a elevation 1 (its default, flags 0x2): no start, no exit grid, 11 critters, 5 items,
///         145 scenery, 290 walls, 2,587 tiles.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutWorldRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";

    private static readonly string[] Fallout1Groups =
    [
        "Desert", "Necropolis", "Vault 13", "Vault 15", "Junktown", "Brotherhood", "Shady Sands", "Cathedral",
        "City Ruins", "Coast", "Raiders", "Glow", "Boneyard", "Military Base", "Hub", "Military", "Mountains",
        "Viper Camp", "Other maps"
    ];

    private static readonly string[] Fallout1Other =
    [
        "fallout/map/hubmis1", "fallout/map/caravan", "fallout/map/junkdemo", "fallout/map/templat1",
        "fallout/map/zdesert1", "fallout/map/zdesert2", "fallout/map/zdesert3"
    ];

    private static readonly string[] Fallout2FirstGroups = ["Random", "Arroyo", "Den", "Klamath", "Klamath Toxic Caves"];

    private static readonly string[] HallDedElevations = ["Elevation 0: Sewers", "Elevation 1: Hall"];

    private static readonly string[] ArroyoCavesElevations =
        ["Elevation 0: Temple: Foyer", "Elevation 1: Temple: Hallway", "Elevation 2: Temple: Inner Sanctum"];

    /// <summary>Markers by legend category (start, exit, critter, item, scenery, wall, other) of HALLDED elevation 0.</summary>
    private static readonly int[] HallDedSewers = [1, 18, 21, 1, 150, 1_066, 501];

    /// <summary>The same for ARCAVES elevation 0.</summary>
    private static readonly int[] ArroyoCavesFoyer = [1, 31, 10, 2, 157, 1_145, 497];

    /// <summary>The same for NewR1a elevation 1.</summary>
    private static readonly int[] NewRenoOneA = [0, 0, 11, 5, 145, 290, 0];

    private static readonly string[] Fallout2Other =
    [
        "fallout/map/arvill2", "fallout/map/bhrndmtn", "fallout/map/coast12", "fallout/map/cowbomb",
        "fallout/map/desrt13", "fallout/map/newr1a", "fallout/map/newr2a", "fallout/map/v13_orig",
        "fallout/map/v15_orig"
    ];

    /// <summary>
    ///     The 1997 CD's catalog is the census: 72 maps and their elevations, MAP.MSG's automap names as groups in its map
    ///     order, HALLDED under Necropolis with its two named elevations, and nothing offers a scene.
    /// </summary>
    [Fact]
    public async Task Fallout1Cd_CatalogMatchesTheCensus()
    {
        await using var source = OpenCd(BethesdaGame.Fallout1, Fallout1Cd);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(148, catalog.Entries.Count);
        Assert.Equal(72, catalog.Entries.Count(static entry => entry.ParentId is null));
        Assert.Equal(Fallout1Groups, catalog.RootGroups.Select(static group => group.Label));
        Assert.Equal(Fallout1Other, catalog.GetEntries(FalloutWorldIds.OtherGroup).Select(static entry => entry.Id)
            .Where(static id => !id.Contains("/elevation/", StringComparison.Ordinal)));
        Assert.All(catalog.Entries, static entry => Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities));

        Assert.True(catalog.TryGetEntry("fallout/map/hallded", out var hallded));
        Assert.Equal("HALLDED", hallded.Label);
        Assert.Equal("fallout.area/necropolis", hallded.GroupId);
        Assert.Equal("HALLDED.MAP, MASTER.DAT, map 3 in MAP.MSG, elevations 0, 1, opens elevation 0", hallded.Detail);
        var children = catalog.GetChildren(hallded.Id);
        Assert.Equal(HallDedElevations, children.Select(static entry => entry.Label));
        Assert.Equal("floor tiles 7948, roof tiles 0, the player starts here", children[0].Detail);
        Assert.Equal("floor tiles 8542, roof tiles 1033", children[1].Detail);
    }

    /// <summary>
    ///     The 1998 CD's catalog is the census: 155 maps and their elevations in CITY.TXT's areas, desert2 under Random
    ///     with the three areas that also name it, ARCAVES "Arroyo Caves" with its three temple elevations, NewR1a opening
    ///     elevation 1.
    /// </summary>
    [Fact]
    public async Task Fallout2Cd_CatalogMatchesTheCensus()
    {
        await using var source = OpenCd(BethesdaGame.Fallout2, Fallout2Cd);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(267, catalog.Entries.Count);
        Assert.Equal(155, catalog.Entries.Count(static entry => entry.ParentId is null));
        Assert.Equal(42, catalog.RootGroups.Count);
        Assert.Equal(Fallout2FirstGroups, catalog.RootGroups.Take(5).Select(static group => group.Label));
        Assert.Equal(FalloutWorldCatalogBuilder.OtherGroupLabel, catalog.RootGroups[^1].Label);
        Assert.Equal(Fallout2Other, catalog.GetEntries(FalloutWorldIds.OtherGroup).Select(static entry => entry.Id)
            .Where(static id => !id.Contains("/elevation/", StringComparison.Ordinal)));

        Assert.True(catalog.TryGetEntry("fallout/map/desert2", out var desert2));
        Assert.Equal("Desert Encounter 2", desert2.Label);
        Assert.Equal("fallout.area/random", desert2.GroupId);
        Assert.Equal("DESERT2.MAP, MASTER.DAT, map 1 in MAPS.TXT, also named by abbey, Primitive Tribe, EPA, " +
                     "elevations 0, opens elevation 0", desert2.Detail);
        Assert.True(catalog.TryGetEntry("fallout/map/arcaves", out var arcaves));
        Assert.Equal("Arroyo Caves", arcaves.Label);
        Assert.Equal(ArroyoCavesElevations, catalog.GetChildren(arcaves.Id).Select(static entry => entry.Label));
        Assert.True(catalog.TryGetEntry("fallout/map/newr1a", out var newR1A));
        Assert.Equal("NewR1a.map, MASTER.DAT, elevations 1, 2, opens elevation 1", newR1A.Detail);
    }

    /// <summary>HALLDED's default elevation, the Sewers, carries the census markers and tiles (see the type remarks).</summary>
    [Fact]
    public async Task Fallout1Cd_HallDedSewers_MatchesTheCensus()
    {
        await using var source = OpenCd(BethesdaGame.Fallout1, Fallout1Cd);
        var map = await LoadAsync(source, "fallout/map/hallded");

        AssertCensus(map, HallDedSewers, 7_948);
        Assert.Equal("Exit to WATRSHD, elevation 0", Layer(map, FalloutWorldMapBuilder.ExitsLayerId).Markers[0].Label);
    }

    /// <summary>
    ///     ARCAVES' Temple: Foyer and NewR1a's elevation 1 (its first stored grid, the header starting the player on the
    ///     absent elevation 0) carry the census markers and tiles.
    /// </summary>
    [Fact]
    public async Task Fallout2Cd_ArroyoCavesAndNewR1a_MatchTheCensus()
    {
        await using var source = OpenCd(BethesdaGame.Fallout2, Fallout2Cd);
        var arcaves = await LoadAsync(source, "fallout/map/arcaves");
        var newR1A = await LoadAsync(source, "fallout/map/newr1a");

        AssertCensus(arcaves, ArroyoCavesFoyer, 4_595);
        Assert.Equal("Exit to ARCAVES, elevation 1",
            Layer(arcaves, FalloutWorldMapBuilder.ExitsLayerId).Markers[0].Label);
        Assert.Equal(1, newR1A.Content.Elevation);
        AssertCensus(newR1A, NewRenoOneA, 2_587);
    }

    /// <summary>
    ///     Explore's own path reaches each Steam install (structure only: these installs carry the high-resolution patch):
    ///     the session names the game, the registry's source offers no scenes, every map lists with a 2D view or a reason,
    ///     every child sits under its map in its map's group, a browsed map opens its entry, and that map's default
    ///     elevation builds its four pictures within the raster budget in the game's frame.
    /// </summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="browsed">A map file the install holds, as Explore's Assets would name it.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout1, @"MAPS\HALLDED.MAP")]
    [InlineData(BethesdaGame.Fallout2, @"maps\arcaves.map")]
    public async Task SteamInstall_ThroughExplore_IsStructurallySound(BethesdaGame game, string browsed)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = game == BethesdaGame.Fallout1 ? RealAssetPaths.Classics.Fallout1() : RealAssetPaths.Classics.Fallout2();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(game.ToString()));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(game, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.False(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.NotEmpty(catalog.Entries);
        Assert.All(catalog.Entries, candidate =>
        {
            Assert.False(candidate.HasScene3D, candidate.Id);
            Assert.True(candidate.HasMap2D || candidate.UnavailableReason is not null, candidate.Id);
            if (candidate.ParentId is { } parentId)
            {
                Assert.True(catalog.TryGetEntry(parentId, out var parent), candidate.Id);
                Assert.Equal(parent.GroupId, candidate.GroupId);
            }
        });
        Assert.True(catalog.TryGetEntry(source.EntryForAsset(browsed)!, out var opened));
        var map = await source.LoadMapAsync(opened, token);
        Assert.NotNull(map);
        Assert.Equal(FalloutWorldFrame.Units, map.Document.Coordinates.Units);
        var rasters = map.Document.Layers.SelectMany(static layer => layer.Rasters).ToList();
        Assert.Equal(4, rasters.Count);
        Assert.All(rasters, static raster =>
        {
            Assert.InRange(raster.Image.Width, 1, 4_096);
            Assert.InRange(raster.Image.Height, 1, 4_096);
        });
        Assert.InRange(rasters.Sum(static raster => (long)raster.Image.Pixels.Length), 1, MapLimits.MaximumRasterBytes);
        Assert.NotNull(map.ResolveInspection());
    }

    /// <summary>
    ///     Each original CD is a detected install: Explore's own path opens it as its game (the executable the CD
    ///     stores uninstalled under PROGRAM is the marker), the world adapter it reaches lists the census the CD tests
    ///     above pin through <see cref="FalloutWorldSource.Open" />, and the records load as the game's, prototypes
    ///     included. The CDs' prototype counts are not independently known, so only their presence is pinned. Near
    ///     miss: today's detection, which opens no session for either CD.
    /// </summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="build">The CD's build folder under Sample.</param>
    /// <param name="maps">The census's maps (root entries).</param>
    /// <param name="entries">The census's entries, elevation children included.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout1, Fallout1Cd, 72, 148)]
    [InlineData(BethesdaGame.Fallout2, Fallout2Cd, 155, 267)]
    public async Task Cd_ThroughExplore_IsDetectedAndListsTheCensus(BethesdaGame game, string build, int maps,
        int entries)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(game, session.Profile?.Game);

        await using (var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1))
        {
            Assert.NotNull(source);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.Equal(entries, catalog.Entries.Count);
            Assert.Equal(maps, catalog.Entries.Count(static entry => entry.ParentId is null));
        }

        var result = await ClassicGameAnalyzer.LoadAsync(root, token);
        var records = result.Records.GenericRecords;
        Assert.Equal(game, result.Records.Game);
        Assert.Contains(records, static record => record.RecordType == FalloutRecordSource.PrototypeRecordType);
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());
        var prototypes = records.Count(static record => record.RecordType == FalloutRecordSource.PrototypeRecordType);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"measured: {prototypes} FPRO"));
    }

    private static void AssertCensus(FalloutWorldMapResult map, int[] categories, int cells)
    {
        var counts = new int[FalloutWorldLegend.Legend.Categories.Count];
        foreach (var marker in map.Document.Layers.SelectMany(static layer => layer.Markers))
        {
            counts[marker.CategoryIndex]++;
        }

        Assert.Equal(categories, counts);
        Assert.Equal(cells, map.Cells.Count);
        Assert.DoesNotContain(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => (marker.Flags & MapMarkerStates.Disabled) != 0);
        Assert.Null(map.Content.ObjectsNote);
    }

    private static MapLayer Layer(FalloutWorldMapResult map, string id)
    {
        return map.Document.Layers.Single(layer => layer.Id == id);
    }

    private static async Task<FalloutWorldMapResult> LoadAsync(FalloutWorldSource source, string id)
    {
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return map;
    }

    private static FalloutWorldSource OpenCd(BethesdaGame game, string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        return FalloutWorldSource.Open(game, root);
    }
}
