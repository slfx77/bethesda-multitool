using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of the Details view's Format column to the header census (AssetConsoleFormatPresenter), which runs
///     in no test because App/** is not compiled into the test framework. The census itself is tested for real in
///     AssetConsoleFormatCensusTests, the column rules in AssetGalleryColumnsTests and the order in
///     AssetGalleryOrderIndexTests and AssetGallerySortTests.
/// </summary>
public sealed class AssetConsoleFormatPresenterSourceContractTests
{
    /// <summary>
    ///     A census starts only through the presenter, which AttachGallerySource hands each source once its columns are
    ///     known; the presenter starts it at the attach of every source with a Format column, in either view (the
    ///     default console checks need it), under a lease of the source's snapshot whose retirement also stops the
    ///     reads. Near misses: a census run from another App file, an Attach from a second place, a census waiting for
    ///     the Details view, or one without the lease.
    /// </summary>
    [Fact]
    public void TheCensusStartsFromAttachGallerySourceOnlyThroughThePresenter()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var attach = SourceContract.Extract(gallery, "private void AttachGallerySource()", "\n    }\n");
        SourceContract.AssertOrder(attach, "_sourceColumns = selection.SourceColumns;", "ShowGalleryColumns();",
            "_consoleFormats?.Attach(selection);");
        Assert.Equal(1, SourceContract.CountOccurrences(gallery, "_consoleFormats?.Attach("));

        var root = Path.Combine(SourceContract.RepoRoot, "src");
        var runners = SourceContract.ProductionSourcePaths
            .Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetRelativePath(root, path).Replace('\\', '/') is var relative &&
                           !relative.Contains("/bin/", StringComparison.Ordinal) &&
                           !relative.Contains("/obj/", StringComparison.Ordinal))
            .Where(static path => SourceContract.ReadSourceFile(path).Contains("AssetConsoleFormatCensus.Run(",
                StringComparison.Ordinal))
            .Select(static path => Path.GetFileName(path))
            .ToArray();
        Assert.Equal(new[] { "AssetConsoleFormatPresenter.cs" }, runners);

        var presenter = SourceContract.ReadAppSource("AssetConsoleFormatPresenter.cs");
        var attachPresenter = SourceContract.Extract(presenter, "internal void Attach(AssetTreeSelection selection)",
            "\n    }\n");
        SourceContract.AssertOrder(attachPresenter,
            "_hasCandidates = selection.SourceColumns.Contains(AssetGalleryColumn.Format);", "if (!_hasCandidates)",
            "Start(selection);");
        Assert.DoesNotContain("ViewMode", presenter, StringComparison.Ordinal);
        var run = SourceContract.Extract(presenter, "private async Task RunAsync(", "\n    }\n");
        SourceContract.AssertOrder(run, "lease = snapshot.AcquireLease();", "await using (lease)",
            "await _job.RunAsync(token => Read(session, snapshot, progress, token),");
        Assert.Contains("CancellationTokenSource.CreateLinkedTokenSource(token, snapshot.CancellationToken)", presenter,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ClearGallerySource stops the census before the tiles go, and closing the tab detaches and disposes the
    ///     presenter before the gallery's own requests. Near misses: a census of the old source still reading after the
    ///     source changed; a Clear that forgets the source without cancelling its job.
    /// </summary>
    [Fact]
    public void TheCensusIsCancelledWithItsSourceAndTheTab()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var clear = SourceContract.Extract(gallery, "private void ClearGallerySource()", "\n    }\n");
        SourceContract.AssertOrder(clear, "_consoleFormats?.Clear();", "_galleryRequests.Cancel();",
            "ReleaseGalleryOrderIndex();", "ReleaseGalleryTiles();");
        Assert.Equal(1, SourceContract.CountOccurrences(gallery, "_consoleFormats?.Clear();"));
        var dispose = SourceContract.Extract(gallery, "private async Task DisposeGalleryAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "consoleFormats.Published -= ConsoleFormatsPublished;",
            "consoleFormats.Dispose();", "_galleryRequests.Dispose();");

        var presenter = SourceContract.ReadAppSource("AssetConsoleFormatPresenter.cs");
        var forget = SourceContract.Extract(presenter, "private void Forget()", "\n    }\n");
        SourceContract.AssertOrder(forget, "_job.Cancel();", "_attached = null;", "_census = null;");
        var apply = SourceContract.Extract(presenter, "private void Apply(", "\n    }\n");
        SourceContract.AssertOrder(apply, "if (_disposed || !ReferenceEquals(_attached, selection))", "_census = census;",
            "tile.SetFormat(census.FormatOf(tile.Node));", "_defaultChecks = DecideDefaultChecks(selection, census);",
            "Published?.Invoke(this, census);");
    }

    /// <summary>
    ///     The gallery's order reads the presenter's Format texts: the order index build passes its lookup to ForNodes,
    ///     the order made on the UI thread passes it to the unloaded values, a tile made after publication reads its
    ///     value, and a publication releases the index and orders a Format sort again. Near misses: the build without the
    ///     lookup (every Format cell ranked empty), an index kept after publication, a tile made blank.
    /// </summary>
    [Fact]
    public void TheOrderAndTheTilesReadThePresentersValues()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var build = SourceContract.Extract(gallery, "private Task<AssetGalleryOrderIndex> GalleryOrderIndex(",
            "\n    }\n");
        SourceContract.AssertOrder(build, "var formatTexts = _consoleFormats?.FormatTexts(catalog);",
            "AssetGalleryOrderIndex.ForNodes(listing, typeTexts, CancellationToken.None, formatTexts)",
            "_galleryOrderIndex = build;");
        var order = SourceContract.Extract(gallery, "private AssetNode[] OrderGallery(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "new AssetGalleryUnloadedValues(kind => catalog.GetString(AssetKindLabels.CaptionKey(kind)), "
            + "_consoleFormats?.FormatTexts(catalog));", order);
        var published = SourceContract.Extract(gallery, "private void ConsoleFormatsPublished(", "\n    }\n");
        SourceContract.AssertOrder(published, "ReleaseGalleryOrderIndex();",
            "_galleryTable?.Sort.Column == AssetGalleryColumn.Format", "_galleryPublishedState = null;",
            "SynchronizeGallery();");

        var create = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private AssetGalleryItem CreateGalleryTile(AssetNode node)", "\n    }\n");
        Assert.Contains("tile.SetFormat(_consoleFormats?.FormatOf(node) ?? AssetConsoleFormat.None);", create,
            StringComparison.Ordinal);
        var item = SourceContract.ReadAppSource("AssetGalleryItem.cs");
        Assert.Contains("public string FormatText => AssetConsoleFormats.Text(_format, _catalog);", item,
            StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("SourceText, FolderText, FormatText);", item);
        var setFormat = SourceContract.Extract(item, "internal void SetFormat(AssetConsoleFormat format)", "\n    }\n");
        SourceContract.AssertOrder(setFormat, "_format = format;", "OnPropertyChanged(nameof(FormatText));");
    }
}
