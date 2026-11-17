using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the names and call order of the Assets gallery's lazy items source wiring (ASSET-LAZY), which runs in
///     no test because App/** is not compiled into the test framework. The collection itself is tested for real in
///     LazyTileCollectionTests, and the unmade rows' sort values in AssetGalleryUnloadedValuesTests; what the item view
///     makes is read by the look (the "Gallery tiles made" log lines).
/// </summary>
public sealed class AssetGalleryLazySourceContractTests
{
    /// <summary>
    ///     The gallery's source is the lazy collection, built over the tab's tile cache before the XAML (and so before
    ///     InitializeGallery binds it). Near miss: an ObservableCollection back in the field.
    /// </summary>
    [Fact]
    public void TheGallerySourceIsTheLazyCollection()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");

        Assert.Contains("private readonly LazyTileCollection<AssetGalleryItem> _gallery;", tab,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ObservableCollection<AssetGalleryItem>", tab, StringComparison.Ordinal);
        var constructor = SourceContract.Extract(tab, "public AssetBrowserTab()", "\n    }\n");
        SourceContract.AssertOrder(constructor,
            "_gallery = new LazyTileCollection<AssetGalleryItem>(GalleryTile, MadeGalleryTile, static tile => "
            + "tile.Node);",
            "InitializeComponent();",
            "InitializeGallery(localization);");
    }

    /// <summary>
    ///     A tile is made in one place only, GalleryTile, which refuses once the gallery has retired; ShowGallery makes
    ///     none; CreateGalleryTile takes the shown actor branch when disposal has dropped the listed one. Near miss:
    ///     the eager loop left in ShowGallery (a tile per listed file at every scope change), or `_actorBranch` alone.
    /// </summary>
    [Fact]
    public void TilesAreMadeOnlyByGalleryTile()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");

        Assert.Equal(1, SourceContract.CountOccurrences(gallery, "CreateGalleryTile("));
        var make = SourceContract.Extract(gallery, "private AssetGalleryItem GalleryTile(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(make,
            "ObjectDisposedException.ThrowIf(_galleryRetired, this);",
            "tile = CreateGalleryTile(node);",
            "_galleryTiles.Add(node, tile);");
        var show = SourceContract.Extract(gallery, "private void ShowGallery(AssetNode node)", "\n    }\n");
        Assert.DoesNotContain("_galleryTiles.Add(", show, StringComparison.Ordinal);
        SourceContract.AssertOrder(show, "ReleaseGalleryTiles();", "SynchronizeGallery();", "LogGalleryListing(");
        foreach (var part in new[] { "AssetBrowserTab.xaml.cs", "AssetBrowserTab.Explore.cs" })
        {
            Assert.DoesNotContain("CreateGalleryTile(", SourceContract.ReadAppSource(part), StringComparison.Ordinal);
        }

        var actors = SourceContract.ReadAppSource("AssetBrowserTab.Actors.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(actors, "CreateGalleryTile("));
        // A row first read while disposal has dropped the branch is still the shown actor's tile (SF-1).
        var create = SourceContract.Extract(actors, "private AssetGalleryItem CreateGalleryTile(AssetNode node)",
            "\n    }\n");
        SourceContract.AssertOrder(create, "var branch = _actorBranch ?? _galleryProjection?.Actors;",
            "if (branch is not null && branch.Contains(node))");
    }

    /// <summary>
    ///     The gallery opts out of Shared's source-wide column fit as it binds the lazy source (ASSET-LAZY-ADOPT). The
    ///     fit reads the source only for a header with a SortProperty, which the Assets header has none of, so today
    ///     it never reads the source either way; the opt-out is defense in depth should such a header be added (an
    ///     enumeration would make every tile). Near miss: the opt-out left out, or set after the table is mounted.
    /// </summary>
    [Fact]
    public void TheGalleryOptsOutOfSourceMeasurement()
    {
        var initialize = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private void InitializeGallery(LocalizationController localization)", "\n    }\n");

        SourceContract.AssertOrder(initialize,
            "AssetGalleryView.ItemsView.ItemsSource = _gallery;",
            "AssetGalleryView.MeasuresUnrealizedRows = false;",
            "_galleryTable = new AssetGalleryTable(");
    }

    /// <summary>
    ///     A publication goes through Publish, remembers the state it answers and is followed by the made-tile log
    ///     lines the look reads, on both paths: the one served on the UI thread (SynchronizeGallery, whose routing is
    ///     AssetGalleryRequest.Route, tested in Core) and the one a request off the UI thread ends in
    ///     (ApplyGalleryRequest). The count line's shown number is the list's own count. Near miss: a Clear and Add
    ///     loop, the readings dropped, an off-thread result published around PublishGallery or before the projection
    ///     accepts it, or a count read from the projection while the list still shows the previous order.
    /// </summary>
    [Fact]
    public void SynchronizePublishesAndLogsTheMadeTiles()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var publish = SourceContract.Extract(gallery,
            "private void PublishGallery(AssetGalleryProjection projection, AssetNode[] order, AssetGallerySort sort)",
            "\n    }\n");

        SourceContract.AssertOrder(publish,
            "published = _gallery.Publish(order);",
            "_galleryPublishedState = new AssetGalleryOrderState(",
            "LogMadeTiles(\"published\");",
            "DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LogMadeTiles(\"after layout\"));");
        Assert.Equal(1, SourceContract.CountOccurrences(gallery, "_gallery.Publish(order);"));
        var synchronize = SourceContract.Extract(gallery, "private void SynchronizeGallery()", "\n    }\n");
        Assert.Contains("AssetGalleryRequest.Route(wanted, projection.Query, _galleryPublishedState)", synchronize,
            StringComparison.Ordinal);
        Assert.Contains("PublishGallery(projection, OrderGallery(projection), sort);", synchronize,
            StringComparison.Ordinal);
        var apply = SourceContract.Extract(gallery, "private void ApplyGalleryRequest(", "\n    }\n");
        SourceContract.AssertOrder(apply,
            "if (!projection.TryApply(result))",
            "PublishGallery(projection, result.Order, result.Request.Sort);",
            "UpdateGalleryStatus();",
            "LogGalleryRequest(kind, result.Order.Length, started, result.Elapsed, timer.Elapsed,");
        Assert.DoesNotContain("_gallery.Add(", gallery, StringComparison.Ordinal);
        Assert.DoesNotContain("_gallery.Clear(", gallery, StringComparison.Ordinal);
        Assert.Contains("\"[AssetBrowser] Gallery tiles made ({0}): {1:N0} of {2:N0} listed; {3:N0} enumerated.\"",
            gallery, StringComparison.Ordinal);
        var status = SourceContract.Extract(gallery, "private void UpdateGalleryStatus()", "\n    }\n");
        SourceContract.AssertOrder(status, "_galleryLanguage.Format(format, _gallery.Count, projection.Items.Count,",
            "peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);");
        SourceContract.AssertContainsIgnoringWhitespace(
            "\"[AssetBrowser] Gallery order made ({0}): {1:N0} row(s); {2:F1} ms to start, \""
            + " + \"{3:F1} ms off the UI thread, {4:F1} ms to publish. Off the UI thread: {5:F1} ms index, "
            + "{6:F1} ms order.\"", gallery);
    }

    /// <summary>
    ///     Closing the tab and closing the source cancel a request still running and drop the listing's order index;
    ///     a language change drops the index, whose Type captions it changed, and always makes a new request, which
    ///     supersedes one its release dropped; a failed request releases the index so the next sort builds it again.
    ///     Near miss: a closed tab whose last search or sort still publishes, an index of the previous language
    ///     ordering a Type sort, a search left unapplied after a language change, or a failed build kept.
    /// </summary>
    [Fact]
    public void RequestsAndTheOrderIndexEndWithTheirScope()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");

        var dispose = SourceContract.Extract(gallery, "private async Task DisposeGalleryAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "_galleryRequests.Dispose();", "ReleaseGalleryOrderIndex();",
            "await _galleryInitialization;");
        var clear = SourceContract.Extract(gallery, "private void ClearGallerySource()", "\n    }\n");
        SourceContract.AssertOrder(clear, "_galleryRequests.Cancel();", "ReleaseGalleryOrderIndex();",
            "ReleaseGalleryTiles();");
        var language = SourceContract.Extract(gallery, "private void GalleryLanguageChanged(", "\n    }\n");
        SourceContract.AssertOrder(language, "tile.Refresh(_galleryLanguage.Catalog);", "ReleaseGalleryOrderIndex();",
            "_galleryPublishedState = null;", "\n        SynchronizeGallery();");
        var run = SourceContract.Extract(gallery, "private async Task RunGalleryRequestAsync(", "\n    }\n");
        SourceContract.AssertOrder(run, "catch (Exception failure)", "ReleaseGalleryOrderIndex();");
        // The build owns no token source (nothing to dispose): it runs to its end on its own thread, and a failure
        // no request waits for is observed by a continuation, never left to the unobserved-task handler.
        Assert.DoesNotContain("CancellationTokenSource", gallery, StringComparison.Ordinal);
        var build = SourceContract.Extract(gallery, "private Task<AssetGalleryOrderIndex> GalleryOrderIndex(",
            "\n    }\n");
        SourceContract.AssertOrder(build, "TaskCreationOptions.LongRunning, TaskScheduler.Default);",
            "TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously",
            "_galleryOrderIndex = build;");
    }

    /// <summary>
    ///     The item view stops seeing tiles before they are disposed, and before the language owner is dropped on every
    ///     path of DisposeGalleryAsync (F-5). Near miss: the order reversed, or the empty publication only on the path
    ///     whose loaders drained.
    /// </summary>
    [Fact]
    public void AnEmptyOrderIsPublishedBeforeTilesAndTheLanguageGo()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");

        var release = SourceContract.Extract(gallery, "private void ReleaseGalleryTiles()", "\n    }\n");
        SourceContract.AssertOrder(release, "_gallery.Publish([]);", "tile.Dispose();", "_galleryTiles.Clear();");
        var dispose = SourceContract.Extract(gallery, "private async Task DisposeGalleryAsync()", "\n    }\n");
        // Three statements of the finally block itself (12 spaces), after the drained path's own retirement: a
        // condition around them would indent them or part them.
        SourceContract.AssertOrder(dispose, "_thumbnailObservation.CompleteBrowserRetirement();",
            "\n            _gallery.Publish([]);\n            _galleryRetired = true;\n"
            + "            _galleryLanguage = null;");
    }
}
