using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Brotherhood of Steel world adapter on both discs, each opened the way
///     Explore opens it (<see cref="ExploreSourcePlanner" />, then <see cref="BethesdaBrowseSource.Open" />) and handed to
///     the registry as Explore &gt; Maps hands it (<see cref="ClassicWorldAdapters.TryOpen" /> with the session's profile and
///     source path), against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         The census (2026-10-13, independent Python walks of the PS2 build tree and the Xbox <c>extracted</c> tree, the
///         package's <c>scratch/bos-world</c> scripts): 54 level directories on each disc (C1 21, C2 10, C3 22, T 1); each
///         level's string database names its record (54 of 54 on each), equal to the S1 two-hash long name wherever that
///         resolves; Xbox LAB_2b's world tag (0x2236EEA3) is not a section of its level clump. Every PS2 level has exactly one
///         Player1 placement with a <c>default</c> property (54 of 54, among 1 to 6 Player1 placements).
///     </para>
///     <para>
///         The starts (the walk verifier, TestOutput/bos-walk-re-verify-20261013, against the shipped code in an R5900
///         interpreter: 216 of 216 start values; reproduced from the C# by the package's
///         <c>scratch/bos-world/walk_mirror.py</c>, which also agrees with the verifier's mirrors on 1,242 of 1,242 retail
///         floor searches and 1,062 of 1,062 sweeps): the floor search at 22.68 finds ground at all 54 default starts.
///     </para>
///     <para>
///         Pins: T_GAZ's default Player1 is placement 6 at float bits (0x42778057, 0xC45E7984), stored z -3.9E-05, angle 16384,
///         on floor 0; its world holds 185 elements and 172 ground records. WARE_1's is placement 191, where the point query's
///         two records answer -2,000 (listed first) and 0, and the floor is 0. BAR's is placement 80, where the point query
///         matches nothing and the floor search finds walkable ground at 0 within 0.69.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelWorldRetailTests
{
    private const int Levels = 54;

    /// <summary>Entries per chapter group, in catalog order (C1, C2, C3, T).</summary>
    private static readonly int[] ChapterCounts = [21, 10, 22, 1];

    private static readonly string[] ChapterLabels = ["Chapter 1 (C1)", "Chapter 2 (C2)", "Chapter 3 (C3)", "T"];

    /// <summary>
    ///     The walk verifier's start table (its out/starts.json, 216 of 216 against the shipped code, reproduced by this
    ///     package's scratch/bos-world/walk_mirror.py from the C#): per PS2 level directory, at its default Player1's x and y,
    ///     the floor search at 22.68, at 24 and at 5, and the point query (IEEE float32 to nearest, the interpreter's mode;
    ///     null where it matches nothing).
    /// </summary>
    private static readonly Dictionary<string, (int Floor, int Radius24, int Radius5, int? Point)> StartTable =
        new(StringComparer.Ordinal)
        {
            ["BAR"] = (0, 0, 0, null),
            ["BRDG_1"] = (0, 0, 0, 0),
            ["BRDG_2"] = (0, 0, 0, 0),
            ["CRB_1A"] = (1, 1, 0, 0),
            ["CRB_1B"] = (2, 2, 1, 1),
            ["CRB_2"] = (1, 1, 0, 0),
            ["CRB_3"] = (2, 2, 0, 0),
            ["CRB_4"] = (3, 3, 1, 1),
            ["CRB_5"] = (1, 2, 1, 1),
            ["CRB_6"] = (1, 1, 0, 0),
            ["CRTR_1"] = (1, 1, 0, 0),
            ["CRTR_2"] = (1, 1, 0, 0),
            ["CRTR_B"] = (2, 2, 0, 0),
            ["DCKS_1"] = (11, 11, 9, 7),
            ["DCKS_2"] = (1, 1, 1, 1),
            ["DCKS_3"] = (1, 1, 0, 0),
            ["DCKS_B"] = (2, 2, 1, 1),
            ["FACL_1"] = (0, 0, -1, -1),
            ["FACL_2"] = (0, 0, -1, -1),
            ["FACL_3"] = (0, 0, 0, 0),
            ["FACL_B"] = (0, 0, 0, 0),
            ["GARDEN"] = (0, 0, 0, 0),
            ["LAB_1"] = (0, 0, 0, 0),
            ["LAB_1B"] = (-1, -1, -1, -1),
            ["LAB_2A"] = (0, 0, 0, 0),
            ["LAB_2B"] = (0, 0, 0, 0),
            ["LAB_3A"] = (-1, -1, -1, -1),
            ["LAB_3B"] = (0, 0, 0, 0),
            ["LAB_4"] = (0, 0, 0, 0),
            ["LAB_BA"] = (0, 0, 0, 0),
            ["LAB_BB"] = (0, 0, 0, 0),
            ["MILL_1"] = (0, 0, 0, 0),
            ["MILL_2"] = (1, 1, 0, 0),
            ["MILL_3"] = (0, 0, 0, 0),
            ["MILL_4"] = (0, 0, 0, 0),
            ["MILL_B"] = (1, 1, 0, 0),
            ["PIT"] = (1, 1, 0, 0),
            ["RESD_1"] = (0, 0, 0, 0),
            ["RESD_2"] = (-1, 1, -1, -1),
            ["RESD_3"] = (0, 0, 0, 0),
            ["RESD_B"] = (13, 13, 0, 0),
            ["RINS_1"] = (25, 25, 23, 18),
            ["RINS_2"] = (120, 120, 120, 120),
            ["RINS_3"] = (120, 120, 120, 120),
            ["RINS_B"] = (0, 0, -4, -4),
            ["TUTOR"] = (1, 1, 0, 0),
            ["T_GAZ"] = (0, 0, 0, 0),
            ["VTWR_1"] = (0, 0, 0, null),
            ["VTWR_2"] = (0, 0, 0, 0),
            ["VTWR_B"] = (0, 0, 0, 0),
            ["WARE_1"] = (0, 0, 0, 0),
            ["WARE_2"] = (0, 0, 0, 0),
            ["WARE_3"] = (120, 120, 120, 120),
            ["WARE_B"] = (0, 0, 0, 0)
        };

    /// <summary>
    ///     ⚑ The PS2 build folder: Explore recognizes it as Brotherhood of Steel, Maps gets the adapter, and the catalog lists
    ///     the 54 levels under the four chapter groups, every one with its map and its scene (each world is a section of its
    ///     level clump and holds its automap), labeled by the long name its database names and its code.
    /// </summary>
    [Fact]
    public async Task Ps2BuildFolder_CatalogsTheFiftyFourLevels()
    {
        var build = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(build, token));
        await using var source = OpenWorld(browse.Session);

        var catalog = await source.LoadCatalogAsync(token);

        AssertChapters(catalog);
        Assert.All(catalog.Entries,
            static entry => Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));
        Assert.Equal("BAR", Label(catalog, "bos/level/data/c1/bar"));
        Assert.Equal("CRATER_1 (CRTR_1)", Label(catalog, "bos/level/data/c1/crtr_1"));
        Assert.Equal("CARB_1a (CRB_1A)", Label(catalog, "bos/level/data/c1/crb_1a"));
        Assert.Equal("TUTORIAL (TUTOR)", Label(catalog, "bos/level/data/c1/tutor"));
        Assert.Equal("LAB_BOSSa (LAB_BA)", Label(catalog, "bos/level/data/c3/lab_ba"));
        Assert.Equal("t_gaz", Label(catalog, "bos/level/data/t/t_gaz"));
    }

    /// <summary>
    ///     ⚑ The Xbox <c>extracted</c> folder: the same 54 directories; 53 offer a map and a scene and LAB_2b is LISTED with the
    ///     reason it opens nothing, read from its level clump's table (its world is not a section of it). Mixed-case directories keep
    ///     their spelling in the label (<c>CARB_1a (CRB_1a)</c>).
    /// </summary>
    [Fact]
    public async Task XboxExtractedFolder_ListsLab2bWithItsReason()
    {
        var root = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(),
            "Fallout: Brotherhood of Steel Xbox extracted tree");
        var token = TestContext.Current.CancellationToken;
        await using var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(root, token));
        await using var source = OpenWorld(browse.Session);

        var catalog = await source.LoadCatalogAsync(token);

        AssertChapters(catalog);
        Assert.Equal(Levels - 1, catalog.Entries.Count(static entry => entry.HasScene3D));
        Assert.Equal(Levels - 1, catalog.Entries.Count(static entry => entry.HasMap2D && entry.HasScene3D));
        Assert.True(catalog.TryGetEntry("bos/level/resx/c3/lab_2b", out var lab2b));
        Assert.Equal("LAB_2b", lab2b.Label);
        Assert.Equal(WorldCapabilities.None, lab2b.Capabilities);
        Assert.Contains("(slot 0, tag 0x2236EEA3) is not a section of LAB_2b.clp", lab2b.UnavailableReason,
            StringComparison.Ordinal);
        Assert.Equal("CARB_1a (CRB_1a)", Label(catalog, "bos/level/resx/c1/crb_1a"));
        Assert.Equal("LAB_BOSSa (LAB_Ba)", Label(catalog, "bos/level/resx/c3/lab_ba"));
    }

    /// <summary>
    ///     ⚑ The PS2 disc image (the staged .iso, else the corpus .chd): Explore now gives the image's session the game's
    ///     profile, so Maps gets the adapter over the image itself, whose catalog lists the 54 levels.
    /// </summary>
    [Fact]
    public async Task Ps2DiscImage_CatalogsTheFiftyFourLevels()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 disc image"));
        var token = TestContext.Current.CancellationToken;
        await using var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc, token));
        await using var source = OpenWorld(browse.Session);

        var catalog = await source.LoadCatalogAsync(token);

        AssertChapters(catalog);
        Assert.All(catalog.Entries,
            static entry => Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));
    }

    /// <summary>
    ///     ⚑ The Xbox disc image: its catalog lists the 54 directories, LAB_2b offering a map and a scene because a disc
    ///     image's clump is not read for the catalog, and LAB_2b's scene and map loads both refuse it with the S1 loader's
    ///     reason.
    /// </summary>
    [Fact]
    public async Task XboxDiscImage_RefusesLab2bWhenItOpens()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox disc image"));
        var token = TestContext.Current.CancellationToken;
        await using var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc, token));
        await using var source = OpenWorld(browse.Session);

        var catalog = await source.LoadCatalogAsync(token);

        AssertChapters(catalog);
        Assert.True(catalog.TryGetEntry("bos/level/resx/c3/lab_2b", out var lab2b));
        Assert.True(lab2b.HasScene3D);
        Assert.True(lab2b.HasMap2D);
        var refused = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await source.LoadSceneAsync(lab2b, token));
        Assert.Contains("ships no world for LAB_2b", refused.Message, StringComparison.Ordinal);
        var refusedMap = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await source.LoadMapAsync(lab2b, token));
        Assert.Contains("ships no world for LAB_2b", refusedMap.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ T_GAZ, the smallest level, opens at its default Player1 (placement 6) on the floor search there, 0, the eye 49.5
    ///     above, facing +y (angle 16384); its document's full collision is the engine's own over the world it loaded, and
    ///     the model the content provider loads is the scene reader's level, named <c>t_gaz</c>, declaring the
    ///     <c>scene.collision</c> set.
    /// </summary>
    [Fact]
    public async Task Ps2TGaz_OpensAtItsDefaultPlayer_AndItsModelLoads()
    {
        var build = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(build, 1);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("bos/level/data/t/t_gaz", out var entry));

        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        Assert.Equal(BosLevelWorldStartKind.DefaultPlayer, scene.Start.Kind);
        Assert.Equal(6, scene.Start.Placement);
        Assert.Equal(0x42778057, BitConverter.SingleToInt32Bits(scene.Start.Position.X));
        Assert.Equal(unchecked((int)0xC45E7984), BitConverter.SingleToInt32Bits(scene.Start.Position.Y));
        Assert.True(scene.Start.GroundAnswered);
        Assert.Equal(0f, scene.Start.Feet);
        Assert.Equal((short)16384, scene.Start.Angle);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(49.5f, pose.Position.Z);
        Assert.Equal(1f, pose.Forward.Y, 1e-6f);
        Assert.Equal(185, scene.Level.World.Elements.Count);
        Assert.Equal(172, scene.Level.World.Ground.Records.Count);
        Assert.Null(scene.Document.GroundCollision);
        Assert.Same(scene.Level.World, Assert.IsType<BosLevelWorldCollision>(scene.Document.Collision).World);

        var model = await scene.Document.Content!.LoadModelAsync(entry.Id, token);

        Assert.NotNull(model);
        Assert.Equal(BosLevelSceneFormat.FormatId, model.SourceFormat);
        Assert.Equal("t_gaz", model.Name);
        var collision = Assert.Single(model.LayerSets,
            static set => set.Id == BosLevelWorldSceneBuilder.CollisionLayerSet);
        Assert.Single(collision.Members);
    }

    /// <summary>
    ///     ⚑ Every PS2 level opens at its default Player1 with its feet on the floor search at 22.68, which finds ground at
    ///     all 54 starts, and every value of the walk verifier's start table holds (its 216 of 216 against the shipped code:
    ///     the floor search at radii 22.68, 24 and 5 and the point query, at each start): BAR 0, VTWR_1 0, RINS_1 25, RESD_B
    ///     13, DCKS_1 11, CRB_5 1, RESD_2 -1, T_GAZ 0, WARE_1 0. Each scene's start pose stands its eye 49.5 above those
    ///     feet. ⛔ Controls on the same starts: the point query matches nothing at BAR and VTWR_1 and answers 18 at RINS_1 and
    ///     0 at RESD_B; the 24-unit search answers 2 at CRB_5 and 1 at RESD_2 (it differs from 22.68 at those two only); at
    ///     WARE_1 the point query's two matches are -2,000 (listed first) and 0.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_StandsOnTheFloorSearch_AsTheVerifierMeasured()
    {
        var build = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(build, 1);
        var catalog = await source.LoadCatalogAsync(token);
        var measured = new Dictionary<string, (int Floor, int Radius24, int Radius5, int? Point)>(
            StringComparer.Ordinal);
        BosLevelWorldSceneResult? ware = null;

        foreach (var entry in catalog.Entries)
        {
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            Assert.Equal(BosLevelWorldStartKind.DefaultPlayer, scene.Start.Kind);
            Assert.True(scene.Start.GroundAnswered, entry.Id + " has no floor at its start");
            var (x, y) = (scene.Start.Position.X, scene.Start.Position.Y);
            var world = scene.Level.World;
            var floor = BosGroundFloorSearch.Floor(world, x, y, BosGroundFloorSearch.PlayerRadius);
            Assert.NotNull(floor);
            Assert.Equal((float)floor.Value, scene.Start.Feet);
            Assert.Equal(new Vector3(x, y, scene.Start.Feet + 49.5f), scene.Document.StartPose?.Position);
            measured[entry.Id[(entry.Id.LastIndexOf('/') + 1)..].ToUpperInvariant()] = (floor.Value,
                BosGroundFloorSearch.Floor(world, x, y, 24f) ?? int.MinValue,
                BosGroundFloorSearch.Floor(world, x, y, 5f) ?? int.MinValue,
                BosGroundQuery.Highest(world, x, y, BosGroundArithmetic.ToNearest));
            if (entry.Id == "bos/level/data/c1/ware_1")
            {
                ware = scene;
            }
        }

        Assert.Equal(StartTable, measured);
        Assert.Equal(0, measured["BAR"].Floor);
        Assert.Null(measured["BAR"].Point);
        Assert.Null(measured["VTWR_1"].Point);
        Assert.Equal(25, measured["RINS_1"].Floor);
        Assert.Equal(18, measured["RINS_1"].Point);
        Assert.Equal(13, measured["RESD_B"].Floor);
        Assert.Equal(0, measured["RESD_B"].Point);
        Assert.Equal(11, measured["DCKS_1"].Floor);
        Assert.Equal(1, measured["CRB_5"].Floor);
        Assert.Equal(2, measured["CRB_5"].Radius24);
        Assert.Equal(-1, measured["RESD_2"].Floor);
        Assert.Equal(1, measured["RESD_2"].Radius24);
        Assert.Equal(0, measured["VTWR_1"].Floor);
        Assert.Equal(0, measured["T_GAZ"].Floor);
        Assert.Equal(0, measured["WARE_1"].Floor);
        Assert.NotNull(ware);
        Assert.Equal(191, ware.Start.Placement);
        Assert.Equal(0f, ware.Start.Feet);
        var matches = BosGroundQuery.Matches(ware.Level.World, ware.Start.Position.X, ware.Start.Position.Y);
        Assert.Equal([-2000, 0], matches.Select(static match => match.Height));
    }

    private static ClassicWorldSource OpenWorld(AssetBrowseSession session)
    {
        Assert.NotNull(session.Profile);
        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, session.Profile.Game);
        var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.Equal(["scene.collision"], source.HiddenLayerSets);
        return source;
    }

    private static void AssertChapters(WorldCatalog catalog)
    {
        Assert.Equal(Levels, catalog.Entries.Count);
        Assert.Equal(ChapterLabels, catalog.Groups.Select(static group => group.Label));
        Assert.Equal(ChapterCounts,
            catalog.Groups.Select(group => catalog.Entries.Count(entry => entry.GroupId == group.Id)));
    }

    private static string Label(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry.Label;
    }

    private static string RequireDirectory(string? directory, string what)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(what));
        Assert.SkipWhen(!Directory.Exists(directory), RealAssetPaths.SkipMessage(what));
        return directory;
    }
}
