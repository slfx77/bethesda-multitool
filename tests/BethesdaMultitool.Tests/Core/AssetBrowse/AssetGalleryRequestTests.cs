using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the gallery's request, the search and sort a large listing gets off the UI thread: the search in parts is
///     the one-part search; a request run on another thread and applied gives the visible items and the order the
///     synchronous path gives; a stale result (another listing, another type filter, another committed search) is
///     refused; a cancelled token stops the work. Fixture for the projection: top.dds, a\x.dds, a\w.dds, a\b\y.dds,
///     a\b\c\z.dds, a\d\v.dds and a\pack.bsa (RecursionFixture).
/// </summary>
public sealed class AssetGalleryRequestTests
{
    /// <summary>The listing for the part tests: a hundred files, every tenth with a Q in its name.</summary>
    private const int PartListingCount = 100;

    /// <summary>The queries the part test compares, blank ones included.</summary>
    private static readonly string[] PartQueries = ["q", "FILE0", @"dir1\", "zzz", "  ", ""];

    /// <summary>The part sizes the part test compares with the one-part search.</summary>
    private static readonly int[] PartSizes = [1, 7, 33, 100];

    /// <summary>The ten names with a Q, in listing order.</summary>
    private static readonly string[] QNames =
    [
        "fileQ003.dds",
        "fileQ013.dds",
        "fileQ023.dds",
        "fileQ033.dds",
        "fileQ043.dds",
        "fileQ053.dds",
        "fileQ063.dds",
        "fileQ073.dds",
        "fileQ083.dds",
        "fileQ093.dds"
    ];

    /// <summary>The root's textures by name descending: what a ".dds" search sorted by Name descending shows.</summary>
    private static readonly string[] DdsByNameDescending = ["z.dds", "y.dds", "x.dds", "w.dds", "v.dds", "top.dds"];

    /// <summary>
    ///     The search in parts returns the one-part search exactly, for every part size, blank queries included; the
    ///     Q search finds the ten Q names in listing order. Near misses: parts joined in completion order, or a row at
    ///     a part's boundary dropped or searched twice.
    /// </summary>
    [Fact]
    public void Search_InPartsIsTheOnePartSearch()
    {
        var listing = PartListing();
        var token = TestContext.Current.CancellationToken;

        foreach (var query in PartQueries)
        {
            var whole = AssetGalleryProjection.Search(listing, query, null, token);
            foreach (var partRows in PartSizes)
            {
                Assert.Equal(whole, AssetGalleryProjection.SearchInParts(listing, query, null, partRows, token));
            }
        }

        var q = AssetGalleryProjection.SearchInParts(listing, "q", null, 7, token);
        Assert.Equal(QNames, q.Select(node => node.Name));
        Assert.Equal(25, AssetGalleryProjection.SearchInParts(listing, @"DIR1\", null, 7, token).Length);
        Assert.Equal(PartListingCount, AssetGalleryProjection.SearchInParts(listing, "  ", null, 7, token).Length);
    }

    /// <summary>
    ///     A request run on another thread and applied on this one gives what the synchronous path gives: the visible
    ///     items of TrySetQuery and the comparison sort's order of them (Name descending over what new tiles report);
    ///     the committed query becomes the request's, and an archive the type filter excludes is not shown. Catches a
    ///     search that differs off the thread, a type filter not applied to the matches, or a result published without
    ///     the projection taking its search.
    /// </summary>
    [Fact]
    public async Task Request_RunElsewhereAndApplied_EqualsTheSynchronousPath()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var selection = new AssetTreeSelection(fixture.Browser.Current!);
        var noArchives = AssetKindFilter.All.With(AssetNodeKind.Archive, false);
        using var synchronous = new AssetGalleryProjection(selection, "", noArchives, recursive: true);
        using var requested = new AssetGalleryProjection(selection, "", noArchives, recursive: true);
        Assert.True(synchronous.TryShowFolder(fixture.Session.Root));
        Assert.True(requested.TryShowFolder(fixture.Session.Root));
        var sort = new AssetGallerySort(AssetGalleryColumn.Name, false);
        var unloaded = new AssetGalleryUnloadedValues(kind => kind.ToString());
        var captions = Enum.GetValues<AssetNodeKind>().ToDictionary(kind => kind, kind => kind.ToString());
        var listing = requested.Items;

        Assert.True(synchronous.TrySetQuery(".DDS"));
        var request = requested.CreateRequest(".DDS", sort,
            token => AssetGalleryOrderIndex.ForNodes(listing, captions, token), null);
        Assert.True(request.Searches);
        var result = await Task.Run(() => request.Run(TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken);

        Assert.Equal("", requested.Query);
        Assert.True(requested.TryApply(result));
        Assert.Equal(".DDS", requested.Query);
        Assert.Equal(synchronous.VisibleItems, requested.VisibleItems);
        Assert.Equal(sort.Order(synchronous.VisibleItems, unloaded.For), result.Order);
        Assert.Equal(DdsByNameDescending, result.Order.Select(node => node.Name));
        Assert.DoesNotContain(requested.VisibleItems, node => node.Kind == AssetNodeKind.Archive);
        Assert.False(requested.CreateRequest(".DDS", AssetGallerySort.None, null, null).Searches);
    }

    /// <summary>
    ///     A result whose listing was replaced, whose type filter changed, or whose committed search moved on is
    ///     refused and changes nothing. Near miss: a result applied by query alone, which would put folder a's matches
    ///     into folder a\d's gallery.
    /// </summary>
    [Fact]
    public async Task TryApply_RefusesAStaleResult()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var selection = new AssetTreeSelection(fixture.Browser.Current!);
        using var gallery = new AssetGalleryProjection(selection, "", AssetKindFilter.All, recursive: true);
        Assert.True(gallery.TryShowFolder(Folder(fixture.Source, "a")));

        var search = gallery.CreateRequest("y", AssetGallerySort.None, null, null)
            .Run(TestContext.Current.CancellationToken);
        Assert.True(gallery.TryShowFolder(Folder(fixture.Source, @"a\d")));
        Assert.False(gallery.TryApply(search));
        Assert.Equal("v.dds", Assert.Single(gallery.VisibleItems).Name);
        Assert.Equal("", gallery.Query);

        var filtered = gallery.CreateRequest("v", AssetGallerySort.None, null, null)
            .Run(TestContext.Current.CancellationToken);
        Assert.True(gallery.TrySetKinds(AssetKindFilter.All.With(AssetNodeKind.Archive, false)));
        Assert.False(gallery.TryApply(filtered));
        Assert.Equal("", gallery.Query);

        var unsearched = gallery.CreateRequest("", AssetGallerySort.None, null, null)
            .Run(TestContext.Current.CancellationToken);
        Assert.True(gallery.TrySetQuery("zzz"));
        Assert.False(gallery.TryApply(unsearched));
        Assert.Empty(gallery.VisibleItems);
    }

    /// <summary>
    ///     The route: a listing of 10,000 rows is served here even with a search and a sort, one of 10,001 goes to a
    ///     request when it searches or sorts and stays here when it does neither; a state equal to the published one
    ///     (same listing, type filter, text and sort) starts nothing, and each of the four differing starts a request.
    ///     Near misses: the threshold taken as below 10,000 or at most 10,001; a tree selection in the same folder
    ///     starting a full request; an unchanged check that ignores one of the four.
    /// </summary>
    [Fact]
    public void Route_IsHereForSmallListingsAndNothingForAnUnchangedOrder()
    {
        var small = new AssetNode[AssetGalleryRequest.SynchronousRows];
        var large = new AssetNode[AssetGalleryRequest.SynchronousRows + 1];
        var otherLarge = new AssetNode[AssetGalleryRequest.SynchronousRows + 1];
        var all = AssetKindFilter.All;
        var noArchives = all.With(AssetNodeKind.Archive, false);
        var name = new AssetGallerySort(AssetGalleryColumn.Name, true);
        var published = new AssetGalleryOrderState(large, all, "", name);

        Assert.Equal(10_000, AssetGalleryRequest.SynchronousRows);
        var unsorted = new AssetGalleryOrderState(large, all, "", AssetGallerySort.None);
        Assert.Equal(AssetGalleryRoute.Unchanged, AssetGalleryRequest.Route(unsorted, "", unsorted));
        Assert.Equal(AssetGalleryRoute.Here,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(small, all, "q", name), "", null));
        Assert.Equal(AssetGalleryRoute.Here,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, all, "", AssetGallerySort.None), "", null));
        Assert.Equal(AssetGalleryRoute.Request,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, all, "", name), "", null));
        Assert.Equal(AssetGalleryRoute.Request,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, all, "q", AssetGallerySort.None), "", null));
        Assert.Equal(AssetGalleryRoute.Unchanged,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, all, "", name), "", published));
        Assert.Equal(AssetGalleryRoute.Request,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(otherLarge, all, "", name), "", published));
        Assert.Equal(AssetGalleryRoute.Request,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, noArchives, "", name), "", published));
        Assert.Equal(AssetGalleryRoute.Request,
            AssetGalleryRequest.Route(new AssetGalleryOrderState(large, all, "q", name), "", published));
        Assert.Equal(AssetGalleryRoute.Request, AssetGalleryRequest.Route(
            new AssetGalleryOrderState(large, all, "", new AssetGallerySort(AssetGalleryColumn.Name, false)), "",
            published));
    }

    /// <summary>A cancelled token stops a request's search with the token's exception and changes nothing.</summary>
    [Fact]
    public async Task Run_StopsOnTheToken()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(fixture.Browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        Assert.True(gallery.TryShowFolder(fixture.Session.Root));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var request = gallery.CreateRequest("dds", AssetGallerySort.None, null, null);
        Assert.ThrowsAny<OperationCanceledException>(() => request.Run(cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            AssetGalleryProjection.SearchInParts(PartListing(), "q", null, 7, cancellation.Token));
        Assert.Equal(gallery.Items, gallery.VisibleItems);
    }

    /// <summary>A hundred files in four folders; every tenth name, from the fourth, holds a Q.</summary>
    /// <returns>The listing in order.</returns>
    private static AssetNode[] PartListing()
    {
        var listing = new AssetNode[PartListingCount];
        for (var index = 0; index < listing.Length; index++)
        {
            var name = index % 10 == 3 ? $"fileQ{index:000}.dds" : $"file{index:000}.dds";
            listing[index] = new AssetNode(name, $@"dir{index % 4}\{name}", AssetNodeKind.Texture, index);
        }

        return listing;
    }

    /// <summary>The folder at a source-relative path.</summary>
    /// <param name="source">The source.</param>
    /// <param name="path">The folder's virtual path.</param>
    /// <returns>The folder node.</returns>
    private static AssetNode Folder(BethesdaBrowseSource source, string path)
    {
        var node = source.Session.Root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children,
                child => child.Kind == AssetNodeKind.Folder && child.Name == segment);
        }

        return node;
    }
}
