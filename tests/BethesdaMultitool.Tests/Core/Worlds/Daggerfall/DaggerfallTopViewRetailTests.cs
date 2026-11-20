using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of the Daggerfall textured top views (<see cref="DaggerfallExteriorTopView" />,
///     <see cref="DaggerfallDungeonTopView" />) on the retail Steam install (<see cref="RealAssetPaths.Classics.Daggerfall" />,
///     the Steam <c>DF\DAGGER\ARENA2</c>, review DR-N2), each through the world source's own build
///     (<see cref="DaggerfallWorldSource.BuildTopViewsAsync" />, the sets the 2D map's tile sources build).
/// </summary>
/// <remarks>
///     Sources (TestOutput/daggerfall-top-views-20261027): the binding verifier's harness (verify/VERDICT.txt; V-1 the
///     composed ground walk, 9,889 drawn tiles of 16,384 in the walled capitals, equal to the runtime capture's resident
///     tiles; V-2 the north-row stamp; V-3 the model spill; v05 the ground archives; dungeons-3, -7 and -8 CONFIRMED by both
///     harnesses) and design/review decisions DR-M2 (the cut recovery counts (point, floor height) pairs) and DR-S1 (only the
///     CONFIRMED start storeys are exact; the investigator's storey ranges are not pinned). Thresholds are stated as
///     measurement checks with the measured figures beside them, never as exact pins.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallTopViewRetailTests
{
    /// <summary>The map units between two sample points of the dungeon lattice (the harnesses' 16).</summary>
    private const double Lattice = 16;

    /// <summary>
    ///     The walled capitals and Arkbridge: entry, ground archive (v05: CLIMATE.PAK column (X &gt;&gt; 15) + 1 at the
    ///     default moment, winter for class 5), resolved slots, drawn ground tiles (V-1), and the north block row's drawn
    ///     tiles (V-2; -1 where not pinned).
    /// </summary>
    public static TheoryData<string, int, int, int, int> Towns => new()
    {
        { "daggerfall/location/17/1231/exterior", 303, 64, 9889, 95 },
        { "daggerfall/location/23/601/exterior", 303, 64, 9889, -1 },
        { "daggerfall/location/17/14/exterior", 303, 4, 1024, -1 }
    };

    /// <summary>
    ///     ⚑ A town's top view (V-1, V-2, V-3, v05): one instance per resolved slot and none failed; its ground triangles
    ///     (the ground archive's materials, <c>TEXTURE.ggg#r</c>) are two a drawn tile, Daggerfall city 19,778 (⚠ near miss:
    ///     the distinct-block walk's 2 x 8,681 = 17,362, towns-2 PARTIAL), and the stamped north block row of Daggerfall city
    ///     draws 95 tiles (⚠ near miss: 195 with the stamp ignored); nothing leaves the ladder (the largest model spill is
    ///     Arkbridge's 16 units, inside the 256 padding). Prerequisite (Open O-7), asserted first: every ground-archive
    ///     triangle is horizontal at one height, so no model material shares the archive and the count is the ground's.
    /// </summary>
    /// <param name="entryId">The exterior entry.</param>
    /// <param name="groundArchive">Its ground archive at the default moment.</param>
    /// <param name="slots">Its resolved slots.</param>
    /// <param name="tiles">Its drawn ground tiles.</param>
    /// <param name="northRowTiles">Its north block row's drawn tiles, or -1.</param>
    [Theory]
    [MemberData(nameof(Towns))]
    public async Task Town_TopView_DrawsTheGroundAsTheGameKeepsIt(string entryId, int groundArchive, int slots, int tiles,
        int northRowTiles)
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry), entryId);
        var level = await source.LoadExteriorAsync(entryId, token);
        Assert.NotNull(level);

        var set = Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);

        Assert.Equal(slots, level.ResolvedCount);
        Assert.Equal(slots, set.Census.Instances);
        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(0L, set.Census.TrianglesOutsideLadder);
        AssertTownGround(set, level.Layout, groundArchive, tiles, northRowTiles);
    }

    /// <summary>
    ///     ⚑ Sentinel (V-5: resolved as the 8 x 8 exterior whose layout origin is (13,008,896, 5,111,809), so no namesake is
    ///     taken): ground archive 002 (climate 229, class 4, no winter), 9,889 drawn tiles as in the other walled capitals.
    /// </summary>
    [Fact]
    public async Task Sentinel_TopView_DrawsTheDesertGround()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        var result = await source.LoadCatalogResultAsync(token);
        DaggerfallExteriorLevel? sentinel = null;
        string? sentinelId = null;
        foreach (var region in result.Maps.Regions)
        {
            foreach (var location in region.Locations.Where(static candidate => candidate.Name == "Sentinel"))
            {
                var id = DaggerfallWorldIds.Exterior(region.Index, location.Index);
                if (!catalog.TryGetEntry(id, out _) || await source.LoadExteriorAsync(id, token) is not { } level)
                {
                    continue;
                }

                if (level.Layout is { Width: 8, Height: 8, OriginX: 13_008_896, OriginZ: 5_111_809 })
                {
                    Assert.Null(sentinel);
                    sentinel = level;
                    sentinelId = id;
                }
            }
        }

        Assert.NotNull(sentinel);
        Assert.True(catalog.TryGetEntry(sentinelId!, out var entry));
        var set = Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);
        Assert.Equal(sentinel.ResolvedCount, set.Census.Instances);
        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(0L, set.Census.TrianglesOutsideLadder);
        AssertTownGround(set, sentinel.Layout, 2, 9889, -1);
    }

    /// <summary>
    ///     ⚑ The three named dungeons (dungeons-3, -7 and -8, CONFIRMED by both harnesses): the start storey 6, 2 and 7
    ///     is offered and is the layer the map opens on; no triangle leaves the ladder (the largest overhang, 256,
    ///     inside the 512 padding); the editor set covers no lattice point (the set built with nothing hidden, its
    ///     flats laid as in the map's own, covers exactly the same points); and with both sides kept the topmost
    ///     surface is a back (a ceiling seen from above) on at least 95% of the covered points (measured 97.37 to
    ///     99.96%: a measurement check, not a pin; the facing is the map-space winding sign, review DR-N6, the
    ///     fronts-only set's own sign on at least 99.9% of its triangles).
    /// </summary>
    /// <param name="region">The region.</param>
    /// <param name="name">The location's name.</param>
    /// <param name="startStorey">The start marker's storey.</param>
    [Theory]
    [InlineData(17, "Privateer's Hold", 6)]
    [InlineData(16, "Tower Kingsley", 2)]
    [InlineData(1, "Scourg Barrow", 7)]
    public async Task Dungeon_TopView_OpensOnTheStartStorey_AndKeepsFrontsOnly(int region, string name, int startStorey)
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var (entry, level) = await DungeonAsync(source, region, name, token);

        var pictures = await source.BuildTopViewsAsync(entry, token);

        Assert.Equal(startStorey, DaggerfallDungeonTopView.StartStorey(level));
        var opening = Assert.Single(pictures, static picture => picture.IsDefault);
        Assert.Equal(startStorey, opening.Storey);
        var all = pictures[0].CreateSet(token);
        Assert.Null(pictures[0].Storey);
        Assert.Empty(all.Census.FailedInstances);
        Assert.All(pictures, picture => Assert.Equal(0L, picture.CreateSet(token).Census.TrianglesOutsideLadder));

        var front = FrontSign(all);
        var ladder = all.Ladder;
        var scene = DaggerfallDungeonTopView.Scene(level, source.Content);
        var shown = await WorldTopDown.BuildAsync(scene, source.Content.LoadModelAsync,
            DaggerfallDungeonTopView.Options(ladder) with { HiddenLayerSets = new HashSet<string>() }, token);
        var bothSides = await WorldTopDown.BuildAsync(scene, source.Content.LoadModelAsync,
            DaggerfallDungeonTopView.Options(ladder) with { DrawsBothSides = true }, token);
        long covered = 0, editorDifferences = 0, backs = 0, bothCovered = 0;
        foreach (var point in LatticePoints(ladder))
        {
            var hit = all.TopAt(point);
            if (hit is not null)
            {
                covered++;
            }

            if ((hit is null) != (shown.TopAt(point) is null))
            {
                editorDifferences++;
            }

            if (bothSides.TopAt(point) is { } top)
            {
                bothCovered++;
                if (Math.Sign(bothSides.Triangle(top.Triangle).DoubleArea) == -front)
                {
                    backs++;
                }
            }
        }

        Assert.True(covered > 0);
        Assert.Equal(0L, editorDifferences);
        Assert.True(backs >= 0.95 * bothCovered, $"{name}: a back is the top on {backs} of {bothCovered} points");
    }

    /// <summary>
    ///     ⚑ The slices recover the floors "All" hides (review DR-M2): over Privateer's Hold's 16-unit lattice, the distinct
    ///     (point, floor height) pairs whose topmost surface is a front-up horizontal floor, counted over "All" and every
    ///     storey's slice, number at least 1.25 times "All"'s own floor points (verifier v03 on the 255-inclusive cut: 35,554
    ///     top pixels against 61,926 shown by the slices, 1.74; a measurement check with its margin stated). ⚠ Near miss: a
    ///     union of covered POINTS cannot exceed "All"'s (the set keeps every triangle), so pairs are what is counted.
    /// </summary>
    [Fact]
    public async Task PrivateersHold_SlicesRecoverTheHiddenFloors()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var (entry, _) = await DungeonAsync(source, 17, "Privateer's Hold", token);

        var pictures = await source.BuildTopViewsAsync(entry, token);

        var all = pictures[0].CreateSet(token);
        var front = FrontSign(all);
        var pairs = new HashSet<(double X, double Y, long Height)>();
        long allFloors = 0;
        foreach (var picture in pictures)
        {
            var set = picture.Storey is null ? all : picture.CreateSet(token);
            foreach (var point in LatticePoints(all.Ladder))
            {
                if (set.TopAt(point) is not { } hit)
                {
                    continue;
                }

                ref readonly var triangle = ref set.Triangle(hit.Triangle);
                if (!triangle.IsHorizontal || Math.Sign(triangle.DoubleArea) != front)
                {
                    continue;
                }

                pairs.Add((point.X, point.Y, (long)Math.Round(hit.Height)));
                if (picture.Storey is null)
                {
                    allFloors++;
                }
            }
        }

        Assert.True(allFloors > 0);
        Assert.True(pairs.Count >= 1.25 * allFloors, $"{pairs.Count} (point, floor) pairs against {allFloors}");
    }

    /// <summary>
    ///     ⚑ The wilderness top view through the same route (the wilderness package pins no top-view census): Holham's
    ///     builds its ground, its 16 scenery chunks (since DF-FLATS-TOP-VIEWS: their flats laid flat as sprites) and
    ///     its 35 resolved city blocks (the wilderness retail tests' block count), none failed, no model outside the
    ///     ladder, and lays at least its 22,005 nature flats (DaggerfallWildernessRetailTests pins that sprite count;
    ///     the city blocks' flats add to it). ⚠ Near miss: the chunks left out (1 + 35 instances, nothing laid).
    /// </summary>
    [Fact]
    public async Task Holham_WildernessTopView_BuildsEveryInstance()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/17/684/wilderness", out var entry));

        var picture = Assert.Single(await source.BuildTopViewsAsync(entry, token));

        var census = picture.CreateSet(token).Census;
        Assert.Equal(1 + 16 + 35, census.Instances);
        Assert.Empty(census.FailedInstances);
        Assert.Equal(0L, census.TrianglesOutsideLadder);
        Assert.True(census.LaidBillboardNodes >= 22_005, $"{census.LaidBillboardNodes} laid flats");
    }

    /// <summary>
    ///     The ground pins (see <see cref="Town_TopView_DrawsTheGroundAsTheGameKeepsIt" />): the prerequisite, two triangles
    ///     a drawn tile, and the north block row's count by triangle centroid in that row's square.
    /// </summary>
    private static void AssertTownGround(TopDownSurfaceSet set, DaggerfallExteriorLayout layout, int groundArchive,
        int tiles, int northRowTiles)
    {
        var prefix = "TEXTURE." + groundArchive.ToString("D3", CultureInfo.InvariantCulture) + "#";
        double? groundHeight = null;
        long ground = 0, northRow = 0;
        // Row h - 1 (the northmost) spans map y from -4,096 (h - 1) to -4,096 (h - 2), its ground one unit south.
        var northTop = -4096.0 * (layout.Height - 1);
        var northBottom = northTop + 4096;
        for (var index = 0; index < set.TriangleCount; index++)
        {
            ref readonly var triangle = ref set.Triangle(index);
            if (!set.Materials[triangle.Material].Name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            Assert.True(triangle.IsHorizontal, "a ground-archive triangle is not horizontal (Open O-7)");
            groundHeight ??= triangle.H0;
            Assert.Equal(groundHeight.Value, triangle.H0, 3);
            ground++;
            var centroid = (triangle.Y0 + triangle.Y1 + triangle.Y2) / 3;
            if (centroid > northTop && centroid < northBottom)
            {
                northRow++;
            }
        }

        Assert.Equal(2L * tiles, ground);
        Assert.NotEqual(2L * 8681, ground);
        if (northRowTiles >= 0)
        {
            Assert.Equal(2L * northRowTiles, northRow);
            Assert.NotEqual(2L * 195, northRow);
        }
    }

    /// <summary>The winding sign of the fronts-only set's triangles (front-up in map space), checked on 99.9% of them.</summary>
    private static int FrontSign(TopDownSurfaceSet set)
    {
        long positive = 0, negative = 0;
        for (var index = 0; index < set.TriangleCount; index++)
        {
            var sign = Math.Sign(set.Triangle(index).DoubleArea);
            positive += sign > 0 ? 1 : 0;
            negative += sign < 0 ? 1 : 0;
        }

        var front = positive >= negative ? 1 : -1;
        Assert.True(Math.Max(positive, negative) >= 0.999 * (positive + negative),
            $"front-up triangles wind {positive} one way and {negative} the other");
        return front;
    }

    /// <summary>The lattice's sample points over a ladder, at the centers of 16-unit cells.</summary>
    private static IEnumerable<MapPoint> LatticePoints(TopDownLevelLadder ladder)
    {
        for (var y = ladder.Origin.Y + Lattice / 2; y < ladder.Origin.Y + ladder.Height; y += Lattice)
        {
            for (var x = ladder.Origin.X + Lattice / 2; x < ladder.Origin.X + ladder.Width; x += Lattice)
            {
                yield return new MapPoint(x, y);
            }
        }
    }

    /// <summary>A named dungeon's entry and level, found by region and name in MAPS.BSA as the catalog read it.</summary>
    private static async Task<(WorldEntry Entry, DaggerfallDungeonLevel Level)> DungeonAsync(
        DaggerfallWorldSource source, int region, string name, CancellationToken token)
    {
        var catalog = await source.LoadCatalogAsync(token);
        var result = await source.LoadCatalogResultAsync(token);
        var location = Assert.Single(result.Maps.Regions[region].Locations, candidate => candidate.Name == name);
        var id = DaggerfallWorldIds.Dungeon(region, location.Index);
        Assert.True(catalog.TryGetEntry(id, out var entry), id);
        var level = await source.LoadLevelAsync(id, token);
        Assert.NotNull(level);
        return (entry, level);
    }

    private static string Arena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "MAPS.BSA")), RealAssetPaths.SkipMessage("MAPS.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, DaggerfallBlocksFile.FileName)),
            RealAssetPaths.SkipMessage(DaggerfallBlocksFile.FileName));
        return arena2;
    }
}
