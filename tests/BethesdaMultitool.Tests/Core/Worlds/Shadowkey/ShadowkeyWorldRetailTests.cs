using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Shadowkey world adapter on the retail application directory, against
///     figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, independent little-endian Python walks of the 21 zones' files and
///         <c>entities.txt</c>; <c>TestOutput/shadowkey-world-adapter-20261008/receipts/zone_census.json</c>): 8,258
///         placements, every one resolving to a model its zone loads, by <c>entities.txt</c> kind 1 5,507, 2 1,532, 3 30, 5
///         1, 7 9, 8 570, 10 39, 11 559, 12 11; 256 trigger rectangles, none degenerate; 7 paths holding 86 points, three
///         of them with points; azra 282 placements and 17 triggers, its row 0 at raw (15142, 30960, -6008) naming
///         entity 85 (<c>!gryphon</c>, kind 1) with script <c>gryphon</c>, its trigger 0 <c>ghasts</c> over tiles 58 to 65,
///         8 to 11; ffarena 64 x 64 with 41 placements. The <c>.zmp</c> headers name four zones in mixed case.
///     </para>
///     <para>
///         FormIDs (<c>retail_pins.json</c>, the record source's documented hash computed in Python): azra SZON 0x487109B2,
///         SENT row 0 0x499B2000, STRG row 0 0x4A9B2000. Starts (2026-10-28, the verifier's readers through
///         <c>TestOutput/shadowkey-script-state-20261027/design/pins.py</c>): the last entity-id-1 row, azra row 216 feet
///         (30346, 11904, -3840) yaw 25600, crypt3 row 32 feet (2030, 29068, -3) yaw -31314, ffarena row 2 feet (6150, 7658,
///         840) yaw 32755 (its row 1's pitch -50 superseded). The 42 id-1 rows (entities.txt id 1 is !EMPTY_CHEST, kind 1)
///         are the player start, so the props are 5,465 (review D-5), and the 49 arrivals are their own category.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyWorldRetailTests
{
    private const int RetailZones = 21;

    /// <summary>The game's standing eye above the feet (world+0x1A, R12).</summary>
    private const float EyeHeight = 650f;

    /// <summary>BMT's former eye, Shared's 1.6 m default at the reader's units (<c>retail_pins.json</c>).</summary>
    private const float FormerEyeHeight = 819.30237f;

    /// <summary>The zones in natural stem order.</summary>
    private static readonly string[] ZoneOrder =
    [
        "azra", "broken1", "broken2", "crypt1", "crypt2", "crypt3", "delfhide", "drgnfld", "dstar_e", "dstar_w",
        "erthcave", "fearfrst", "ffarena", "ghstpass", "glaciercrawl", "lakvan", "lothcav", "raiders", "snowline",
        "stouttp", "twilite"
    ];

    /// <summary>The four labels the <c>.zmp</c> headers spell in mixed case.</summary>
    private static readonly string[] MixedCaseLabels = ["Crypt3", "GhstPass", "GlacierCrawl", "LothCav"];

    /// <summary>
    ///     The catalog lists the 21 zones in natural stem order, every one with both views and the frame of its identity,
    ///     labeled by its <c>.zmp</c> header; azra's detail counts its census placements and triggers and names its SZON
    ///     FormID, and ffarena is the one 64 x 64 grid.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsTheTwentyOneZones()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ZoneOrder.Select(static stem => "shadowkey/zone/" + stem),
            catalog.Entries.Select(static entry => entry.Id));
        Assert.All(catalog.Entries, static entry =>
        {
            Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id);
            Assert.Equal(entry.Id, entry.Coordinates?.WorldId);
        });
        Assert.Equal(MixedCaseLabels,
            catalog.Entries.Select(static entry => entry.Label).Where(static label => label.Any(char.IsUpper))
                .Order(StringComparer.Ordinal));
        Assert.True(catalog.TryGetEntry("shadowkey/zone/azra", out var azra));
        Assert.Contains("placements 282, triggers 17", azra.Detail, StringComparison.Ordinal);
        Assert.Contains("SZON 0x487109B2", azra.Detail, StringComparison.Ordinal);
        Assert.Equal(282L, azra.ContentCount);
        Assert.Single(catalog.Entries, static entry => entry.Detail!.Contains("64 x 64 tiles", StringComparison.Ordinal));
        Assert.Equal(RetailZones, catalog.Entries.Count(static entry =>
            entry.Detail!.Contains(" x ", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Every zone builds a valid map and scene in one frame with a start pose, the map showing the game-colored floor
    ///     plan first (every zone's <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c> read); over the 21 maps the markers number the
    ///     census exactly, category by category, with 256 trigger areas and the three non-empty paths' lines.
    /// </summary>
    [Fact]
    public async Task EveryZone_BuildsAValidMapAndScene_WithTheCensusMarkers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var counts = new int[ShadowkeyWorldLegend.Legend.Categories.Count];
        var areas = 0;
        var lines = 0;
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.True(scene.Document.Coordinates.HasSameFrame(map.Document.Coordinates), entry.Id);
            Assert.NotNull(scene.Document.StartPose);
            Assert.True(scene.Start.ClearsEye, entry.Id);
            var first = map.Document.Layers[0];
            Assert.True(first.Id == ShadowkeyWorldMapBuilder.FloorPlanLayerId && first.Visible,
                entry.Id + ": the first layer is " + first.Id + " (" + first.Label + "), not the shown floor plan");
            foreach (var marker in map.Document.Layers.SelectMany(static layer => layer.Markers))
            {
                counts[marker.CategoryIndex]++;
            }

            areas += map.Document.Layers.Single(static layer => layer.Id == ShadowkeyWorldMapBuilder.TriggersLayerId)
                .Shapes.Count;
            lines += map.Document.Layers.Single(static layer => layer.Id == ShadowkeyWorldMapBuilder.PathsLayerId)
                .Shapes.Count;
        }

        Assert.Equal(5_465, counts[ShadowkeyWorldLegend.Prop]);
        Assert.Equal(42, counts[ShadowkeyWorldLegend.PlayerStart]);
        Assert.Equal(49, counts[ShadowkeyWorldLegend.Arrival]);
        Assert.Equal(1_532, counts[ShadowkeyWorldLegend.Creature]);
        Assert.Equal(31, counts[ShadowkeyWorldLegend.Item]);
        Assert.Equal(9, counts[ShadowkeyWorldLegend.Merchant]);
        Assert.Equal(570, counts[ShadowkeyWorldLegend.Container]);
        Assert.Equal(39, counts[ShadowkeyWorldLegend.Trap]);
        Assert.Equal(559, counts[ShadowkeyWorldLegend.Door]);
        Assert.Equal(11, counts[ShadowkeyWorldLegend.TrappedDoorOrChest]);
        Assert.Equal(0, counts[ShadowkeyWorldLegend.OtherKind]);
        Assert.Equal(0, counts[ShadowkeyWorldLegend.Unresolved]);
        Assert.Equal(256, counts[ShadowkeyWorldLegend.Trigger]);
        Assert.Equal(86, counts[ShadowkeyWorldLegend.PathPoint]);
        Assert.Equal(256, areas);
        Assert.Equal(3, lines);
    }

    /// <summary>
    ///     Every zone opens at its last entity-id-1 row, as InitLevel places the camera with no arrival pending (owner call
    ///     O1): azra row 216, feet (30346, 11904, -3840), eye -3190, yaw 25600 (a new game opens here); crypt3 row 32, yaw
    ///     -31314; ffarena row 2, pitch 0 (its row 1's -50 is superseded: the near miss of first-wins). The eye stands 650
    ///     above the feet (near miss: Shared's 819.3) at the row's raw position.
    /// </summary>
    [Fact]
    public async Task Starts_AreTheLastStartRows()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await AssertStartAsync(source, catalog, "azra", 216, 30_346, 11_904, -3_840, 25_600, token);
        await AssertStartAsync(source, catalog, "crypt3", 32, 2_030, 29_068, -3, -31_314, token);
        var ffarena = await AssertStartAsync(source, catalog, "ffarena", 2, 6_150, 7_658, 840, 32_755, token);
        Assert.Equal(0, ffarena.Pitch);
        Assert.Equal(new[] { 1 }, ffarena.SupersededRows);
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameRoot</c> names Shadowkey and the
    ///     application directory; the registry's source over them lists the 21 zones, finds azra by its browsed <c>.zmp</c>,
    ///     describes azra's row 0 and trigger 0 from the census, and composes ffarena's model through the zone reader: one
    ///     helper root per placement (41), the terrain and the sky.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensAzraThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Shadowkey, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.True(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(RetailZones, catalog.Entries.Count);
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("azra.zmp")!, out var azra));
        var map = await source.LoadMapAsync(azra, token);
        Assert.NotNull(map);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        var placement = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 0);
        Assert.Equal(new MapPoint(15_142, -30_960), map.Document.Layers.SelectMany(static layer => layer.Markers)
            .Single(marker => marker.Id == placement).Position);
        Assert.True(elements.TryGetTarget(placement, out var target));
        var row = map.Describe!(target);
        Assert.Equal("gryphon", row.DisplayName);
        Assert.Contains(Property("Category", "Static props"), row.Properties);
        Assert.Contains(Property("Raw position (24.8)", "15142, 30960, -6008"), row.Properties);
        Assert.Contains(Property("Record", "SENT 0x499B2000"), row.Properties);
        Assert.Contains(Property("Entity", "id 85: !gryphon (kind 1, static prop)"), row.Properties);
        Assert.Contains(Property("Definition record", "SDEF 0x79000055 (Entity0085)"), row.Properties);
        Assert.True(elements.TryGetTarget(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, 0),
            out var triggerTarget));
        var trigger = map.Describe(triggerTarget);
        Assert.Equal("ghasts -> GhstPass", trigger.DisplayName);
        Assert.Contains(Property("Tiles (x, y)", "columns 58 to 64, rows 117 to 119 (stored 58, 8, 65, 11; the game " +
                                                 "tests x0 <= column < x1, H - y1 <= row < H - y0)"), trigger.Properties);
        Assert.Contains(Property("Record", "STRG 0x4A9B2000"), trigger.Properties);

        Assert.True(catalog.TryGetEntry("shadowkey/zone/ffarena", out var ffarena));
        var scene = await source.LoadSceneAsync(ffarena, token);
        Assert.NotNull(scene);
        // The zone geometry, then ffarena's 41 .ent rows less its two id-1 rows (the player start, not entities), each
        // its own instance; 10 (slot, skin) keys and the zone's.
        Assert.Equal(40, scene.Document.Instances.Count);
        var terrain = scene.DescribeElement!(ShadowkeyWorldLegend.GeometryElement);
        Assert.NotNull(terrain);
        Assert.Contains(Property("Ambient requests (Init)", "battle2.ogg | PlayAmbient(69, 100) | ffarena.s:10"),
            terrain.Properties);
        Assert.Equal(11, scene.Document.Instances.Select(static instance => instance.ModelKey).Distinct().Count());
        var crystal = scene.DescribeElement!(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 0));
        Assert.NotNull(crystal);
        Assert.Contains(Property("Record", "SENT 0x49E89000"), crystal.Properties);
        Assert.Contains(Property("Definition record", "SDEF 0x79000421 (Entity1057)"), crystal.Properties);
        var model = await scene.Document.Content!.LoadModelAsync(scene.Document.Instances[0].ModelKey, token);
        Assert.NotNull(model);
        Assert.DoesNotContain(model.Nodes, static node => node.Name.StartsWith("ent:", StringComparison.Ordinal));
        Assert.Single(model.Nodes, static node => node.Name == "terrain");
        Assert.Single(model.Nodes, static node => node.Name == "sky");
    }

    private static async Task<ShadowkeyWorldStart> AssertStartAsync(ShadowkeyWorldSource source, WorldCatalog catalog,
        string stem, int row, int x, int y, int feet, int yaw, CancellationToken token)
    {
        Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var start = scene.Start;
        Assert.Equal((ShadowkeyStartKind.EntityRecord, (int?)row, x, y, yaw, true),
            (start.Kind, start.EntityRow, start.RawX, start.RawY, start.Yaw, start.ClearsEye));
        Assert.Equal(feet, start.Feet);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new System.Numerics.Vector3(x, y, feet + EyeHeight), pose.Position);
        Assert.NotEqual(feet + FormerEyeHeight, pose.Position.Z);
        return start;
    }

    private static ShadowkeyWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return ShadowkeyWorldSource.Open(root);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
