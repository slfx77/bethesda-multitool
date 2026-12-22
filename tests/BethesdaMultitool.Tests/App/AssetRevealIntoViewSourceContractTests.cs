using System.Globalization;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI wiring that brings a revealed file into view in Explore &gt; Assets (ASSET-REVEAL-INTO-VIEW, the
///     B82 triage's D1): a followed speech link of a Fallout message file, a Daggerfall quest page's asset link, Back
///     to quest, Up one level and Back out of a container all reach RevealNode, which brings the file's tree row into
///     view once the tree has laid it out and selects and scrolls to its gallery tile once the published order lists
///     it; the audio preview's status names the file it plays. A source contract because App/** is compiled by no
///     test, and the containers, the layout passes and the scrolls exist only in a window; what the window shows is
///     read by look 129's f12-text part. Near misses at 3ac385535: a reveal that sets the tree's selection and the
///     gallery's folder and brings neither into view, and an audio status that names no file.
/// </summary>
public sealed class AssetRevealIntoViewSourceContractTests
{
    /// <summary>
    ///     Every way in reaches RevealNode, which asks for the tile after the gallery's folder and then for the tree's
    ///     row: Shared's pane expands its folders, selects it silently and brings it into view once it is laid out
    ///     (tested there). Near misses: a row asked for before the gallery shows its folder, and a way in that sets the
    ///     selection itself.
    /// </summary>
    [Fact]
    public void RevealNode_BringsTheTreeRowIntoViewOnceItIsLaidOut()
    {
        var explore = SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs");
        var reveal = SourceContract.Extract(explore, "private bool RevealNode(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(reveal, "ShowGallery(node);", "RevealGalleryTile(node);",
            "AssetTree.Reveal(node);", "if (ReferenceEquals(node, _previewNode))", "ShowPreview(node);");

        var archives = SourceContract.ReadAppSource("AssetBrowserTab.Archives.cs");
        var revealAfterOpening = SourceContract.Extract(archives, "internal async Task<bool> RevealNodeAsync(",
            "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(revealAfterOpening, "savedChecks = null)",
            "var snapshot = _sourceSnapshot;", "var generation = _sourceGeneration;", "await EnsureAssetsPresentationAsync()",
            "generation != _sourceGeneration", "!ReferenceEquals(snapshot, _sourceSnapshot)",
            "if (savedChecks is { Count: > 0 } && CurrentAssetSelection is { } selection)",
            "selection.RestoreArchiveReturnChecks(selection.Snapshot, savedChecks);",
            "return DaggerfallQuestAssetLocator.FindLeaf(session.Root, virtualPath) is { } node && RevealNode(node);");
        Assert.Contains("return RevealNode(parent);",
            SourceContract.Extract(archives, "private bool GoUpOneLevel()", "\n    }\n"), StringComparison.Ordinal);
        Assert.Contains("_ = RevealNodeAsync(path);", SourceContract.ReadAppSource("AssetBrowserTab.FalloutText.cs"),
            StringComparison.Ordinal);
        Assert.Contains("if (RevealNode(node)) return DaggerfallQuestRelayOutcome.Opened;",
            SourceContract.Extract(explore, "internal DaggerfallQuestRelayOutcome RevealQuestAsset(", "\n    }\n"),
            StringComparison.Ordinal);
        Assert.Contains("RevealNode(leaf);",
            SourceContract.Extract(explore, "internal void RestoreQuestPreview(", "\n    }\n"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The gallery's half: a revealed file the listing shows becomes the gallery's focus; its tile is selected as
    ///     PublishGallery selects one (under _updatingGallery, so the selection previews nothing again) and scrolled to
    ///     after layout, at once when the published order lists it, else from PublishGallery when a request off the UI
    ///     thread publishes the order. The waiting reveal ends when the gallery's focus moves, when a row is picked in
    ///     the tree, or when the source closes. Near misses: a scroll to a tile the order does not list yet, a
    ///     selection that previews the file a second time, a reveal that outlives its source or a later tree pick.
    /// </summary>
    [Fact]
    public void RevealGalleryTile_SelectsAndScrollsToTheTileOnceTheOrderListsIt()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var reveal = SourceContract.Extract(gallery, "private void RevealGalleryTile(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(reveal,
            "_galleryReveal = _galleryProjection?.TryFocus(node) == true ? node : null;",
            "BringGalleryRevealIntoView();");

        var bring = SourceContract.Extract(gallery, "private void BringGalleryRevealIntoView()", "\n    }\n");
        SourceContract.AssertOrder(bring, "!ReferenceEquals(projection.VisibleFocus, node)", "_galleryReveal = null;",
            "var tile = GalleryTile(node);", "if (_gallery.IndexOf(tile) < 0)", "return;", "_galleryReveal = null;",
            "_updatingGallery = true;", "AssetGalleryView.ItemsView.SelectedItem = tile;",
            "_updatingGallery = false;", "DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low,",
            "IsCurrentGalleryTile(tile)", "AssetGalleryView.ItemsView.ScrollIntoView(tile);");
        Assert.Contains("if (_updatingGallery ||",
            SourceContract.Extract(gallery, "private void GallerySelectionChanged(", "\n    }\n"),
            StringComparison.Ordinal);

        var publish = SourceContract.Extract(gallery,
            "private void PublishGallery(AssetGalleryProjection projection, AssetNode[] order, AssetGallerySort sort)",
            "\n    }\n");
        SourceContract.AssertOrder(publish, "published = _gallery.Publish(order);",
            "AssetGalleryView.ItemsView.SelectedItem = projection.VisibleFocus is { } node ? GalleryTile(node) : null;",
            "_galleryPublishedState = new AssetGalleryOrderState(", "BringGalleryRevealIntoView();");
        SourceContract.AssertOrder(SourceContract.Extract(gallery, "private void ClearGallerySource()", "\n    }\n"),
            "ReleaseGalleryTiles();", "_galleryReveal = null;");

        var picked = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Tree.cs"),
            "private void AssetTree_SelectionChanged(", "\n    }\n");
        SourceContract.AssertOrder(picked, "!IsCurrentAssetNode(node)", "_galleryReveal = null;",
            "ShowGallery(node);");
    }

    /// <summary>
    ///     The audio preview's status names the file it plays, then its rate and depth, in the order of the model
    ///     preview's status ("{name} &#183; {count} nodes"): after the Kill65 link look 129 reads
    ///     "KILL65.ACM &#183; 22,050 Hz &#183; 16-bit" under the player. Near misses: HEAD's "22,050 Hz &#183; 16-bit"
    ///     with no file, the old key kept beside the new one, an em or en dash.
    /// </summary>
    [Fact]
    public void TheAudioStatusNamesTheFileItPlays()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var prepare = SourceContract.Extract(tab, "private async Task PrepareAudioAsync(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "RuntimeLocalization.SetText(NativeAudioStatus, \"AssetAudio_FileFormat\", node.Name, sampleRate, "
            + "bitsPerSample);", prepare);
        Assert.DoesNotContain("\"AssetAudio_Format\"", tab, StringComparison.Ordinal);
        Assert.False(EnglishResources.All.ContainsKey("AssetAudio_Format"));

        var text = EnglishResources.All["AssetAudio_FileFormat"];
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        Assert.Equal("KILL65.ACM \u00B7 22,050 Hz \u00B7 16-bit",
            string.Format(CultureInfo.GetCultureInfo("en-US"), text, "KILL65.ACM", 22_050, 16));
    }
}
