using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI wiring of opening a container from a folder's tree and the way back, which cannot run headless:
///     the double-click takes the Open archive button's own request, Up one level is one named button whose level is
///     the folder the gallery shows, and Explore keeps the trail step only for a source that was replaced. The trail
///     and the levels run for real in ExploreArchiveTrailTests and ExploreLevelsTests, the classification in
///     AssetTreeBuilderContainerTests; these pins hold only what a regression would break.
/// </summary>
public sealed class ArchiveReturnSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The tree takes a double-click; Up one level is a collapsed, disabled, named button, and Alt+Up is its
    ///     accelerator, listed for F1. The near misses: the old Back button left beside it, an accelerator with no
    ///     registry row.
    /// </summary>
    [Fact]
    public void Markup_HasTheDoubleClickAndUpOneLevel()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var tree = Assert.Single(document.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "AssetTreeView");
        Assert.Equal("AssetTreeView_DoubleTapped", (string?)tree.Attribute("DoubleTapped"));

        var up = Assert.Single(document.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "UpOneLevelButton");
        Assert.Equal("Button", up.Name.LocalName);
        Assert.Equal("Assets.UpOneLevel", (string?)up.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("Collapsed", (string?)up.Attribute("Visibility"));
        Assert.Equal("UpOneLevel_Click", (string?)up.Attribute("Click"));
        Assert.DoesNotContain(document.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "ArchiveReturnButton");

        var accelerator = Assert.Single(document.Descendants(), element =>
            element.Name.LocalName == "KeyboardAccelerator" && (string?)element.Attribute("Key") == "Up");
        Assert.Equal("Menu", (string?)accelerator.Attribute("Modifiers"));
        Assert.Equal("UpOneLevel_Invoked", (string?)accelerator.Attribute("Invoked"));
        Assert.Single(KeyboardShortcutRegistry.ForGroup("Asset Browser"), s => s.Keys == "Alt+Up");
    }

    /// <summary>
    ///     The level is the folder the gallery shows (M1 of the review: with Include subfolders on, the tree's
    ///     selection is a tile's leaf and Up one level went DOWN), and every new gallery scope refreshes the button.
    ///     The near misses: a level taken from the tree's selection first, and a button left on the previous scope.
    /// </summary>
    [Fact]
    public void UpOneLevel_FollowsTheGallerysFolder()
    {
        var archives = SourceContract.ReadAppSource("AssetBrowserTab.Archives.cs");
        var offer = SourceContract.Extract(archives, "private ExploreLevelOffer? CurrentLevelOffer()", "\n    }\n");
        SourceContract.AssertOrder(offer, "_galleryProjection?.Folder ??", "ExploreLevels.Level(",
            "ExploreLevels.Offer(");
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var show = SourceContract.Extract(gallery, "private void ShowGallery(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(show, "projection.TryShowScope(", "UpdateUpOneLevel();");
    }

    [Fact]
    public void FolderSelectionRetiresArchiveActionsBeforeEnterOpensTheFocusedFolder()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        SourceContract.AssertOrder(gallery, "ItemsView.KeyDown += GalleryFolderKeyDown;",
            "ItemsView.KeyDown -= GalleryFolderKeyDown;");
        var selection = SourceContract.Extract(gallery, "private void GallerySelectionChanged(", "\n    }\n");
        SourceContract.AssertOrder(selection, "TryFocus(item.Node)", "SelectTreeNodeSilently(FindTreePath(item.Node));",
            "UpdateArchiveOpenCommand();", "ShowPreview(item.Node);");
        Assert.DoesNotContain("RevealNode(", selection, StringComparison.Ordinal);
        var enter = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Archives.cs"),
            "private void GalleryFolderKeyDown(", "\n    }\n");
        SourceContract.AssertOrder(enter, "VirtualKey.Enter", "args.OriginalSource is GridViewItem container",
            "TappedAssetNode(container)", "AssetNodeKind.Folder", "IsCurrentAssetNode(folder)", "RevealNode(folder)");
    }

    /// <summary>
    ///     A double-click opens the container whose row it landed on, through the request the Open archive button
    ///     builds (AssetArchiveOpenRequest.TryCreate), never the selected node. The near miss is a double-click on an
    ///     expand arrow or under the last item that opens whatever container is selected.
    /// </summary>
    [Fact]
    public void DoubleClick_OpensTheTappedRow()
    {
        var archives = SourceContract.ReadAppSource("AssetBrowserTab.Archives.cs");

        var doubleTap = SourceContract.Extract(archives, "private void AssetTreeView_DoubleTapped(", "\n    }\n");
        SourceContract.AssertOrder(doubleTap, "TappedAssetNode(args.OriginalSource)", "!IsCurrentAssetNode(node)",
            "RevealNode(node)", "AssetArchiveOpenRequest.TryCreate(selection, snapshot, node)",
            "ArchiveOpenRequested.Invoke(request);", "PlayAssetPreviewAsync(node)");
        var tapped = SourceContract.Extract(archives, "private AssetNode? TappedAssetNode(",
            "\n    }\n");
        Assert.DoesNotContain("SelectedNode", doubleTap, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectedNode", tapped, StringComparison.Ordinal);
        SourceContract.AssertOrder(tapped, "VisualTreeHelper.GetParent(", "if (element is CheckBox)",
            "AssetTreeView.NodeFromContainer(row)", "ItemsView.ItemFromContainer(container)", "IsCurrentGalleryTile(tile)");
        var browser = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        SourceContract.AssertOrderIgnoringWhitespace(browser, "_galleryArchiveDoubleTap = AssetTreeView_DoubleTapped;",
            "ItemsView.AddHandler(UIElement.DoubleTappedEvent, _galleryArchiveDoubleTap, true);");
        var play = SourceContract.Extract(browser, "private async Task PlayAssetPreviewAsync(", "\n    }\n");
        SourceContract.AssertOrder(play, "await preparation", "ReferenceEquals(node, _previewNode)", "IsCurrentAssetNode(node)",
            "ReferenceEquals(preparation, _previewPlaybackPreparation)", "_flic.Play()", "_audioSession.Play()");
        var click = SourceContract.Extract(archives, "private void OpenSelectedArchive_Click(", "\n    }\n");
        SourceContract.AssertOrder(click, "CurrentArchiveOpenRequest()", "ArchiveOpenRequested?.Invoke(request);");
    }

    /// <summary>
    ///     Every opening asks the trail once it has finished (ExploreArchiveTrail.Settle, tested for real in
    ///     ExploreArchiveTrailTests) and Up one level shows its answer; leaving a container reveals the container only
    ///     when the trail says it left a step. Checks are captured before replacing the source and passed back only
    ///     when the original parent source returns.
    /// </summary>
    [Fact]
    public void Explore_AsksTheTrailAfterEachOpening()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        var tracked = SourceContract.Extract(explore, "private async Task<ExploreTrailDecision> OpenTrackedAsync(",
            "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(tracked, "var before = _plan;",
            "var checkedAssets = route == ExploreOpeningRoute.Tree ? AssetsBrowser.CaptureArchiveReturnChecks() : [];",
            "await OpenSourceAsync(path, autoOpen, member, restore);",
            "_archiveTrail.Settle(route, !ReferenceEquals(_plan, before), before?.SourcePath, before?.AssetPath, "
            + "selectedVirtualPath, _plan?.AssetPath, checkedAssets);", "ShowLevels();", "ReleaseStagedArchives();");
        var enter = SourceContract.Extract(explore, "private async void OnArchiveOpenRequested(", "\n    }\n");
        Assert.Contains("OpenTrackedAsync(request.Path, ExploreOpeningRoute.Tree, request.Node.VirtualPath, member: request)", enter,
            StringComparison.Ordinal);
        var back = SourceContract.Extract(explore, "private async void OnArchiveReturnRequested(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(back, "_archiveTrail.Current",
            "await OpenTrackedAsync(back.SourcePath, ExploreOpeningRoute.Back);", "ExploreTrailChange.Leave",
            "var checkedAssets = ExploreArchiveTrail.SameFolder(left.AssetPath, _plan?.AssetPath) ? left.CheckedAssets : null;",
            "await AssetsBrowser.RevealNodeAsync(left.SelectedVirtualPath, checkedAssets);");
        var open = SourceContract.Extract(explore, "internal async Task OpenSourceAsync(", "\n    }\n");
        Assert.DoesNotContain("_archiveTrail", open, StringComparison.Ordinal);

        SourceContract.AssertOrder(explore, "AssetsBrowser.MapViewRequested += OnMapViewRequested;",
            "AssetsBrowser.ArchiveReturnRequested += OnArchiveReturnRequested;");
        var dispose = SourceContract.Extract(explore, "private async Task DisposeCoreAsync()", "\n    }\n");
        Assert.Contains("AssetsBrowser.ArchiveReturnRequested -= OnArchiveReturnRequested;", dispose,
            StringComparison.Ordinal);
    }
}
