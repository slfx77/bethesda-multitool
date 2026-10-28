using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Battlespire world adapter on the retail Steam install, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-08, independent Python walks of BS6.BSA, the loose levels and LEVELS.TXT that restate the
///         chunk grammar and the marker tests; <c>TestOutput/battlespire-world-adapter-20261008/receipts/bs6_census.json</c>
///         and <c>catalog_pins.json</c>): BS6.BSA holds 47 entries, 45 levels, the text ADR.TXT and the entry C, which opens
///         with GNRL and does not read; GAMEDATA holds three loose levels, DMKA, DMOG and DMZR (3D.BS6 is a BSA). Over the 48
///         levels: 7,572 OBJD, 1,554 LITD, 2,384 FLAD of which 90 are drawn and 2,294 markers: start 63, rstart 168, bstart
///         168, restart 308, trigger 1, stuff 376, monster1 1,115, monster2 9, user 86. LEVELS.TXT (sha256 8c237b7b...e930)
///         has 17 lines naming 16 levels, DMKK on lines 12 and 13; it names no level the install lacks. INSHIP, JULIAN and
///         L4NEW have no start, restart, rstart or bstart marker.
///     </para>
///     <para>
///         L1 opens at FLAD 0, its first start marker, POSI (-11, -61, -507) (<c>start_ground.json</c>: 61 world units
///         above the first surface under it), its feet dropped 61 onto that surface (y 0) as GAME.EXE's LoadMap drops them
///         (verifier v03: feet 0) and the eye 72 above (<see cref="BattlespireStartDropRetailTests" /> pins all seven
///         single-player starts). L9 has no start marker and opens at FLAD 19, its first restart, POSI (-236, -208, -734).
///         L1's up-facing surfaces span map x -5,904 to 5,569 and y -7,104 to 7,168 (<c>plan_census.json</c>, the placed
///         meshes in GAME.EXE's frame through the chirality work's independent mesh walk; every one of L1's 458 placements
///         resolves in the scene reader's retail verification): a mirrored map would put the top edge at -7,168 or the left
///         edge at -5,569.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireWorldRetailTests
{
    private const int RetailLevels = 48;

    /// <summary>The levels LEVELS.TXT names, in the order of their first line.</summary>
    private static readonly string[] TableLevels =
    [
        "battlespire/level/L1", "battlespire/level/L3", "battlespire/level/L2", "battlespire/level/L4",
        "battlespire/level/L5", "battlespire/level/L6", "battlespire/level/L8", "battlespire/level/L9",
        "battlespire/level/L10", "battlespire/level/L11", "battlespire/level/DMNN", "battlespire/level/DMKK",
        "battlespire/level/DMSC", "battlespire/level/DMOG", "battlespire/level/DMKA", "battlespire/level/DMZR"
    ];

    /// <summary>DMKK's two LEVELS.TXT lines.</summary>
    private static readonly string[] DmkkLines = ["battlespire/levels-txt/12", "battlespire/levels-txt/13"];

    /// <summary>The marker kinds' totals over the 48 levels, in the loader's test order.</summary>
    private static readonly int[] MarkerTotals = [63, 168, 168, 308, 1, 376, 1_115, 9, 86];

    /// <summary>The levels with no start-like marker.</summary>
    private static readonly string[] Overviews =
        ["battlespire/level/INSHIP", "battlespire/level/JULIAN", "battlespire/level/L4NEW"];

    /// <summary>
    ///     The catalog lists the 48 levels, all with both views: the 16 LEVELS.TXT names first, in its order, L1 labeled
    ///     "Lv1 The Weir Gate" with BLVL 0x2200001F (BS6.BSA entry 31) and the settings of line 1, DMKK labeled by its stem
    ///     with its foggy and night lines as children; then the 32 others; and the one unreadable entry, C.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryRetailLevel()
    {
        await using var source = OpenRetail();
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var levels = catalog.Entries.Where(static entry => entry.Kind == WorldEntryKind.Level && entry.ParentId is null)
            .ToList();
        Assert.Equal(RetailLevels, levels.Count);
        Assert.All(levels, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id));
        Assert.Equal(TableLevels, catalog.GetEntries(BattlespireWorldIds.TableGroup).Select(static entry => entry.Id));
        Assert.Equal(RetailLevels - TableLevels.Length, catalog.GetEntries(BattlespireWorldIds.OtherGroup)
            .Count(static entry => entry.Kind == WorldEntryKind.Level));
        var l1 = Assert.Single(levels, static entry => entry.Id == "battlespire/level/L1");
        Assert.Equal("Lv1 The Weir Gate", l1.Label);
        Assert.StartsWith(
            "L1.BS6 in BS6.BSA (entry 31, BLVL 0x2200001F), LEVELS.TXT line 1 (Lv1: far 1336, flags NNF, haze 555, " +
            "ambient 1024)", l1.Detail, StringComparison.Ordinal);
        Assert.Equal("DMKK", Assert.Single(levels, static entry => entry.Id == "battlespire/level/DMKK").Label);
        Assert.Equal(DmkkLines, catalog.GetChildren("battlespire/level/DMKK").Select(static child => child.Id));
        Assert.Equal("Cf1 Castle flag capture (night)", catalog.GetChildren("battlespire/level/DMKK")[1].Label);
        var unreadable = Assert.Single(catalog.Entries, static entry => entry.Capabilities == WorldCapabilities.None);
        Assert.Equal("C", unreadable.Label);
        Assert.Equal("battlespire/bs6-entry/2", unreadable.Id);
        Assert.DoesNotContain(catalog.Entries, static entry => entry.Label == "ADR.TXT");
    }

    /// <summary>
    ///     Every level builds a valid map, with a floor plan, and a scene in one frame; over the 48 the markers number the
    ///     census exactly, category by category, and every level but INSHIP, JULIAN and L4NEW has a start pose.
    /// </summary>
    [Fact]
    public async Task EveryLevel_BuildsAMapAndScene_WithTheCensusMarkers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var counts = new int[BattlespireWorldLegend.Legend.Categories.Count];
        var overviews = new List<string>();
        var levels = 0;
        foreach (var entry in catalog.Entries.Where(static entry => entry.Kind == WorldEntryKind.Level &&
                                                                    entry.ParentId is null))
        {
            var map = await source.LoadMapAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.True(scene.Document.Coordinates.HasSameFrame(map.Document.Coordinates), entry.Id);
            Assert.True(map.Plan is not null, entry.Id + ": " + map.PlanReason);
            if (scene.Document.StartPose is null)
            {
                overviews.Add(entry.Id);
            }

            foreach (var marker in map.Document.Layers.SelectMany(static layer => layer.Markers))
            {
                counts[marker.CategoryIndex]++;
            }

            levels++;
        }

        Assert.Equal(RetailLevels, levels);
        Assert.Equal(MarkerTotals, counts.Take(BattlespireWorldLegend.MarkerKinds));
        Assert.Equal(90, counts[BattlespireWorldLegend.DrawnFlat]);
        Assert.Equal(7_572, counts[BattlespireWorldLegend.Placement]);
        Assert.Equal(1_554, counts[BattlespireWorldLegend.Light]);
        Assert.Equal(Overviews, overviews.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     L1 opens at its first start marker, FLAD 0, POSI (-11, -61, -507), the feet dropped onto the floor at y 0 and the
    ///     eye 72 above: document (-2,816, 18,432, 129,792) (the eye at the marker, BMT before, was 15,616 high); its floor
    ///     plan's top-left corner is map (-5,904, -7,104), where the census puts L1's up-facing surfaces (a mirrored map would
    ///     not).
    /// </summary>
    [Fact]
    public async Task L1_OpensAtItsStart_OverItsFloorPlan()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/L1", out var l1));

        var scene = await source.LoadSceneAsync(l1, token);
        var map = await source.LoadMapAsync(l1, token);

        Assert.NotNull(scene);
        Assert.Equal(BattlespireWorldStartKind.Start, scene.Start.Kind);
        Assert.Equal(0, scene.Start.FlatOrdinal);
        Assert.Equal(0d, scene.Start.FeetHeight);
        Assert.Equal(new Vector3(-2_816, 18_432, 129_792), scene.Document.StartPose?.Position);
        Assert.NotNull(map);
        var plan = map.Plan;
        Assert.NotNull(plan);
        Assert.Equal(-5_904d, plan.Raster.Bounds.X, 0.5);
        Assert.Equal(-7_104d, plan.Raster.Bounds.Y, 0.5);
        Assert.InRange(plan.Raster.Bounds.Right, 5_568.5, 5_569 + plan.UnitsPerPixel);
        Assert.InRange(plan.Raster.Bounds.Bottom, 7_167.5, 7_168 + plan.UnitsPerPixel);
    }

    /// <summary>
    ///     Explore's own path reaches the source: <c>AssetBrowseSession.TryOpenGameRoot</c> on the install root names
    ///     Battlespire; the registry's source over it lists the 48 levels, finds L9 by its browsed BS6.BSA entry, describes
    ///     the restart marker it opens at (FLAD 19, world position (-236, 208, -734)), and its model, through the scene reader
    ///     and the companions, is one scene named L9 holding its 15 placements. The source opens with the palette light
    ///     registry attached, so the model is drawn by palette light programs and each placement node carries its record's
    ///     placement name (OBJD category 11), not the unlit read's <c>object:k</c> (the near miss: a source that drew the
    ///     variants).
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensL9ThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var root = Path.GetDirectoryName(gameData);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Battlespire install root"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Battlespire, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(RetailLevels, catalog.Entries.Count(static entry => entry.Kind == WorldEntryKind.Level &&
                                                                         entry.ParentId is null));
        Assert.True(catalog.TryGetEntry(source.EntryForAsset(@"GAMEDATA\BS6.BSA\L9.BS6")!, out var l9));
        Assert.Equal("Dm1 Deathmatch level 1", l9.Label);
        var map = await source.LoadMapAsync(l9, token);
        Assert.NotNull(map);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        var restart = BattlespireWorldLegend.Element(3, 19);
        Assert.True(elements.TryGetTarget(restart, out var target));
        var details = map.Describe!(target);
        Assert.Contains(new KeyValuePair<string, string>("World position (x, height, z)", "-236, 208, -734"),
            details.Properties);

        var scene = await source.LoadSceneAsync(l9, token);
        Assert.NotNull(scene);
        var model = await scene.Document.Content!.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey,
            token);
        Assert.NotNull(model);
        Assert.Equal("L9", model.Scenes[model.DefaultSceneIndex].Name);
        Assert.Equal(15, model.Nodes.Count(static node =>
            WorldScenePlacementName.TryParse(node.Name, out var instance, out var ordinal) && ordinal == 0 &&
            instance >> 56 == Bs6ScenePaletteLight.PlacementCategory));
        Assert.DoesNotContain(model.Nodes, static node => node.Name.StartsWith("object:", StringComparison.Ordinal));
        Assert.Contains(model.Materials, static material => material.Source?.PaletteLight is not null);
    }

    private static BattlespireWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        return BattlespireWorldSource.Open(gameData);
    }
}
