using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Tactics;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Tactics;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Fallout Tactics world adapter on the retail install, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, an independent Python walk of every <c>core\*.bos</c> archive, listed once, and the loose
///         tree, each mission parsed by a port of the reader and checked to end at its last byte;
///         <c>TestOutput/tactics-world-adapter-20261008/receipts/retail_pins.json</c> and <c>mission_census.json</c>): 128
///         mission files, 116 distinct paths, the 12 loose campaign files shadowing archived copies; by layer Mis-Main_0.bos
///         72, mis-core_A 4, _B 6, _C 5, _D 5, _E 7, mis-tutor_A 4, loose 25; by group campaign 39, special 30, random 42,
///         tutorials 4, multiplayer 12 (Assault 4, CTF 3, Scavenger 1, Skirmish 4), editor 1; versions 68 x 98 and
///         69 x 30; 14,452 placed entities (Actor 3,543, Container 607, Door and RotatingDoor 604, SpawnPoint 1,332,
///         WayPoint 2,220, Light 4,417, every other class 1,729), 688 world zones, 11,412 regions; the editor's example's
///         roster <c>Team 1</c>, <c>Team 2</c>, written wide.
///     </para>
///     <para>
///         The loose <c>mission01.mis</c> (version 69, 429,697 bytes): 4 x 4 regions, 17,671 tiles, 152 placed entities,
///         seven zones including <c>Start Point</c>; its picture spans screen x -4,032 to 4,033 and y -6,071 to -2,038
///         (8,065 x 4,033), halved to 4,033 x 2,017 pixels covering map (-4032, -6071, 8066, 4034); its most common floor
///         top is 128 (11,298 floor tiles); its first placed actor is slot 2, <c>CORE_raider</c>,
///         <c>entities/Actors/Raiders/raider_06_infbas.ent</c>, <c>sprites/characters/RaiderMale.spr</c>, 39 properties,
///         stored at quarter units (107.25, 32, 86), so tile units (429, 128, 344), map (510, -3279), region (1, 1), with
///         the identity rotation.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsWorldRetailTests
{
    private const int RetailMissions = 128;

    private const string Mission01Id = "tactics/mission/campaigns/missions/core/mission01.mis";

    private static readonly string[] RootGroups =
    [
        TacticsWorldIds.CampaignGroup, TacticsWorldIds.SpecialGroup, TacticsWorldIds.RandomGroup,
        TacticsWorldIds.TutorialsGroup, TacticsWorldIds.MultiplayerGroup, TacticsWorldIds.EditorGroup
    ];

    private static readonly string[] MultiplayerModes = ["Assault", "CTF", "Scavenger", "Skirmish"];

    /// <summary>The copies each layer holds (<c>retail_pins.json</c>, by_archive).</summary>
    private static readonly Dictionary<string, int> ByLayer = new(StringComparer.Ordinal)
    {
        ["Mis-Main_0.bos"] = 72,
        ["mis-core_A.bos"] = 4,
        ["mis-core_B.bos"] = 6,
        ["mis-core_C.bos"] = 5,
        ["mis-core_D.bos"] = 5,
        ["mis-core_E.bos"] = 7,
        ["mis-tutor_A.bos"] = 4,
        ["core"] = 25
    };

    /// <summary>The copies each group holds, children included (<c>retail_pins.json</c>, by_group).</summary>
    private static readonly Dictionary<string, int> ByGroup = new(StringComparer.Ordinal)
    {
        [TacticsWorldIds.CampaignGroup] = 39,
        [TacticsWorldIds.SpecialGroup] = 30,
        [TacticsWorldIds.RandomGroup] = 42,
        [TacticsWorldIds.TutorialsGroup] = 4,
        ["tactics.multiplayer/assault"] = 4,
        ["tactics.multiplayer/ctf"] = 3,
        ["tactics.multiplayer/scavenger"] = 1,
        ["tactics.multiplayer/skirmish"] = 4,
        [TacticsWorldIds.EditorGroup] = 1
    };

    /// <summary>
    ///     The catalog lists exactly the 128 shipped missions, every one with a map and none with a scene: 116 paths the game
    ///     loads and, beneath 12 of them, the archived copy each loose campaign file shadows; by layer, by group and by
    ///     container version as the census counts them; no archive fails to open; the editor's example reads its two wide
    ///     roster names.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsTheHundredAndTwentyEightMissions()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RetailMissions, catalog.Entries.Count);
        Assert.All(catalog.Entries, static entry =>
        {
            Assert.Equal(WorldEntryKind.Mission, entry.Kind);
            Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities);
            Assert.Equal(entry.Id, entry.Coordinates?.WorldId);
        });
        Assert.Equal(116, catalog.Entries.Count(static entry => entry.ParentId is null));
        var children = catalog.Entries.Where(static entry => entry.ParentId is not null).ToList();
        Assert.Equal(12, children.Count);
        Assert.All(children, static entry =>
        {
            Assert.StartsWith("tactics/mission/campaigns/missions/core/", entry.Id, StringComparison.Ordinal);
            Assert.Contains("@mis-core_", entry.Id, StringComparison.Ordinal);
        });
        Assert.Equal(RootGroups, catalog.RootGroups.Select(static group => group.Id));
        Assert.Equal(MultiplayerModes,
            catalog.GetSubgroups(TacticsWorldIds.MultiplayerGroup).Select(static group => group.Label));

        foreach (var (layer, count) in ByLayer)
        {
            var prefix = layer == "core" ? "core/" : layer + ": ";
            Assert.Equal(count, catalog.Entries.Count(entry => entry.Detail!.StartsWith(prefix, StringComparison.Ordinal)));
        }

        foreach (var (group, count) in ByGroup)
        {
            Assert.Equal(count, catalog.Entries.Count(entry => entry.GroupId == group));
        }

        Assert.Equal(98, catalog.Entries.Count(static entry => entry.Detail!.Contains(", v68, ", StringComparison.Ordinal)));
        Assert.Equal(30, catalog.Entries.Count(static entry => entry.Detail!.Contains(", v69, ", StringComparison.Ordinal)));
        Assert.True(catalog.TryGetEntry("tactics/mission/editor/ambientexample.mis", out var example));
        Assert.Contains(", teams 2, ", example.Detail, StringComparison.Ordinal);
        Assert.True(catalog.TryGetEntry(Mission01Id, out var mission01));
        Assert.StartsWith(
            "core/campaigns/missions/core/mission01.mis, v69, 429,697 bytes, teams 6, regions 4 x 4, tiles 17,671, " +
            "placed entities 152, loaded in place of the mis-core_A.bos copy", mission01.Detail, StringComparison.Ordinal);
        Assert.Equal(152L, mission01.ContentCount);
    }

    /// <summary>
    ///     Every mission builds a valid map whose tiles all resolve through the install's mount; over the 128 maps the markers
    ///     number the census exactly, category by category, with 688 zones and 11,412 regions.
    /// </summary>
    [Fact]
    public async Task EveryMission_BuildsAValidMap_WithTheCensusMarkers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var counts = new int[TacticsWorldLegend.Legend.Categories.Count];
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            Assert.Equal(0, map.UnresolvedTiles);
            Assert.Equal(entry.Id, map.Document.Coordinates.WorldId);
            foreach (var marker in map.Document.Layers.SelectMany(static layer => layer.Markers))
            {
                counts[marker.CategoryIndex]++;
            }
        }

        Assert.Equal(3_543, counts[TacticsWorldLegend.Actor]);
        Assert.Equal(607, counts[TacticsWorldLegend.Container]);
        Assert.Equal(604, counts[TacticsWorldLegend.Door]);
        Assert.Equal(1_332, counts[TacticsWorldLegend.SpawnPoint]);
        Assert.Equal(2_220, counts[TacticsWorldLegend.WayPoint]);
        Assert.Equal(4_417, counts[TacticsWorldLegend.Light]);
        Assert.Equal(1_729, counts[TacticsWorldLegend.OtherEntity]);
        Assert.Equal(688, counts[TacticsWorldLegend.Zone]);
        Assert.Equal(11_412, counts[TacticsWorldLegend.Region]);
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameRoot</c> names Fallout Tactics and the
    ///     install root, and its mount serves <c>campaigns\missions\core\mission01.mis</c> from the loose tree; the registry's
    ///     source over them (2D only) lists the 128 missions, maps that browsed file to the loose copy's entry, places its
    ///     picture and lattice where the census puts them, and describes its first actor from the census.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensMission01ThroughTheRegistry()
    {
        var root = RequireInstallRoot();
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.FalloutTactics, session.Profile?.Game);
        const string Browsed = @"campaigns\missions\core\mission01.mis";
        Assert.EndsWith("core", session.FileSystem.TryStat(Browsed)?.Source.TrimEnd('\\', '/'),
            StringComparison.OrdinalIgnoreCase);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.False(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.Equal(RetailMissions, catalog.Entries.Count);
        Assert.Equal(Mission01Id, source.EntryForAsset(Browsed));
        Assert.True(catalog.TryGetEntry(Mission01Id, out var mission01));

        var map = await source.LoadMapAsync(mission01, token);
        Assert.NotNull(map);
        var document = map.Document;
        var picture = Assert.Single(document.Layers.Single(static layer =>
            layer.Id == TacticsWorldMapBuilder.TilesLayerId).Rasters);
        Assert.Equal(new MapRectangle(-4032, -6071, 8066, 4034), picture.Bounds);
        Assert.Equal((4033, 2017), (picture.Image.Width, picture.Image.Height));
        var regions = document.Layers.Single(static layer => layer.Id == TacticsWorldMapBuilder.RegionsLayerId);
        Assert.Equal(TacticsWorldMapBuilder.RegionsLabel(128), regions.Label);
        Assert.Equal(16, regions.Markers.Count);
        Assert.Contains(document.Layers.Single(static layer => layer.Id == TacticsWorldMapBuilder.ZonesLayerId).Markers,
            static marker => marker.Label == "Start Point");

        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        var actor = TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, 2);
        Assert.Equal(new MapPoint(510, -3279),
            document.Layers.SelectMany(static layer => layer.Markers).Single(marker => marker.Id == actor).Position);
        Assert.True(elements.TryGetTarget(actor, out var target));
        var details = map.Describe!(target);
        Assert.Equal("CORE_raider", details.DisplayName);
        Assert.Contains(Property("Category", "Actors"), details.Properties);
        Assert.Contains(Property("Entity file", "entities/Actors/Raiders/raider_06_infbas.ent"), details.Properties);
        Assert.Contains(Property("Sprite", "sprites/characters/RaiderMale.spr"), details.Properties);
        Assert.Contains(Property("Position (x, height, z; tile units)", "429, 128, 344"), details.Properties);
        Assert.Contains(Property("Frame translation (quarter units, as stored)", "107.25, 32, 86"), details.Properties);
        Assert.Contains(Property("Frame rotation (rows, as stored)", "identity"), details.Properties);
        Assert.Contains(Property("Region (column, row)", "1, 1"), details.Properties);
        Assert.Contains(Property("Property bag", "39 properties"), details.Properties);
    }

    [Fact]
    public async Task OriginalCdSet_MountsCabinetAndSiblingArchivesInTheAppWorkflows()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string Build = "Fallout Tactics - Brotherhood of Steel (2001-3-7, PC - Final)";
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", Build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(Build));
        var disc1 = Path.GetFullPath(Path.Combine(root, "Disc 1"));
        var token = TestContext.Current.CancellationToken;

        Assert.Null(AssetBrowseSession.TryOpenGameRoot(Path.Combine(root, "Disc 2")));
        Assert.Null(AssetBrowseSession.TryOpenGameRoot(Path.Combine(root, "Disc 3")));
        Assert.Equal(disc1, TacticsDiscFileSystem.TryFindAnchorForContent(
            Path.Combine(root, "Disc 2", "cd2", "core", "mis-core_A.bos")));
        Assert.Equal(disc1, TacticsDiscFileSystem.TryFindAnchorForContent(
            Path.Combine(root, "Disc 3", "cd3", "core", "mis-core_E.bos")));
        Assert.Null(TacticsDiscFileSystem.TryFindAnchorForContent(Path.Combine(root, "Disc 2", "setup.exe")));
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.FalloutTactics, session.Profile?.Game);
        Assert.Equal(disc1, session.SourcePath);
        var mount = Assert.IsType<LayeredGameFileSystem>(session.FileSystem);
        var bosLayers = mount.Layers.Where(static layer => layer.Label.EndsWith(".bos", StringComparison.OrdinalIgnoreCase))
            .Select(static layer => Path.GetFileName(layer.Label)).ToArray();
        Assert.Equal(40, bosLayers.Length);
        Assert.Equal(bosLayers.Length, bosLayers.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        const string Mission = @"campaigns\missions\core\mission01.mis";
        var campaign = mount.TryStat(Mission);
        Assert.EndsWith("mis-core_A.bos", campaign?.Source, StringComparison.OrdinalIgnoreCase);
        const string Skirmish = @"missions\Skirmish\High Noon.mis";
        Assert.EndsWith("data1.hdr|core", mount.TryStat(Skirmish)?.Source, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(Assert.IsType<byte[]>(mount.TryReadAllBytes(Skirmish)));
        var generic = mount.TryReadAllBytesBounded(TacticsSpeechDictionary.GenericFile, 200_000);
        Assert.NotNull(generic);
        Assert.EndsWith("locale_0.bos", generic.Entry.Source, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(generic.Data);
        Assert.Equal(29_959, mount.EnumerateFiles("tiles/").Count());
        Assert.Equal(disc1, TacticsSpeechInstall.InstallRootOf(root));

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.Equal(115, catalog.Entries.Count);
        Assert.True(catalog.TryGetEntry(Mission01Id, out var mission));
        var map = await source.LoadMapAsync(mission, token);
        Assert.NotNull(map);
        var raster = Assert.Single(map.Document.Layers.Single(static layer =>
            layer.Id == TacticsWorldMapBuilder.TilesLayerId).Rasters);
        Assert.True(raster.Image.Width > 0 && raster.Image.Height > 0);
    }

    private static string RequireInstallRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(core));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout Tactics install root"));
        return root;
    }

    private static TacticsWorldSource OpenRetail()
    {
        return TacticsWorldSource.Open(RequireInstallRoot());
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
