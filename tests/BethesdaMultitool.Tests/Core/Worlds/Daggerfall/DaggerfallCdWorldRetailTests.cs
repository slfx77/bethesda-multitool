using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Explore &gt; Maps opens the Daggerfall 1.0 CD (the staged build's
///     <c>DAGGER</c>, else Steam's <c>DF\DFCD\DAGGER</c>, the same press) from its own MAPS.BSA, and draws its dungeons
///     with the models its ARENA2 keeps only inside PACKED.DAT.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 outside the app (TestOutput/matrix-plan-20261116/DF10-MAPS-TEST: maps_census.py,
///     maps_diff.py, maps_names.py and name_counts.py read the BSA's directory and its MAPNAMES records in Python). The
///     CD's MAPS.BSA (MD5 9e0ae9ac...) is the size of Steam's (7121927d...) and holds the same 248 records, 62 regions
///     (17 empty), 15,251 locations and 4,232 dungeons; BLOCKS.BSA, WOODS.WLD, CLIMATE.PAK, POLITIC.PAK and MONSTER.BSA
///     are MD5-identical to Steam's. Only eight location names differ, in MAPNAMES and the name copy in MAPPITEM: where
///     the CD names six taverns and an inn and calls a place Longtale, Steam's 1.07 file reads Hal's Tavern (six
///     times), Chris's Inn and Longtale Heights, names the CD never uses. A catalog that reads Steam's file, or any
///     MAPS.BSA but the CD's, fails the names. Privateer's Hold's figures are the Steam source's
///     (DaggerfallWorldRetailTests): its blocks are BLOCKS.BSA's and its models ARCH3D.BSA's, which the CD's PACKED.DAT
///     holds md5-identical to Steam's loose copy (DaggerfallPackedRetailTests).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallCdWorldRetailTests
{
    private const int Regions = 62;
    private const int Locations = 15_251;
    private const int Dungeons = 4_232;
    private const string PrivateersHold = "daggerfall/location/17/179";

    /// <summary>The CD's names of the eight locations its MAPS.BSA names differently from Steam's.</summary>
    private static readonly (int Region, int Index, string Name)[] CdNames =
    [
        (1, 627, "The Lynx and Porcupine Tavern"),
        (1, 739, "The Rusty Hedgehog Hostel"),
        (16, 827, "The Flying Goat Hostel"),
        (17, 736, "Longtale"),
        (23, 832, "The Rusty Skull Tavern"),
        (50, 141, "The Dwarf and Fairy Pub"),
        (51, 613, "The Lucky Rascal Pub"),
        (52, 92, "The Mole and Woodchuck Tavern")
    ];

    /// <summary>Steam's names for those locations, which the CD's MAPS.BSA never holds.</summary>
    private static readonly string[] SteamOnlyNames = ["Hal's Tavern", "Chris's Inn", "Longtale Heights"];

    /// <summary>
    ///     Explore's own path (<c>AssetBrowseSession.TryOpenGameRoot</c> over the CD's DAGGER, then the classic world
    ///     registry) lists the world, every region, location, exterior, dungeon and wilderness of the CD's MAPS.BSA,
    ///     the eight locations under the CD's own names and none under Steam's; a renamed location's exterior opens its
    ///     top view, and Privateer's Hold its dungeon map and scene.
    /// </summary>
    /// <returns>A task that completes when the catalog and the maps were checked.</returns>
    [Fact]
    public async Task ExploreMaps_ListsTheCdsOwnLocations_AndOpensTheirViews()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        var root = Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(arena2)))!.FullName;
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: token);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.True(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(1 + Regions + 3 * Locations + Dungeons, catalog.Entries.Count);
        foreach (var (region, index, name) in CdNames)
        {
            Assert.True(catalog.TryGetEntry(DaggerfallWorldIds.Location(region, index), out var location));
            Assert.Equal(name, location.Label);
        }

        Assert.DoesNotContain(catalog.Entries,
            static entry => SteamOnlyNames.Contains(entry.Label, StringComparer.Ordinal));
        Assert.True(catalog.TryGetEntry(PrivateersHold, out var hold));
        Assert.Equal("Privateer's Hold", hold.Label);

        Assert.True(catalog.TryGetEntry(DaggerfallWorldIds.Exterior(17, 736), out var longtale));
        Assert.True(longtale.HasMap2D && longtale.HasScene3D);
        Assert.NotNull(await source.LoadMapAsync(longtale, token));
        Assert.True(catalog.TryGetEntry(PrivateersHold + DaggerfallWorldIds.DungeonSuffix, out var dungeon));
        Assert.NotNull(await source.LoadMapAsync(dungeon, token));
        Assert.NotNull(await source.LoadSceneAsync(dungeon, token));
    }

    /// <summary>
    ///     Privateer's Hold on the CD: its map holds Steam's five blocks and 359 models, its scene's model places all
    ///     365 models (ARCH3D.BSA's, read out of PACKED.DAT) and its 130 flats.
    /// </summary>
    /// <returns>A task that completes when the dungeon was checked.</returns>
    [Fact]
    public async Task PrivateersHold_DrawsItsModelsFromPackedDat()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        Assert.False(File.Exists(Path.Combine(arena2, "ARCH3D.BSA")));
        Assert.True(File.Exists(Path.Combine(arena2, "PACKED.DAT")));
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(PrivateersHold + DaggerfallWorldIds.DungeonSuffix, out var entry));
        Assert.Equal("Privateer's Hold: Human stronghold, 5 RDB blocks, start S0000999.RDB", entry.Detail);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(5, markers.Count(static marker => marker.CategoryIndex is DaggerfallDungeonLegend.Block
            or DaggerfallDungeonLegend.StartBlock));
        Assert.Equal(359, markers.Count(static marker => marker.CategoryIndex == DaggerfallDungeonLegend.Model));
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.Equal(365, model.Nodes.Count(static node => IsPlacement(node.Name, "/object:")));
        Assert.Equal(130, model.Nodes.Count(static node => IsPlacement(node.Name, "/flat:")));
    }

    /// <summary>
    ///     Whether a node name is a dungeon placement root of the given kind: <c>block:N/object:K</c> or
    ///     <c>/flat:K</c>.
    /// </summary>
    private static bool IsPlacement(string name, string kind)
    {
        return name.StartsWith("block:", StringComparison.Ordinal) && name.Contains(kind, StringComparison.Ordinal) &&
               name.IndexOf('/', StringComparison.Ordinal) == name.LastIndexOf('/');
    }
}
