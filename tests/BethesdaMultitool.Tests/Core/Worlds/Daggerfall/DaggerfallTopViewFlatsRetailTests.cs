using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of Daggerfall's flats in the 2D top views
///     (<see cref="DaggerfallTopViewFlats" />, DF-FLATS-TOP-VIEWS) on the retail Steam install
///     (<see cref="RealAssetPaths.Classics.Daggerfall" />), through the world source's own build
///     (<see cref="DaggerfallWorldSource.BuildTopViewsAsync" />). What the synthetic tests cannot pin: the retail
///     sprite records (single-frame, multi-frame and RLE forms, scaled and unscaled) decode through the 3D view's
///     lowering into the top view's images, and every laid flat lies face up and horizontal. Exact counts are not
///     pinned (the package measured a few flats by hand, not the towns' totals).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallTopViewFlatsRetailTests
{
    /// <summary>
    ///     ⚑ Daggerfall city's exterior (64 resolved slots) lays its flats: at least one, two kept triangles each (both
    ///     face up once laid), every one horizontal, masked and textured by a decoded image; no model leaves the
    ///     ladder. ⚠ Near misses: today's top view (nothing laid), a laid quad facing down (one triangle or none kept
    ///     per node), a sprite whose image does not decode (its material paints white).
    /// </summary>
    [Fact]
    public async Task DaggerfallCity_TopView_LaysItsFlatsAsDecodedSprites()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/17/1231/exterior", out var entry));

        var set = Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);

        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(0L, set.Census.TrianglesOutsideLadder);
        AssertLaidSprites(set);
    }

    /// <summary>
    ///     ⚑ Privateer's Hold's "All" set lays its flats as the town does (see
    ///     <see cref="DaggerfallCity_TopView_LaysItsFlatsAsDecodedSprites" />), and its start storey's slice keeps the
    ///     laid triangles whose top lies below the slice's cut, each still marked.
    /// </summary>
    [Fact]
    public async Task PrivateersHold_TopView_LaysItsFlatsAsDecodedSprites()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        var result = await source.LoadCatalogResultAsync(token);
        var location = Assert.Single(result.Maps.Regions[17].Locations,
            static candidate => candidate.Name == "Privateer's Hold");
        Assert.True(catalog.TryGetEntry(DaggerfallWorldIds.Dungeon(17, location.Index), out var entry));

        var pictures = await source.BuildTopViewsAsync(entry, token);

        var all = pictures[0].CreateSet(token);
        Assert.Empty(all.Census.FailedInstances);
        AssertLaidSprites(all);
        var start = Assert.Single(pictures, static picture => picture.IsDefault);
        Assert.True(start.Storey.HasValue);
        var slice = start.CreateSet(token);
        var cut = DaggerfallDungeonTopView.Cut(start.Storey.GetValueOrDefault());
        var expected = Enumerable.Range(0, all.TriangleCount)
            .Count(index => all.Triangle(index).LaidBillboard && all.Triangle(index).H0 < cut);
        var kept = Enumerable.Range(0, slice.TriangleCount).Count(index => slice.Triangle(index).LaidBillboard);
        Assert.Equal(expected, kept);
    }

    /// <summary>The laid flats of a set (see the facts): counted, face up, horizontal, masked and decoded.</summary>
    private static void AssertLaidSprites(TopDownSurfaceSet set)
    {
        var laid = Enumerable.Range(0, set.TriangleCount).Where(index => set.Triangle(index).LaidBillboard).ToList();
        Assert.True(set.Census.LaidBillboardNodes > 0, "no flat was laid");
        Assert.Equal(2 * set.Census.LaidBillboardNodes, laid.Count);
        Assert.All(laid, index => Assert.True(set.Triangle(index).IsHorizontal));
        Assert.All(laid, index =>
        {
            var material = set.Materials[set.Triangle(index).Material];
            Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
            Assert.True(material.Image >= 0, material.Name + " has no image");
            Assert.NotNull(set.Image(material.Image));
        });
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
