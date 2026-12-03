using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     DF-DEMO-DETECT on the four staged Daggerfall demos (opt-in, RUN_BUCKET_B=1), each resolved through
///     <see cref="RealAssetPaths.SampleDirectory" />. What the synthetic tests cannot pin: that the real demos are
///     detected and their wrapped build folders resolve; that each one's records are the counts measured independently
///     of BMT on 2026-11-29 (TestOutput/matrix-plan-20261116/DF-DEMO-DETECT: <c>measure/readers.json</c> for TEXT.RSC
///     and the books, <c>measure/demo_records.json</c> for the quests, sounds, blocks, songs, movies, regions,
///     locations and creature sets; the mesh count is the archive's record count, every record of which DF1995-TEXTURES
///     parsed, and for the 1996 demos the count their records showed before this change); that the 1996 demos' world is
///     the 28 x 25 world by the five agreements of <c>measure/demo_world.json</c> (27 of 27 and 1 of 1; none at 1,000 x
///     500); that its catalog lists the measured entries (<c>measure/demo_catalog.json</c>: 27 and 1 exteriors with a
///     non-empty grid, 7 and 1 dungeons with used slots; <c>measure/demo_blocks.json</c>: 96 of 96 and 1 of 1 exterior
///     slots resolved); and that the 1995 demos' world map shows their two overlays and no place. Since
///     DF95-REGION-TABLES the 1995 demos also hold one DREG and six DLOC from their region 58 tables (2,121 and 2,204
///     records) and their catalog lists region 58, its six locations and the dungeon Jagadha. Near miss, the base:
///     the 1995 demos were nobody's install and the 1996 demos' places sat on rows 478 to 497 of a 1,000 x 500 frame.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDemoInstallRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    /// <summary>The 1996 demos' WOODS.WLD declares 28 x 25 (measured).</summary>
    private static readonly DaggerfallWorldDimensions DemoWorld = new(28, 25);

    /// <summary>
    ///     Each demo's install root is Daggerfall's, and opening its build folder resolves to that root (the 1995-10
    ///     build folder is the root itself; 1995-11-9's Game folder sits beside its installer's DAGGER folder).
    /// </summary>
    /// <param name="build">The build folder under Sample.</param>
    /// <param name="root">The install root inside it.</param>
    [Theory]
    [InlineData("1995-10, PC - Demo)", "")]
    [InlineData("1995-11-9, PC - Demo)", "Game")]
    [InlineData("1996-10-21, PC - Demo)", @"Dag\DAGDEMO")]
    [InlineData("1996-11-27, PC - Demo)", "DAGLITE")]
    public void EachDemo_IsDetected_AndItsBuildFolderResolves(string build, string root)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build));
        var install = string.IsNullOrEmpty(root) ? folder! : Path.Combine(folder!, root);

        Assert.Equal(BethesdaGame.Daggerfall, ClassicGameLocator.DetectFromDirectory(install)?.Game);
        var resolution = GameSourceResolver.ResolveFolder(folder!, TestContext.Current.CancellationToken);
        Assert.Equal(GameSourceKind.Install, resolution.Kind);
        Assert.Equal(BethesdaGame.Daggerfall, resolution.Game);
        Assert.Equal(Path.GetFullPath(install), Path.GetFullPath(resolution.InstallRoot!));
    }

    /// <summary>The records of each demo, by type, as measured (see the type remarks).</summary>
    /// <param name="build">The build folder under Sample.</param>
    /// <param name="root">The install root inside it.</param>
    /// <param name="text">DTXT.</param>
    /// <param name="books">DBOK.</param>
    /// <param name="quests">DQST.</param>
    /// <param name="sounds">DSND.</param>
    /// <param name="blocks">DBLK (the 1995 demos' five loose RDB files, the 1996 demos' BLOCKS.BSA).</param>
    /// <param name="meshes">DMSH.</param>
    /// <param name="creatures">DCRT.</param>
    /// <param name="regions">DREG.</param>
    /// <param name="locations">DLOC.</param>
    /// <param name="songs">DMUS.</param>
    /// <param name="movies">DVID.</param>
    [Theory]
    [InlineData("1995-10, PC - Demo)", "", 1756, 18, 5, 103, 5, 192, 35, 1, 6, 0, 0)]
    [InlineData("1995-11-9, PC - Demo)", "Game", 1798, 23, 2, 103, 5, 252, 14, 1, 6, 0, 0)]
    [InlineData("1996-10-21, PC - Demo)", @"Dag\DAGDEMO", 1404, 91, 29, 459, 213, 10251, 42, 62, 27, 131, 4)]
    [InlineData("1996-11-27, PC - Demo)", "DAGLITE", 1411, 91, 0, 459, 21, 231, 6, 62, 1, 2, 1)]
    public async Task EachDemo_SynthesizesTheMeasuredRecords(string build, string root, int text, int books,
        int quests, int sounds, int blocks, int meshes, int creatures, int regions, int locations, int songs,
        int movies)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build));
        var install = string.IsNullOrEmpty(root) ? folder! : Path.Combine(folder!, root);

        using var result = await ClassicGameAnalyzer.LoadAsync(install, TestContext.Current.CancellationToken);

        var byType = result.Records.GenericRecords.GroupBy(static record => record.RecordType, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);
        var expected = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [DaggerfallRecordSource.TextRecordType] = text,
            [DaggerfallRecordSource.BookRecordType] = books,
            [DaggerfallRecordSource.QuestRecordType] = quests,
            [DaggerfallRecordSource.SoundRecordType] = sounds,
            [DaggerfallRecordSource.BlockRecordType] = blocks,
            [DaggerfallRecordSource.MeshRecordType] = meshes,
            [DaggerfallRecordSource.CreatureRecordType] = creatures,
            [DaggerfallRecordSource.RegionRecordType] = regions,
            [DaggerfallRecordSource.LocationRecordType] = locations,
            [DaggerfallRecordSource.MusicRecordType] = songs,
            [DaggerfallRecordSource.VideoRecordType] = movies
        };
        var actual = expected.Keys.ToDictionary(static type => type, type => byType.GetValueOrDefault(type),
            StringComparer.Ordinal);
        Assert.Equal(expected, actual);
        Assert.Equal(expected.Values.Sum(), result.Records.GenericRecords.Count);
    }

    /// <summary>
    ///     The 1996 demos' world is 28 x 25 by the five agreements (measure/demo_world.json): WOODS.WLD tiles at its
    ///     declared size, both PAKs are 29 x 25, every location's pixel id is y x 28 + x, its header X &gt;&gt; 15 is x
    ///     and 24 - (Z &gt;&gt; 15) is y, and POLITIC.PAK holds its region + 128 at stored column x + 1. Control: read
    ///     at 1,000 x 500, no pixel id is y x 1,000 + x.
    /// </summary>
    /// <param name="arena2">The demo's ARENA2 under Sample.</param>
    /// <param name="locations">Its MAPS.BSA locations.</param>
    [Theory]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\ARENA2", 27)]
    [InlineData(@"1996-11-27, PC - Demo)\DAGLITE\ARENA2", 1)]
    public void The1996Demos_WorldIs28By25_ByTheFiveAgreements(string arena2, int locations)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + arena2);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + arena2));

        Assert.Equal(DemoWorld, DaggerfallWorldDimensions.ForDataRoot(folder!));
        var woods = DaggerfallWoodsFile.Parse(File.ReadAllBytes(Path.Combine(folder!, "WOODS.WLD")), "WOODS.WLD");
        Assert.Equal(DemoWorld, woods.Dimensions);
        var politic = DaggerfallPakFile.Parse(File.ReadAllBytes(Path.Combine(folder!, "POLITIC.PAK")), "POLITIC.PAK");
        var climate = DaggerfallPakFile.Parse(File.ReadAllBytes(Path.Combine(folder!, "CLIMATE.PAK")), "CLIMATE.PAK");
        Assert.Equal((29, 25), (politic.Width, politic.Height));
        Assert.Equal((29, 25), (climate.Width, climate.Height));
        var mapsPath = Path.Combine(folder!, "MAPS.BSA");
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, mapsPath, DemoWorld);
        var retailFrame = DaggerfallMapsFile.Open(ArchiveReader.Opener, mapsPath);

        Assert.Equal(locations, maps.LocationCount);
        foreach (var region in maps.Regions)
        {
            foreach (var location in region.Locations)
            {
                var (x, y) = (location.MapPixelX, location.MapPixelY);
                Assert.Equal(y * 28 + x, location.WorldPixelId);
                Assert.Equal(x, location.WorldX >> 15);
                Assert.Equal(y, 24 - (location.WorldY >> 15));
                Assert.Equal(region.Index + 128, politic[x + 1, y]);
            }
        }

        Assert.DoesNotContain(retailFrame.Locations,
            static location => location.WorldPixelId == location.MapPixelY * 1000 + location.MapPixelX);
    }

    /// <summary>
    ///     The 1996 demos' world map and catalog: the map lies over (-1, 0, 29, 25) with the three rasters drawn and
    ///     one marker per location; every location's exterior offers both views (27 and 1), every dungeon both views (7
    ///     and 1), and every wilderness is listed with no view and the 28 x 25 reason.
    /// </summary>
    /// <param name="root">The demo's install root under Sample.</param>
    /// <param name="locations">Its locations.</param>
    /// <param name="dungeons">Its dungeons.</param>
    [Theory]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO", 27, 7)]
    [InlineData(@"1996-11-27, PC - Demo)\DAGLITE", 1, 1)]
    public async Task The1996Demos_WorldMapAndCatalog(string root, int locations, int dungeons)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + root);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + root));
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(folder!);

        var catalog = await source.LoadCatalogAsync(token);
        var map = await source.LoadWorldMapAsync(token);

        Assert.Equal(new MapRectangle(-1, 0, 29, 25), map.Document.Bounds);
        Assert.All(map.Document.Layers.Take(3), static layer => Assert.Single(layer.Rasters));
        Assert.Equal(locations, map.Document.Layers[3].Markers.Count);
        var both = WorldCapabilities.Map2D | WorldCapabilities.Scene3D;
        var exteriors = Kind(catalog, "/exterior");
        var dungeonEntries = Kind(catalog, "/dungeon");
        var wildernesses = Kind(catalog, "/wilderness");
        Assert.Equal(locations, exteriors.Count);
        Assert.All(exteriors, entry => Assert.Equal(both, entry.Capabilities));
        Assert.Equal(dungeons, dungeonEntries.Count);
        Assert.All(dungeonEntries, entry => Assert.Equal(both, entry.Capabilities));
        Assert.Equal(locations, wildernesses.Count);
        Assert.All(wildernesses, static entry =>
        {
            Assert.Equal(WorldCapabilities.None, entry.Capabilities);
            Assert.Contains("declares 28 x 25, which is not modeled", entry.UnavailableReason,
                StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     The 1995 demos (owner decision D2): the world map, the two retail-sized overlays drawn over
    ///     (-1, 0, 1,001, 500), no WOODS.WLD, no place, and the locations layer naming MAPS.BSA's absence and the
    ///     10 x 10 world the region 58 tables were authored on (DF95-REGION-TABLES); the catalog's other eight entries
    ///     are region 58, its six locations and the dungeon Jagadha.
    /// </summary>
    /// <param name="root">The demo's install root under Sample.</param>
    [Theory]
    [InlineData("1995-10, PC - Demo)")]
    [InlineData(@"1995-11-9, PC - Demo)\Game")]
    public async Task The1995Demos_WorldMapShowsTheOverlaysAndNoPlace(string root)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + root);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + root));
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(folder!);

        var catalog = await source.LoadCatalogAsync(token);
        var map = await source.LoadWorldMapAsync(token);

        Assert.Equal(9, catalog.Entries.Count);
        Assert.Equal(DaggerfallWorldIds.World, catalog.Entries[0].Id);
        var layers = map.Document.Layers;
        Assert.Empty(layers[0].Rasters);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, Assert.Single(layers[1].Rasters).Bounds);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, Assert.Single(layers[2].Rasters).Bounds);
        Assert.Empty(layers[3].Markers);
        Assert.Equal("Locations: none, the install holds no MAPS.BSA; the region 58 tables place their 6 locations " +
                     "on a 10 x 10 map-pixel world, not on this map", layers[3].Label);
    }

    /// <summary>
    ///     Retail control: the Steam install's world is still 1,000 x 500 (its WOODS.WLD declares and tiles to it), its
    ///     overlays still 1,001 x 500, and its wildernesses keep no declared-size reason.
    /// </summary>
    [Fact]
    public void Retail_KeepsTheRetailWorld()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall ARENA2"));

        Assert.Equal(DaggerfallWorldDimensions.Retail, DaggerfallWorldDimensions.ForDataRoot(arena2!));
        Assert.Equal<DaggerfallWorldDimensions?>(DaggerfallWorldDimensions.Retail,
            DaggerfallWorldDimensions.ReadDeclared(Path.Combine(arena2!, "WOODS.WLD"), out _));
        foreach (var name in new[] { "CLIMATE.PAK", "POLITIC.PAK" })
        {
            var pak = DaggerfallPakFile.Parse(File.ReadAllBytes(Path.Combine(arena2!, name)), name);
            Assert.Equal((DaggerfallPakFile.RetailWidth, DaggerfallPakFile.RetailHeight), (pak.Width, pak.Height));
        }
    }

    private static List<WorldEntry> Kind(WorldCatalog catalog, string suffix)
    {
        return catalog.Entries.Where(entry => entry.Id.EndsWith(suffix, StringComparison.Ordinal)).ToList();
    }
}
