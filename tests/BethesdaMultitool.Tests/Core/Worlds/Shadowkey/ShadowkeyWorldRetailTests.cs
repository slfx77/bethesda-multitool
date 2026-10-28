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
///         FormIDs and start cells (<c>retail_pins.json</c>, the record source's documented hash and the adapter's documented
///         start rule computed in Python): azra SZON 0x487109B2, SENT row 0 0x499B2000, STRG row 0 0x4A9B2000; starts azra
///         cell (63, 63) feet -2,176, crypt1 (64, 63) feet 0, ffarena (31, 31) feet -2,560, each clearing the 819.3-unit eye.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyWorldRetailTests
{
    private const int RetailZones = 21;

    /// <summary>The eye Shared derives for the reader's units (<c>retail_pins.json</c>, eyeHeight).</summary>
    private const float EyeHeight = 819.30237f;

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

        Assert.Equal(5_507, counts[ShadowkeyWorldLegend.Prop]);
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
    ///     The start rule lands where the Python computation of the same rule lands: azra cell (63, 63) with feet -2,176,
    ///     crypt1 (64, 63) (its (63, 63) fails the rule) with feet 0, ffarena (31, 31) with feet -2,560; the eye an eye
    ///     height above the feet at the cell's center.
    /// </summary>
    [Fact]
    public async Task StartCells_FollowTheDocumentedRule()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await AssertStartAsync(source, catalog, "azra", 63, 63, -2_176, token);
        await AssertStartAsync(source, catalog, "crypt1", 64, 63, 0, token);
        await AssertStartAsync(source, catalog, "ffarena", 31, 31, -2_560, token);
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
        Assert.True(elements.TryGetTarget(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, 0),
            out var triggerTarget));
        var trigger = map.Describe(triggerTarget);
        Assert.Equal("ghasts", trigger.DisplayName);
        Assert.Contains(Property("Tiles (x, y)", "58 to 65, 8 to 11 (8 x 4 tiles)"), trigger.Properties);
        Assert.Contains(Property("Record", "STRG 0x4A9B2000"), trigger.Properties);

        Assert.True(catalog.TryGetEntry("shadowkey/zone/ffarena", out var ffarena));
        var scene = await source.LoadSceneAsync(ffarena, token);
        Assert.NotNull(scene);
        var instance = Assert.Single(scene.Document.Instances);
        var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
        Assert.NotNull(model);
        // ffarena's 41 .ent rows less its two id-1 rows, the camera start InitLevel reads (0x10025C64), not entities.
        Assert.Equal(39, model.Nodes.Count(static node => node.Name.StartsWith("ent:", StringComparison.Ordinal)));
        Assert.Single(model.Nodes, static node => node.Name == "terrain");
        Assert.Single(model.Nodes, static node => node.Name == "sky");
    }

    private static async Task AssertStartAsync(ShadowkeyWorldSource source, WorldCatalog catalog, string stem,
        int column, int row, float feet, CancellationToken token)
    {
        Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        Assert.Equal((column, row, true), (scene.Start.Column, scene.Start.Row, scene.Start.ClearsEye));
        Assert.Equal(feet, scene.Start.Feet);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal((column + 0.5f) * 256, pose.Position.X);
        Assert.Equal((row + 0.5f) * 256, pose.Position.Y);
        Assert.InRange(pose.Position.Z, feet + EyeHeight - 0.01f, feet + EyeHeight + 0.01f);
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
