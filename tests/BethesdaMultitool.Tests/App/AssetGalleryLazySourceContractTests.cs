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
    ///     A publication goes through Publish and is followed by the made-tile log lines the look reads. Near miss: a
    ///     Clear and Add loop, or the readings dropped.
    /// </summary>
    [Fact]
    public void SynchronizePublishesAndLogsTheMadeTiles()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var synchronize = SourceContract.Extract(gallery, "private void SynchronizeGallery()", "\n    }\n");

        SourceContract.AssertOrder(synchronize,
            "published = _gallery.Publish(order);",
            "LogMadeTiles(\"published\");",
            "DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LogMadeTiles(\"after layout\"));");
        Assert.DoesNotContain("_gallery.Add(", gallery, StringComparison.Ordinal);
        Assert.DoesNotContain("_gallery.Clear(", gallery, StringComparison.Ordinal);
        Assert.Contains("\"[AssetBrowser] Gallery tiles made ({0}): {1:N0} of {2:N0} listed.\"", gallery,
            StringComparison.Ordinal);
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
