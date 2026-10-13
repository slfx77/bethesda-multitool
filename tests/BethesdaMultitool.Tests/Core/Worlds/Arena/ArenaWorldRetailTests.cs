using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Arena world adapter on the retail install, against figures measured
///     outside it.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-07, an independent Python walk of GLOBAL.BSA and the data folder, loose files shadowing
///         archived ones; <c>TestOutput/gui-arena-maps-20261007/receipts/arena-map-census.txt</c> and the scene readers'
///         retail receipts): 550 maps (529 only archived, 17 only loose, 4 in both) of 726 levels, 95 of them with an INFO
///         chunk, 140 set start points, 512 LOCK and 1,436 TRIG entries; 70 RMD chunks; family sizes BSBD 82, MGBD 80, TVBD
///         64, EQBD 56, NBBD 52, TPBD 52, TSBD 44, the 16 numeric maps of 39 levels, RANDOM1 of 32 levels, eight files of each
///         interior family, 23 city skeletons, 13 palaces, START, WILD and BLANK. START.MIF: 50 x 50, start point (192, 3392).
///     </para>
///     <para>
///         The generator (<c>TestOutput/arena-city-generator-20261007</c>): 257 cities (the Imperial City included) and the
///         16 main-quest dungeons naming the 16 numeric maps; Thorkan Park's mages guild door leads to MAGE6.MIF, the map
///         the game saved the player in (SAVEGAME.02).
///     </para>
///     <para>
///         The wilderness windows (<c>TestOutput/arena-wilderness-windows-20261012</c>, scratch/reference.py over the RE
///         verifiers' per-block door table): 1,886 listed windows around the 256 cities with a wilderness.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWorldRetailTests
{
    private const int RetailMaps = 550;
    private const int RetailLevels = 726;
    private const int RetailMapsWithInfo = 95;
    private const int RetailChunks = 70;
    private const int RetailStarts = 140;
    private const int RetailLocks = 512;
    private const int RetailTriggers = 1436;
    private const int RetailWildernessWindows = 1886;
    private const int RetailCities = 257;
    private const int RetailMainQuestDungeons = 16;
    private const int RandomDungeonSlots = 8 * 14;

    /// <summary>
    ///     Every retail map, chunk and location is listed: 550 maps (529 archived, 17 loose, 4 loose shadowing archived), every
    ///     one readable, of 726 levels, 95 with an INFO chunk; the family groups hold the census sizes; 70 chunks; 257 cities
    ///     with 256 wilderness windows (none for the Imperial City); the 16 main-quest dungeons open numeric maps; the 112
    ///     random dungeons open their generated level 0 (ArenaWorldRandomDungeonRetailTests opens each).
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryRetailMapChunkAndLocation()
    {
        await using var source = OpenRetail();
        var result = await source.LoadCatalogResultAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var catalog = result.Catalog;

        Assert.Equal(RetailMaps, result.Maps.Count);
        Assert.All(result.Maps, static map => Assert.Null(map.Refusal));
        Assert.Equal(529, result.Maps.Count(static map => map.Residency == ArenaDataFileResidency.Archive));
        Assert.Equal(17, result.Maps.Count(static map => map.Residency == ArenaDataFileResidency.Loose));
        Assert.Equal(4,
            result.Maps.Count(static map => map.Residency == ArenaDataFileResidency.LooseShadowingArchive));
        Assert.Equal(RetailLevels, result.Maps.Sum(static map => map.Levels.Count));
        Assert.Equal(RetailLevels,
            result.Documents.Values.Count(static document => document.Kind == ArenaWorldDocumentKind.MifLevel));
        Assert.Equal(RetailMapsWithInfo,
            result.Maps.Count(static map => map.Levels.Any(static level => level.Info is not null)));
        Assert.Equal(RetailMaps, catalog.Entries.Count(static entry =>
            entry.Id.StartsWith(ArenaWorldIds.MifPrefix, StringComparison.Ordinal) && entry.ParentId is null));
        Assert.Equal(RetailChunks, result.Chunks.Count);
        Assert.Equal(RetailChunks, catalog.Entries.Count(static entry =>
            entry.Id.StartsWith(ArenaWorldIds.RmdPrefix, StringComparison.Ordinal)));

        foreach (var (group, size) in new[]
                 {
                     (ArenaWorldFamilies.BlocksGroup + ".bsbd", 82), (ArenaWorldFamilies.BlocksGroup + ".mgbd", 80),
                     (ArenaWorldFamilies.BlocksGroup + ".tvbd", 64), (ArenaWorldFamilies.BlocksGroup + ".eqbd", 56),
                     (ArenaWorldFamilies.BlocksGroup + ".nbbd", 52), (ArenaWorldFamilies.BlocksGroup + ".tpbd", 52),
                     (ArenaWorldFamilies.BlocksGroup + ".tsbd", 44), (ArenaWorldFamilies.MainQuestGroup, 16),
                     (ArenaWorldFamilies.RandomGroup, 1), (ArenaWorldFamilies.InteriorsGroup + ".tavern", 8),
                     (ArenaWorldFamilies.InteriorsGroup + ".bs", 8), (ArenaWorldFamilies.InteriorsGroup + ".wcrypt", 8),
                     (ArenaWorldFamilies.CitiesGroup, 23), (ArenaWorldFamilies.PalacesGroup, 13),
                     (ArenaWorldFamilies.StartGroup, 1), (ArenaWorldFamilies.OtherGroup, 1),
                     (ArenaWorldFamilies.WildernessGroup, 1 + RetailChunks)
                 })
        {
            Assert.True(size == catalog.GetEntries(group).Count, $"{group}: {catalog.GetEntries(group).Count}");
        }

        Assert.Equal(39, catalog.GetEntries(ArenaWorldFamilies.MainQuestGroup)
            .Sum(entry => Math.Max(1, catalog.GetChildren(entry.Id).Count)));
        Assert.Equal(32, catalog.GetChildren(Assert.Single(catalog.GetEntries(ArenaWorldFamilies.RandomGroup)).Id).Count);

        var locations = catalog.Entries
            .Where(static entry => entry.Id.StartsWith(ArenaWorldIds.LocationPrefix, StringComparison.Ordinal))
            .ToList();
        var cities = locations.Where(static entry => entry.Kind == WorldEntryKind.Exterior).ToList();
        Assert.Equal(RetailCities, cities.Count);
        Assert.All(cities, static city => Assert.True(city.HasMap2D && city.HasScene3D));
        Assert.Equal(RetailCities - 1, locations.Count(static entry => entry.Kind == WorldEntryKind.Wilderness &&
                                                                      entry.Id.EndsWith("/wilderness",
                                                                          StringComparison.Ordinal)));
        Assert.Equal(RetailWildernessWindows, locations.Count(static entry =>
            entry.Kind == WorldEntryKind.Wilderness &&
            entry.Id.Contains("/wilderness/window/", StringComparison.Ordinal)));
        var randoms = locations.Where(static entry => entry.Label.StartsWith("Random dungeon", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(RandomDungeonSlots, randoms.Count);
        Assert.All(randoms, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id));
        var mainQuest = locations.Where(static entry => entry.ParentId is null &&
                                                        entry.Detail?.StartsWith("Main quest dungeon",
                                                            StringComparison.Ordinal) == true).ToList();
        Assert.Equal(RetailMainQuestDungeons, mainQuest.Count);
        foreach (var entry in mainQuest)
        {
            Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id + ": " + entry.Detail);
            Assert.True(source.TryGetTarget(entry.Id, out var target));
            var stem = Path.GetFileNameWithoutExtension(target.Document?.FileName ?? string.Empty);
            Assert.True(stem.Length > 0 && stem.All(char.IsAsciiDigit), entry.Id + " opens " + stem);
        }
    }

    /// <summary>
    ///     Every map-file entry builds a valid map document and a scene through the public loads; over every map level and
    ///     chunk, once each, the start markers number the census's 140, the levels' LOCK and TRIG entries its 512 and 1,436,
    ///     and every LOCK, TRIG and TARG entry is either a marker or counted as off its level.
    /// </summary>
    [Fact]
    public async Task EveryMapEntry_BuildsAValidMapAndScene()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int starts = 0, listed = 0, locks = 0, triggers = 0, placed = 0, omitted = 0;
        foreach (var entry in catalog.Entries)
        {
            if (!entry.HasMap2D || !(entry.Id.StartsWith(ArenaWorldIds.MifPrefix, StringComparison.Ordinal) ||
                                     entry.Id.StartsWith(ArenaWorldIds.RmdPrefix, StringComparison.Ordinal)))
            {
                continue;
            }

            var map = await source.LoadMapAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates), entry.Id);
            Assert.True(source.TryGetTarget(entry.Id, out var target));
            if (!seen.Add(target.Document!.Id))
            {
                continue;
            }

            var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
            starts += markers.Count(static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
            placed += markers.Count(static marker => marker.CategoryIndex is ArenaWorldLegend.Lock
                or ArenaWorldLegend.Trigger or ArenaWorldLegend.Target);
            omitted += map.OmittedMarkers;
            var level = await source.LoadLevelAsync(target.Document.Id, token);
            if (level?.MifLevel is { } mif)
            {
                locks += mif.Locks.Count;
                triggers += mif.Triggers.Count;
                listed += mif.Locks.Count + mif.Triggers.Count + mif.Targets.Count;
            }
        }

        Assert.Equal(RetailLevels + RetailChunks, seen.Count);
        Assert.Equal(RetailStarts, starts);
        Assert.Equal(RetailLocks, locks);
        Assert.Equal(RetailTriggers, triggers);
        Assert.Equal(listed, placed + omitted);
    }

    /// <summary>
    ///     START.MIF opens at its start point in both views: the map's start marker at (128 x 50 - 192, 3392) =
    ///     (6208, 3392), the scene's eye 60 above the floor there, and its model, through the scene readers, one textured
    ///     scene named START.
    /// </summary>
    [Fact]
    public async Task StartMif_OpensAtItsStartPointInBothViews()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif("START.MIF"), out var entry));

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var start = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        Assert.Equal(new MapPoint(6208, 3392), start.Position);
        Assert.NotNull(scene.StartPose);
        Assert.Equal(new Vector3(6208, 60, 3392), scene.StartPose.Position);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.Equal("START", Assert.Single(model.Scenes).Name);
        Assert.NotEmpty(model.Images);
    }

    /// <summary>
    ///     Thorkan Park generates and opens: its map marks the mages guild door leading to MAGE6.MIF and at least one city
    ///     gate, its scene loads a model, and its wilderness window is 2 x 2 chunks of 64 voxels.
    /// </summary>
    [Fact]
    public async Task ThorkanPark_GeneratesAndOpens_WithItsMagesGuildDoor()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var city = Assert.Single(catalog.Entries, static entry =>
            entry.Id.StartsWith(ArenaWorldIds.LocationPrefix, StringComparison.Ordinal) &&
            entry.Kind == WorldEntryKind.Exterior && entry.Label == "Thorkan Park");

        var map = await source.LoadMapAsync(city, token);
        var scene = await source.LoadSceneAsync(city, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Contains(markers, static marker => marker.CategoryIndex == ArenaWorldLegend.BuildingDoor &&
                                                  marker.Label.Contains("MAGE6.MIF", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(markers, static marker => marker.CategoryIndex == ArenaWorldLegend.CityGate);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.Single(model.Scenes);

        var wilderness = Assert.Single(catalog.GetChildren(city.Id));
        var window = await source.LoadMapAsync(wilderness, token);
        Assert.NotNull(window);
        Assert.Equal(new MapRectangle(0, 0, 128 * 128, 128 * 128), window.Document.Bounds);
    }

    private static ArenaWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaWorldSource.Open(root);
    }
}
