using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) that Explore's own path reaches the world viewer source on the retail install:
///     the classic locator recognizes the ARENA directory, and the session's profile and root open the registered source.
/// </summary>
/// <remarks>
///     Figures measured outside the code (the census of <c>ArenaWorldRetailTests</c>): 550 maps; START.MIF is 50 x 50 with
///     its start point at native (192, 3392), so voxel column 192 &gt;&gt; 7 = 1 and row 3392 &gt;&gt; 7 = 26.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWorldDocumentSourceRetailTests
{
    /// <summary>
    ///     <c>AssetBrowseSession.TryOpenGameRoot</c> (what Explore opens a classic install with) names Arena and the root;
    ///     the registry's source over them lists all 550 maps, finds START.MIF by its browsed name, describes its start point
    ///     at voxel (1, 26) and native (192, 3392), and describes its scene's geometry as 50 x 50 voxels.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensTheRetailInstallThroughTheRegistry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(550, catalog.Entries.Count(static entry =>
            entry.Id.StartsWith(ArenaWorldIds.MifPrefix, StringComparison.Ordinal) && entry.ParentId is null));
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("START.MIF")!, out var start));
        var map = await source.LoadMapAsync(start, token);
        Assert.NotNull(map);
        var marker = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static candidate => candidate.CategoryIndex == ArenaWorldLegend.Start);
        Assert.True(map.ResolveElements()!.TryGetTarget(marker.Id, out var target));
        var details = map.Describe!(target);
        Assert.Contains(new KeyValuePair<string, string>("Voxel (column, row)", "1, 26"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Native position (x, z)", "192, 3392"), details.Properties);

        var scene = await source.LoadSceneAsync(start, token);
        Assert.NotNull(scene);
        var geometry = scene.DescribeElement!(ArenaWorldLegend.GeometryElement);
        Assert.NotNull(geometry);
        Assert.Contains(new KeyValuePair<string, string>("Size (voxels)", "50 x 50"), geometry.Properties);
    }

    /// <summary>The outer install folder opens generated city and wilderness entries with both real presentations.</summary>
    [Theory]
    [InlineData("arena/location/0:0")]
    [InlineData("arena/location/0:0/wilderness")]
    public async Task OuterInstallFolder_GeneratedEntryHasMatchingMapAndScene(string entryId)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var install = RealAssetPaths.SteamGameDirectory("The Elder Scrolls Arena", string.Empty);
        Assert.SkipWhen(install is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena outer install folder"));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(install!, token);
        Assert.Equal(Path.Combine(install!, "ARENA"), plan.AssetPath, ignoreCase: true);
        await using var browse = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        Assert.Equal(BethesdaGame.Arena, browse.Session.Profile?.Game);
        await using var source = ClassicWorldAdapters.TryOpen(browse.Session.Profile, browse.Session.SourcePath, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry));
        Assert.True(entry.HasMap2D);
        Assert.True(entry.HasScene3D);
        Assert.True(new WorldCatalogFilter(catalog, null).IsVisible(entry));
        var search = new WorldCatalogFilter(catalog, "North Point");
        Assert.True(search.Matches(entry));
        Assert.All(catalog.GetGroupPath(entryId), group => Assert.True(search.IsVisible(group)));
        if (entry.ParentId is { } parentId)
        {
            Assert.True(catalog.TryGetEntry(parentId, out var parent));
            Assert.True(search.IsVisible(parent));
        }

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(map);
        Assert.NotNull(scene);
        Assert.Same(entry, map.Entry);
        Assert.Same(entry, scene.Entry);
        Assert.NotEmpty(map.Document.Layers);
        Assert.True(map.Document.Coordinates.HasSameFrame(scene.Document.Coordinates));
        var instance = Assert.Single(scene.Document.Instances);
        Assert.NotNull(scene.Document.Content);
        var model = await scene.Document.Content.LoadModelAsync(instance.ModelKey, token);
        Assert.NotNull(model);
        Assert.Contains(model.Meshes.SelectMany(static mesh => mesh.Primitives),
            static primitive => primitive.Vertices.Count > 0 && primitive.Indices.Count > 0);
    }
}
