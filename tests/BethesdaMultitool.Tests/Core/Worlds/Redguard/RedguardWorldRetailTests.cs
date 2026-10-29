using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Redguard world adapter on the retail Steam install, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, independent Python walks of the 27 <c>maps\*.RGM</c> chunk streams and WORLD.INI;
///         <c>TestOutput/redguard-world-adapter-20261008/receipts/rgm_census.json</c> and <c>retail_pins.json</c>): 29
///         worlds name 26 maps, ISLAND three times (1, 27, 28) and BRENNANS twice (29, 99); HIDEOUT is unregistered. Over
///         the 27 maps: MPOB 3,147 rows (2,208 objects of types 1 and 257, 73 entries and exits, 330 other point markers, 76
///         world entries, 160 emitters, 300 light objects), MPSO 4,161, MPSF 956, used MPMK 168, MPRP 29, WDNM 4,323 nodes;
///         MPSL as each map's plan document shows them (its first world's list and the world-0 kind) 1,531, and 234 on
///         ISLAND under world 27 or 28. Six plans place a terrain the install holds: START and HIDEINT (HIDEOUT.WLD), ISLAND
///         and EXTPALAC (ISLAND.WLD), NECRISLE, and the unregistered HIDEOUT's same-stem HIDEOUT.WLD.
///     </para>
///     <para>
///         ISLAND's start, by the adapter's rule the lowest used MPMK slot, is slot 0 at world (40816, -699, 41024): cell
///         (159, 95), feet 699 up, above RG.EXE's ground there, 680 (<c>marker_ground.py</c>). Ground samples on nonplanar
///         ISLAND quads (<c>retail_pins.py</c>, the RG-F2 plane computed in Python): world (21184, 44992) 80 and (21056,
///         44864) 60, where the bilinear patch gives 77.5 and 57.5 and the other diagonal 70 and 50.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardWorldRetailTests
{
    private const int RetailMaps = 27;
    private const int RetailWorldChildren = 5;

    /// <summary>The six exterior maps, by label.</summary>
    private static readonly string[] Exteriors = ["EXTPALAC", "HIDEINT", "HIDEOUT", "ISLAND", "NECRISLE", "START"];

    /// <summary>The worlds that open ISLAND.</summary>
    private static readonly string[] IslandWorlds = ["redguard/world/1", "redguard/world/27", "redguard/world/28"];

    /// <summary>The worlds that open BRENNANS.</summary>
    private static readonly string[] BrennansWorlds = ["redguard/world/29", "redguard/world/99"];

    /// <summary>
    ///     The catalog lists the 27 maps (all readable, all with both views), START first (world 0, WORLD.INI's
    ///     <c>start_world</c>), HIDEOUT last (unregistered), six exteriors, and the five world children of ISLAND (1, 27, 28)
    ///     and BRENNANS (29, 99); no world is orphaned.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryRetailMapAndWorld()
    {
        await using var source = OpenRetail();
        var result = await source.LoadCatalogResultAsync(TestContext.Current.CancellationToken);
        var catalog = result.Catalog;

        Assert.Equal(RetailMaps, result.Maps.Count);
        Assert.All(result.Maps.Values, static map => Assert.Null(map.Refusal));
        Assert.Equal(RetailMaps + RetailWorldChildren, catalog.Entries.Count);
        var maps = catalog.Entries.Where(static entry => entry.ParentId is null).ToList();
        Assert.Equal(RetailMaps, maps.Count);
        Assert.All(maps, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id));
        Assert.Equal("redguard/map/START", maps[0].Id);
        Assert.Equal("redguard/map/HIDEOUT", maps[^1].Id);
        Assert.Equal(Exteriors,
            maps.Where(static entry => entry.Kind == WorldEntryKind.Exterior).Select(static entry => entry.Label)
                .Order(StringComparer.Ordinal));
        Assert.Equal(IslandWorlds,
            catalog.GetChildren("redguard/map/ISLAND").Select(static child => child.Id));
        Assert.Equal(BrennansWorlds,
            catalog.GetChildren("redguard/map/BRENNANS").Select(static child => child.Id));
        Assert.DoesNotContain(catalog.Entries, static entry => entry.Capabilities == WorldCapabilities.None);
    }

    /// <summary>
    ///     Every map document (each map under its first world, plus ISLAND under 27 and 28 and BRENNANS under 99) builds a valid
    ///     map and scene in one frame; over the 27 plan documents the markers number the census exactly, category by
    ///     category, ISLAND under world 27 shows its own 234 lights, and exactly the six plans that place a terrain (the
    ///     census: START, HIDEINT, ISLAND, EXTPALAC, NECRISLE and HIDEOUT, the six exteriors) walk it as the ground collision
    ///     while the 21 others walk their meshes alone.
    /// </summary>
    [Fact]
    public async Task EveryEntry_BuildsAValidMapAndScene_WithTheCensusMarkers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var counts = new int[RedguardWorldLegend.Legend.Categories.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var grounded = new List<string>();
        var lights27 = -1;
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.True(scene.Document.Coordinates.HasSameFrame(map.Document.Coordinates), entry.Id);
            Assert.NotNull(scene.Document.StartPose);
            Assert.True(source.TryGetTarget(entry.Id, out var target));
            var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
            if (entry.Id == "redguard/world/27")
            {
                lights27 = markers.Count(static marker => marker.CategoryIndex == RedguardWorldLegend.Light);
            }

            if (entry.ParentId is not null || !seen.Add(target.Document!.Id))
            {
                continue;
            }

            foreach (var marker in markers)
            {
                counts[marker.CategoryIndex]++;
            }

            Assert.Null(scene.Document.Collision);
            Assert.Equal(scene.Level.Terrain is not null, scene.Document.GroundCollision is not null);
            if (scene.Document.GroundCollision is not null)
            {
                grounded.Add(entry.Label);
            }
        }

        Assert.Equal(RetailMaps, seen.Count);
        Assert.Equal(Exteriors, grounded.Order(StringComparer.Ordinal));
        Assert.Equal(234, lights27);
        Assert.Equal(2_208, counts[RedguardWorldLegend.Object]);
        Assert.Equal(73, counts[RedguardWorldLegend.Entrance]);
        Assert.Equal(330, counts[RedguardWorldLegend.PointMarker]);
        Assert.Equal(76, counts[RedguardWorldLegend.WorldEntry]);
        Assert.Equal(160, counts[RedguardWorldLegend.Emitter]);
        Assert.Equal(300, counts[RedguardWorldLegend.LightObject]);
        Assert.Equal(0, counts[RedguardWorldLegend.OtherObject]);
        Assert.Equal(4_161, counts[RedguardWorldLegend.Static]);
        Assert.Equal(956, counts[RedguardWorldLegend.Flat]);
        Assert.Equal(168, counts[RedguardWorldLegend.Marker] + counts[RedguardWorldLegend.Start]);
        Assert.Equal(1, counts[RedguardWorldLegend.Start]);
        Assert.Equal(29, counts[RedguardWorldLegend.Rope]);
        Assert.Equal(4_323, counts[RedguardWorldLegend.NavigationNode]);
        Assert.Equal(1_531, counts[RedguardWorldLegend.Light]);
    }

    /// <summary>
    ///     ISLAND opens at MPMK slot 0: document (40816 x 256, ., -41024 x 256), feet at 699 x 256 = 178,944 (above RG.EXE's
    ///     ground, 680 x 256 = 174,080), the eye at the camera target 116.6875 above them (29,872 units: 208,816); no full
    ///     collision, and RG.EXE's terrain over <c>scene.terrain</c> as the ground collision (the presenter composes it with
    ///     the meshes walked with Cyrus's body, <c>RedguardWalkRetailTests</c>); RG.EXE's ground plane matches the Python
    ///     RG-F2 samples, which the bilinear patch and the other diagonal miss.
    /// </summary>
    [Fact]
    public async Task Island_OpensAtItsFirstMarker_OverTheEnginesGround()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/ISLAND", out var island));

        var scene = await source.LoadSceneAsync(island, token);

        Assert.NotNull(scene);
        Assert.Equal(RedguardWorldStartKind.Marker, scene.Start.Kind);
        Assert.Equal(0, scene.Start.Ordinal);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(40_816 * 256f, pose.Position.X);
        Assert.Equal(-41_024 * 256f, pose.Position.Z);
        Assert.Equal(208_816f, pose.Position.Y);
        Assert.Null(scene.Document.Collision);
        Assert.Same(RedguardWalkMotion.Body, scene.Document.WalkBody);
        var terrain = scene.Level.Terrain;
        Assert.NotNull(terrain);
        var ground = scene.Document.GroundCollision;
        Assert.NotNull(ground);
        Assert.Equal("scene.terrain", ground.LayerSetId);
        Assert.Same(terrain, Assert.IsType<RedguardTerrainCollision>(ground.Provider).Terrain);
        Assert.True(scene.Document.CanWalk);
        Assert.Equal(680.0, RedguardTerrainCollision.WorldGround(terrain, 40_816, 41_024));
        Assert.Equal(80.0, RedguardTerrainCollision.WorldGround(terrain, 21_184, 44_992));
        Assert.Equal(60.0, RedguardTerrainCollision.WorldGround(terrain, 21_056, 44_864));
        Assert.Equal(10.0, RedguardTerrainCollision.WorldGround(terrain, 20_928, 44_992));
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameRoot</c> names Redguard and the data
    ///     root; the registry's source over them lists the 27 maps, finds ISLAND by its browsed file, describes MPMK slot 0
    ///     at world (40816, 699, 41024) in cell (159, 95), and its model, through the scene reader and the companions, is one
    ///     scene named ISLAND holding the terrain.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensIslandThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Redguard, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(RetailMaps, catalog.Entries.Count(static entry => entry.ParentId is null));
        Assert.True(catalog.TryGetEntry(source.EntryForAsset(@"maps\ISLAND.RGM")!, out var island));
        var map = await source.LoadMapAsync(island, token);
        Assert.NotNull(map);
        Assert.True(map.ResolveElements()!.TryGetTarget(
            RedguardWorldLegend.Element(RedguardWorldLegend.Marker, 0), out var target));
        var details = map.Describe!(target);
        Assert.Contains(new KeyValuePair<string, string>("World position (x, height, z)", "40816, 699, 41024"),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("WLD cell (x, z)", "159, 95"), details.Properties);

        var scene = await source.LoadSceneAsync(island, token);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.Document.Instances);
        var model = await scene.Document.Content!.LoadModelAsync("redguard/map/ISLAND", token);
        Assert.NotNull(model);
        var whole = model.Scenes[model.DefaultSceneIndex];
        Assert.Equal("ISLAND", whole.Name);
        Assert.All(model.Scenes.Skip(1), part => Assert.Subset(whole.RootNodeIndices.ToHashSet(),
            part.RootNodeIndices.ToHashSet()));
        Assert.Single(model.Nodes, static node => node.Name == "terrain");
    }

    private static RedguardWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, RedguardWorldIni.FileName)),
            RealAssetPaths.SkipMessage("WORLD.INI"));
        return RedguardWorldSource.Open(root);
    }
}
