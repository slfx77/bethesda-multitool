using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile world adapter on the retail JAR, against figures measured
///     outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, independent BIG-endian Python walks of the JAR's 17 <c>.jtm</c>, 21 <c>.cml</c> and 32
///         <c>.scr</c>; <c>TestOutput/oblivion-mobile-world-adapter-20261008/receipts/retail_census.json</c> and
///         <c>retail_pins.json</c>): every level's size and layer count, the atlas the scripts pair it with (l04_1 draws
///         with l01_1.cml, l06_1 with l03_l3.cml, l10_1 with l02_l2.cml; l01_r is paired with none), its live object tiles
///         (459 in all) and half-cell blockers (292 in all); l01_1's composites at screen (-944, 16) 1,568 x 808 (the
///         background, 2,417 tiles) and (-272, 576) 256 x 120 (the live layer, 18 tiles); its cell (35, 43) holding
///         passability 1 and tiles 5, 0, 0, 128, tile 128 being <c>/ts_lvl1.png</c> at (32, 0), 32 x 64, drawn at (0, -48).
///         OMAP FormIDs (<c>formid_pins.json</c>, the record source's documented hash in Python): l01_1 0x4C0F598B, l01_r
///         0x4C0E8413.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileWorldRetailTests
{
    private const int RetailLiveTiles = 459;
    private const int RetailHalfBlockers = 292;

    /// <summary>The element of l01_1's tile at cell (35, 43): family 1, cell index 43 * 44 + 35.</summary>
    private const ulong L01Tile128 = (1UL << 56) | 1_927;

    /// <summary>Every retail level in natural stem order with its census figures.</summary>
    private static readonly RetailLevel[] Levels =
    [
        new("l01_1", 44, 59, 5, "l01_1.cml", 18, 0),
        new("l01_r", 1, 1, 2, null, 1, 0),
        new("l02_1", 33, 27, 5, "l02_l2.cml", 3, 1),
        new("l03_1", 51, 53, 5, "l03_l3.cml", 1, 28),
        new("l04_1", 40, 39, 5, "l01_1.cml", 32, 21),
        new("l05_1", 35, 35, 5, "l05_l5.cml", 14, 55),
        new("l06_1", 52, 53, 5, "l03_l3.cml", 17, 0),
        new("l06_a", 1, 1, 2, "l11_l11.cml", 1, 0),
        new("l06_b", 1, 1, 2, "l02_l2.cml", 1, 0),
        new("l07_1", 48, 34, 5, "l05_l5.cml", 21, 76),
        new("l08_1", 53, 50, 4, "l08_l8.cml", 279, 49),
        new("l09_1", 57, 52, 5, "l09_l9.cml", 19, 0),
        new("l10_1", 42, 32, 4, "l02_l2.cml", 19, 0),
        new("l11_1", 46, 40, 5, "l11_l11.cml", 1, 55),
        new("l12_1", 43, 52, 5, "l12_l12.cml", 17, 0),
        new("l13_clrl", 17, 22, 4, "l13_clrl.cml", 9, 7),
        new("l14_1", 15, 15, 3, "l14_l14.cml", 6, 0)
    ];

    /// <summary>
    ///     The catalog lists the 17 levels in natural stem order, labeled by stem, every one with a map and none with a 3D
    ///     view, each detail carrying its census size, layers, paired atlas and counts; l01_1's detail in full, and l01_r's
    ///     reason for having no tile art (no script loads it).
    /// </summary>
    [Fact]
    public async Task Catalog_ListsTheSeventeenLevels()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Levels.Select(static level => "oblivion-mobile/level/" + level.Stem),
            catalog.Entries.Select(static entry => entry.Id));
        foreach (var level in Levels)
        {
            Assert.True(catalog.TryGetEntry("oblivion-mobile/level/" + level.Stem, out var entry));
            Assert.Equal(level.Stem, entry.Label);
            Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities);
            Assert.Equal((long)level.LiveTiles, entry.ContentCount);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"{level.Width} x {level.Height} cells, {level.Layers} layers"), entry.Detail, StringComparison.Ordinal);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"live object tiles {level.LiveTiles}, half-cell blockers {level.HalfBlockers}"), entry.Detail,
                StringComparison.Ordinal);
            if (level.Atlas is { } atlas)
            {
                Assert.Contains("atlas " + atlas + ",", entry.Detail, StringComparison.Ordinal);
            }
        }

        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/l01_1", out var l01));
        Assert.Equal(
            "l01_1.jtm, 44 x 59 cells, 5 layers, atlas l01_1.cml, live object tiles 18, half-cell blockers 0, " +
            "loaded by l01_1.scr l01_1b.scr l01_1c.scr, OMAP 0x4C0F598B", l01.Detail);
        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/l01_r", out var orphan));
        Assert.EndsWith(
            "OMAP 0x4C0E8413, no tile art: no script loads l01_r.jtm, so its atlas is unknown (a .jtm never names its atlas)",
            orphan.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every level builds a valid map in its own frame; over the 17 maps the markers number the census exactly (459 live
    ///     object tiles, 292 half-cell blockers), every level shows a passability picture, the 16 with an atlas their live
    ///     object art, and the 14 of those with background layers (all but the 1 x 1 rooms l06_a and l06_b) their
    ///     background art.
    /// </summary>
    [Fact]
    public async Task EveryLevel_BuildsAValidMap_WithTheCensusMarkers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var live = 0;
        var blockers = 0;
        var withArt = 0;
        var withLiveArt = 0;
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            Assert.Equal(entry.Id, map.Document.Coordinates.WorldId);
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Rasters);
            live += Layer(map.Document, OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers.Count;
            blockers += Layer(map.Document, OblivionMobileWorldMapBuilder.HalfBlockersLayerId).Markers.Count;
            withArt += map.Document.Layers.Count(static layer => layer.Id == OblivionMobileWorldMapBuilder.ArtLayerId);
            withLiveArt += map.Document.Layers.Count(static layer =>
                layer.Id == OblivionMobileWorldMapBuilder.LiveArtLayerId);
        }

        Assert.Equal(RetailLiveTiles, live);
        Assert.Equal(RetailHalfBlockers, blockers);
        Assert.Equal(14, withArt);
        Assert.Equal(16, withLiveArt);
    }

    /// <summary>
    ///     l01_1's pictures lie where the census composites them: the background at (-944, 16) 1,568 x 808, the live layer
    ///     at (-272, 576) 256 x 120, the passability over the grid's box (-944, 0) 1,648 x 824.
    /// </summary>
    [Fact]
    public async Task L01_Rasters_LieAtTheirCensusScreenPositions()
    {
        await using var source = OpenRetail();
        var map = await LoadAsync(source, "l01_1");

        Assert.Equal(new MapRectangle(-944, 16, 1_568, 808),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.ArtLayerId).Rasters).Bounds);
        Assert.Equal(new MapRectangle(-272, 576, 256, 120),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.LiveArtLayerId).Rasters).Bounds);
        Assert.Equal(new MapRectangle(-944, 0, 1_648, 824),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Rasters).Bounds);
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameArchive</c> names the JAR Oblivion mobile;
    ///     the registry's source over the session's path offers no 3D view, lists the 17 levels, finds l01_1 by its browsed
    ///     <c>.jtm</c>, and describes its tile at cell (35, 43) from the census (position, footprint, atlas frame, the cell's
    ///     layers and passability, the OMAP record).
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensL01ThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion mobile"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameArchive(jar);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.OblivionMobile, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.False(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(Levels.Length, catalog.Entries.Count);
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("l01_1.jtm")!, out var l01));
        var map = await source.LoadMapAsync(l01, token);
        Assert.NotNull(map);
        var tile = Layer(map.Document, OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers
            .Single(static marker => marker.Id == L01Tile128);
        Assert.Equal(new MapPoint(-128, 632), tile.Position);
        Assert.Equal(new MapMarkerFootprint(-16, -56, 16, 8), tile.Footprint);
        Assert.True(map.ResolveElements()!.TryGetTarget(L01Tile128, out var target));
        var details = map.Describe!(target);
        Assert.Equal("tile 128", details.DisplayName);
        Assert.Contains(Property("Cell (column i, row j)", "35, 43"), details.Properties);
        Assert.Contains(Property("Atlas frame",
            "l01_1.cml: /ts_lvl1.png at (32, 0), 32 x 64, drawn at (0, -48) from the cell's diamond box"), details.Properties);
        Assert.Contains(Property("Tiles at the cell (layers 1 to 4)", "5, 0, 0, 128"), details.Properties);
        Assert.Contains(Property("Passability", "1 (blocked)"), details.Properties);
        Assert.Contains(Property("Record", "OMAP 0x4C0F598B"), details.Properties);
        Assert.Null(await source.LoadSceneAsync(l01, token));
    }

    private static async Task<WorldMapPresentation> LoadAsync(OblivionMobileWorldDocumentSource source, string stem)
    {
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/" + stem, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return map;
    }

    private static OblivionMobileWorldDocumentSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion mobile"));
        return OblivionMobileWorldDocumentSource.Open(jar, 0);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>One retail level's census figures.</summary>
    private sealed record RetailLevel(
        string Stem,
        int Width,
        int Height,
        int Layers,
        string? Atlas,
        int LiveTiles,
        int HalfBlockers);
}
