using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI wiring of opening a container from a folder's tree and the way back, which cannot run headless:
///     the double-click takes the Open archive button's own request, Back is one named button, and Explore keeps the
///     trail step only for a source that was replaced. The trail itself runs for real in ExploreArchiveTrailTests and
///     the classification in AssetTreeBuilderContainerTests; these pins name members and their order only.
/// </summary>
public sealed class ArchiveReturnSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The tree takes a double-click; Back is a collapsed, named button with its AutomationId.</summary>
    [Fact]
    public void Markup_HasTheDoubleClickAndTheBackButton()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var tree = Assert.Single(document.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "AssetTreeView");
        Assert.Equal("AssetTreeView_DoubleTapped", (string?)tree.Attribute("DoubleTapped"));

        var back = Assert.Single(document.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "ArchiveReturnButton");
        Assert.Equal("Button", back.Name.LocalName);
        Assert.Equal("Assets.ArchiveReturn", (string?)back.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("Assets_ArchiveReturn", (string?)back.Attributes()
            .Single(attribute => attribute.Name.LocalName == "RuntimeLocalization.Uid"));
        Assert.Equal("Collapsed", (string?)back.Attribute("Visibility"));
        Assert.Equal("ArchiveReturn_Click", (string?)back.Attribute("Click"));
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
        SourceContract.AssertOrder(doubleTap, "TappedArchiveOpenRequest(args.OriginalSource)",
            "args.Handled = true;", "ArchiveOpenRequested.Invoke(request);");
        var tapped = SourceContract.Extract(archives, "private AssetArchiveOpenRequest? TappedArchiveOpenRequest(",
            "\n    }\n");
        SourceContract.AssertOrder(tapped, "VisualTreeHelper.GetParent(", "TreeViewNode { Content: AssetNode node }",
            "AssetArchiveOpenRequest.TryCreate(");
        Assert.DoesNotContain("SelectedNode", doubleTap, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectedNode", tapped, StringComparison.Ordinal);
        var click = SourceContract.Extract(archives, "private void OpenSelectedArchive_Click(", "\n    }\n");
        SourceContract.AssertOrder(click, "CurrentArchiveOpenRequest()", "ArchiveOpenRequested?.Invoke(request);");
    }

    /// <summary>
    ///     Every opening asks the trail once it has finished (ExploreArchiveTrail.Settle, tested for real in
    ///     ExploreArchiveTrailTests) and Back shows its answer; Back reveals the container only when the trail says
    ///     it left a step. The near misses are a trail decided in the tab, and a reveal before the folder is attached.
    /// </summary>
    [Fact]
    public void Explore_AsksTheTrailAfterEachOpening()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        var tracked = SourceContract.Extract(explore, "private async Task<ExploreTrailDecision> OpenTrackedAsync(",
            "\n    }\n");
        SourceContract.AssertOrder(tracked, "var before = _plan;", "await OpenSourceAsync(path, autoOpen);",
            "_archiveTrail.Settle(", "ShowArchiveReturn(decision.BackName);");
        var enter = SourceContract.Extract(explore, "private async void OnArchiveOpenRequested(", "\n    }\n");
        Assert.Contains("OpenTrackedAsync(request.Path, ExploreOpeningRoute.Tree, request.Node.VirtualPath)", enter,
            StringComparison.Ordinal);
        var back = SourceContract.Extract(explore, "private async void OnArchiveReturnRequested(", "\n    }\n");
        SourceContract.AssertOrder(back, "_archiveTrail.Current",
            "await OpenTrackedAsync(back.SourcePath, ExploreOpeningRoute.Back);", "ExploreTrailChange.Leave",
            "AssetsBrowser.RevealNode(left.SelectedVirtualPath);");
        var open = SourceContract.Extract(explore, "internal async Task OpenSourceAsync(", "\n    }\n");
        Assert.DoesNotContain("_archiveTrail", open, StringComparison.Ordinal);

        SourceContract.AssertOrder(explore, "AssetsBrowser.MapViewRequested += OnMapViewRequested;",
            "AssetsBrowser.ArchiveReturnRequested += OnArchiveReturnRequested;");
        var dispose = SourceContract.Extract(explore, "private async Task DisposeCoreAsync()", "\n    }\n");
        Assert.Contains("AssetsBrowser.ArchiveReturnRequested -= OnArchiveReturnRequested;", dispose,
            StringComparison.Ordinal);
    }
}
