using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile world adapter and the Assets 2D pane on the two China
///     J2ME builds, which this package makes detectable.
/// </summary>
/// <remarks>
///     <para>
///         Figures Measured on 2026-11-11 by an independent Python mirror of the readers and the map builder
///         (<c>TestOutput/mobile-20261111/OBL-CHINA/design/measure/measure2-out.txt</c>), recomputed by the design review.
///         China 2007-9-20 is the English data set: the same 17 levels, markers and rectangles. China 2007-9-10 has 18
///         levels, every one paired with an atlas by its scripts (<c>l01_r</c> with <c>l01_1.cml</c>, the new <c>end_1</c>
///         with <c>l13_clrl.cml</c>), cut by path from shared sheets.
///     </para>
///     <para>
///         Stated limit: the China 2007-9-10 image loader applies the atlases' palette pairs to the sheet's PNG palette;
///         this app keeps them raw, so l01_1 (278), l03_1 (99), l04_1 (284), l06_1 (297) and l14_1 (39) draw 997
///         <c>/common_walls.png</c> tiles in the sheet's stored colors, and each of those details says so. <c>l01_r</c> draws
///         with the paired <c>l01_1.cml</c> but places none of them. OMAP FormIDs are the record source's hash, computed in
///         Python.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileChinaWorldRetailTests
{
    /// <summary>The China 2007-9-10 levels in natural stem order: atlas, live object tiles, half-cell blockers and the
    ///     tiles drawn in stored sheet colors (0 when the detail carries no such clause).</summary>
    private static readonly (string Stem, string Atlas, int LiveTiles, int HalfBlockers, int StoredColorTiles)[]
        China0910Levels =
        [
            ("end_1", "l13_clrl.cml", 3, 0, 0),
            ("l01_1", "l01_1.cml", 18, 0, 278),
            ("l01_r", "l01_1.cml", 1, 0, 0),
            ("l02_1", "l02_l2.cml", 3, 1, 0),
            ("l03_1", "l03_l3.cml", 1, 28, 99),
            ("l04_1", "l01_1.cml", 32, 21, 284),
            ("l05_1", "l05_l5.cml", 14, 55, 0),
            ("l06_1", "l03_l3.cml", 17, 0, 297),
            ("l06_a", "l11_l11.cml", 1, 0, 0),
            ("l06_b", "l02_l2.cml", 1, 0, 0),
            ("l07_1", "l05_l5.cml", 21, 76, 0),
            ("l08_1", "l08_l8.cml", 279, 49, 0),
            ("l09_1", "l09_l9.cml", 19, 0, 0),
            ("l10_1", "l02_l2.cml", 19, 0, 0),
            ("l11_1", "l11_l11.cml", 1, 55, 0),
            ("l12_1", "l12_l12.cml", 18, 0, 0),
            ("l13_clrl", "l13_clrl.cml", 9, 7, 0),
            ("l14_1", "l14_l14.cml", 6, 0, 39)
        ];

    /// <summary>The China 2007-9-20 (and English) level stems in natural order.</summary>
    private static readonly string[] China0920Stems =
    [
        "l01_1", "l01_r", "l02_1", "l03_1", "l04_1", "l05_1", "l06_1", "l06_a", "l06_b", "l07_1", "l08_1", "l09_1",
        "l10_1", "l11_1", "l12_1", "l13_clrl", "l14_1"
    ];

    public static TheoryData<string, bool> Builds()
    {
        return new TheoryData<string, bool>
        {
            { "2007-9-20", false },
            { "2007-9-20", true },
            { "2007-9-10", false },
            { "2007-9-10", true }
        };
    }

    /// <summary>
    ///     The China 2007-9-10 catalog: 18 levels in natural stem order (end_1 first), all 2D with a map; every detail
    ///     carries its paired atlas and counts; three details in full; the stored-colors clause on exactly the five levels
    ///     that place a recolored tile, l01_r excluded although its atlas carries the pairs. Near miss: a clause per atlas
    ///     would also name l01_r.
    /// </summary>
    [Fact]
    public async Task China0910_Catalog_ListsTheEighteenLevels_AndStatesTheStoredColors()
    {
        await using var source = Open("2007-9-10", false);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(China0910Levels.Select(static level => "oblivion-mobile/level/" + level.Stem),
            catalog.Entries.Select(static entry => entry.Id));
        foreach (var (stem, atlas, live, half, stored) in China0910Levels)
        {
            Assert.True(catalog.TryGetEntry("oblivion-mobile/level/" + stem, out var entry));
            Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities);
            Assert.Equal((long)live, entry.ContentCount);
            Assert.Contains("atlas " + atlas + ",", entry.Detail, StringComparison.Ordinal);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"live object tiles {live}, half-cell blockers {half}"), entry.Detail, StringComparison.Ordinal);
            if (stored > 0)
            {
                Assert.EndsWith(string.Create(CultureInfo.InvariantCulture,
                        $", tiles in stored sheet colors {stored} (8 palette pairs not applied)"),
                    entry.Detail, StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("stored sheet colors", entry.Detail, StringComparison.Ordinal);
            }
        }

        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/end_1", out var end));
        Assert.Equal(
            "end_1.jtm, 46 x 33 cells, 5 layers, atlas l13_clrl.cml, live object tiles 3, half-cell blockers 0, " +
            "loaded by end_16.scr, OMAP 0x4C1DD8C7", end.Detail);
        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/l01_1", out var l01));
        Assert.Equal(
            "l01_1.jtm, 44 x 59 cells, 5 layers, atlas l01_1.cml, live object tiles 18, half-cell blockers 0, " +
            "loaded by l01_1.scr l01_1b.scr l01_1c.scr l01_1r.scr, OMAP 0x4C0F598B, " +
            "tiles in stored sheet colors 278 (8 palette pairs not applied)", l01.Detail);
        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/l01_r", out var orphan));
        Assert.Equal(
            "l01_r.jtm, 1 x 1 cells, 2 layers, atlas l01_1.cml, live object tiles 1, half-cell blockers 0, " +
            "loaded by l04_4r.scr, OMAP 0x4C0E8413", orphan.Detail);
    }

    /// <summary>
    ///     The level atlases' paired ids, exactly: 128, 129 and 130 in <c>l01_1.cml</c> (placed by l01_1 and l04_1),
    ///     131, 132 and 133 in <c>l03_l3.cml</c> and in <c>l14_l14.cml</c> (l03_1, l06_1 and l14_1 place 131). In
    ///     l03_l3.cml the same sheet path is listed twice, once with pairs, so a rule by path gives a larger set there.
    /// </summary>
    [Fact]
    public void China0910_PairedTileIds_AreTheRecoloredWallTiles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileChinaJar("2007-9-10");
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("the Oblivion mobile China 2007-9-10 JAR"));
        using var reader = ArchiveReader.Open(jar);

        foreach (var (atlasName, ids) in new (string, byte[])[]
                 {
                     ("l01_1.cml", new byte[] { 128, 129, 130 }), ("l03_l3.cml", new byte[] { 131, 132, 133 }),
                     ("l14_l14.cml", new byte[] { 131, 132, 133 })
                 })
        {
            var bytes = reader.ReadFile(atlasName);
            Assert.True(bytes is not null, $"{atlasName} is absent from the staged JAR.");
            var atlas = OblivionMobileAtlas.Parse(bytes, atlasName);

            Assert.Equal(8, atlas.PairCount);
            Assert.Equal(ids, atlas.PairedTileIds.Order());
        }
    }

    /// <summary>
    ///     Every China 2007-9-10 level builds a map: 463 live object tile and 292 half-cell blocker markers in all, a
    ///     passability picture on every level, live object art on all 18 and background art on the 15 that are not 1 x 1
    ///     rooms. A sheet that does not decode fails here; the counts alone would not see a skipped sheet, because one
    ///     resolved tile makes a layer.
    /// </summary>
    [Fact]
    public async Task China0910_EveryLevel_BuildsAMap_WithTheMeasuredMarkers()
    {
        var (live, blockers, withArt, withLiveArt) = await CountMarkersAsync("2007-9-10");

        Assert.Equal(463, live);
        Assert.Equal(292, blockers);
        Assert.Equal(15, withArt);
        Assert.Equal(18, withLiveArt);
    }

    /// <summary>end_1, the level only China 2007-9-10 has, lies where the mirror composites it.</summary>
    [Fact]
    public async Task China0910_End1_RastersLieAtTheirMeasuredScreenPositions()
    {
        await using var source = Open("2007-9-10", false);
        var map = await LoadAsync(source, "end_1");

        Assert.Equal(new MapRectangle(-416, 0, 656, 632),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.ArtLayerId).Rasters).Bounds);
        Assert.Equal(new MapRectangle(-48, 64, 154, 112),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.LiveArtLayerId).Rasters).Bounds);
        Assert.Equal(new MapRectangle(-528, 0, 1_264, 632),
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Rasters).Bounds);
    }

    /// <summary>
    ///     China 2007-9-20 reads as the English build: the 17 levels in the English order, 459 and 292 markers, background
    ///     art on 14 and live art on 16 (l01_r has no atlas), l01_1's pictures at the English rectangles, and no detail
    ///     with a stored-colors clause (no atlas of this build carries a pair).
    /// </summary>
    [Fact]
    public async Task China0920_ReadsAsTheEnglishLevels()
    {
        await using (var source = Open("2007-9-20", false))
        {
            var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
            Assert.Equal(China0920Stems.Select(static stem => "oblivion-mobile/level/" + stem),
                catalog.Entries.Select(static entry => entry.Id));
            Assert.All(catalog.Entries, static entry =>
                Assert.DoesNotContain("stored sheet colors", entry.Detail, StringComparison.Ordinal));

            var map = await LoadAsync(source, "l01_1");
            Assert.Equal(new MapRectangle(-944, 16, 1_568, 808),
                Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.ArtLayerId).Rasters).Bounds);
            Assert.Equal(new MapRectangle(-272, 576, 256, 120),
                Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.LiveArtLayerId).Rasters).Bounds);
        }

        var (live, blockers, withArt, withLiveArt) = await CountMarkersAsync("2007-9-20");
        Assert.Equal(459, live);
        Assert.Equal(292, blockers);
        Assert.Equal(14, withArt);
        Assert.Equal(16, withLiveArt);
    }

    /// <summary>
    ///     Explore's own path, from the JAR and from the folder: the session names the game, the registry's source lists
    ///     17 or 18 levels, every <c>.jtm</c> the Assets tree shows maps to a listed entry, and the Assets 2D pane builds a
    ///     source for 16 of the China 2007-9-20 levels (not l01_r, which has no atlas) and all 18 of China 2007-9-10.
    ///     Before this package the pane opened none of China 2007-9-10's: one unreadable script closed every level.
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public async Task ExploreSession_OpensEachBuild_InMapsAndInTheAssetsPane(string date, bool folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = folder
            ? RealAssetPaths.Travels.OblivionMobileChinaRoot(date)
            : RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(
            $"the Oblivion mobile China {date} {(folder ? "Unpacked folder" : "JAR")}"));
        var token = TestContext.Current.CancellationToken;
        using var session = folder
            ? AssetBrowseSession.TryOpenGameRoot(path, cancellationToken: token)
            : AssetBrowseSession.TryOpenGameArchive(path, cancellationToken: token);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.OblivionMobile, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.False(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);
        var levels = date == "2007-9-20" ? 17 : 18;
        Assert.Equal(levels, catalog.Entries.Count);

        var tileMaps = AssetTreeWalk.Leaves(session.Root)
            .Where(static node => node.Name.EndsWith(".jtm", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Equal(levels, tileMaps.Count);
        foreach (var node in tileMaps)
        {
            var id = source.EntryForAsset(node.Name);
            Assert.True(id is not null && catalog.TryGetEntry(id, out _), $"{node.Name} maps to no listed level.");
        }

        var drawn = new List<string>();
        foreach (var node in tileMaps)
        {
            if (AssetLevel2DSource.TryOpen(session, node, token) is not null)
            {
                drawn.Add(node.Name);
            }
        }

        if (date == "2007-9-20")
        {
            Assert.Equal(16, drawn.Count);
            Assert.DoesNotContain("l01_r.jtm", drawn, StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Equal(18, drawn.Count);
        }
    }

    private static OblivionMobileWorldDocumentSource Open(string date, bool folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = folder
            ? RealAssetPaths.Travels.OblivionMobileChinaRoot(date)
            : RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(
            $"the Oblivion mobile China {date} {(folder ? "Unpacked folder" : "JAR")}"));
        return OblivionMobileWorldDocumentSource.Open(path, 0);
    }

    private static async Task<(int Live, int Blockers, int WithArt, int WithLiveArt)> CountMarkersAsync(string date)
    {
        await using var source = Open(date, false);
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
            Assert.Single(Layer(map.Document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Rasters);
            live += Layer(map.Document, OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers.Count;
            blockers += Layer(map.Document, OblivionMobileWorldMapBuilder.HalfBlockersLayerId).Markers.Count;
            withArt += map.Document.Layers.Count(static layer => layer.Id == OblivionMobileWorldMapBuilder.ArtLayerId);
            withLiveArt += map.Document.Layers.Count(static layer =>
                layer.Id == OblivionMobileWorldMapBuilder.LiveArtLayerId);
        }

        return (live, blockers, withArt, withLiveArt);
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

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }
}
