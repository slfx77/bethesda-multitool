using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI-only wiring of Open in Map Viewer (assets preview rework D3), which the portable test target cannot
///     instantiate: the command's order, Explore's navigation guard, the Maps route availability, the Maps viewer's
///     background catalog and its lifetime, the implicit-follow guard and the 2D fallback.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target. What a file's
///     target is and how it routes is Core and is tested for real (<c>AssetMapTargetTests</c>,
///     <c>AssetPreviewRoutingTests</c>, <c>ClassicWorldAssetEntryTests</c>).
/// </remarks>
public sealed class AssetMapNavigationSourceContractTests
{
    /// <summary>
    ///     The command resolves the file's target again, tells the Map Viewer what to open (an explicit 3D request for a world
    ///     entry, the classic 2D pane for a file of a source without an adapter), and only then raises the map view request.
    /// </summary>
    [Fact]
    public void TheCommand_ResolvesThenOpensThenRaisesTheRequest()
    {
        var command = SourceContract.ReadAppSource("AssetMapCommand.cs");
        var invoke = SourceContract.Extract(command, "internal bool Invoke(AssetNode node)", "\n    }\n");

        SourceContract.AssertOrder(invoke,
            "AssetMapViewRequest.TryCreate(selection, snapshot, node, Resolve(node))",
            "_worldMaps.OpenEntry(entryId, WorldViewerMode.Scene3D)",
            "_showLevel2D(node);",
            "_mapViewRequested(request);");
        var resolve = SourceContract.Extract(command, "internal AssetMapTarget? Resolve(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(resolve, "_worldMaps.EnsureCatalog();",
            "AssetMapTarget.Resolve(node, MapsRouteOwned, world, catalog, AssetLevel2DSource.CanOpen)");
        Assert.Contains("internal sealed class AssetMapCommand", command, StringComparison.Ordinal);
        Assert.DoesNotContain("partial class", command, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Explore shows Maps for a request from the current source, as the Data pane's map selection does; neither the busy
    ///     record pane nor an opening's record load holds it back, since navigation reads no record. It owns the route's
    ///     availability and unsubscribes at disposal.
    /// </summary>
    [Fact]
    public void Explore_NavigatesForTheCurrentSourceOnly()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        var handler = SourceContract.Extract(explore, "private void OnMapViewRequested(AssetMapViewRequest request)",
            "\n    }\n");

        SourceContract.AssertOrder(handler, "_disposed", "ReferenceEquals(request.Snapshot, _browser.Current)",
            "request.Snapshot.CancellationToken.IsCancellationRequested", "WorkspaceShell.SelectedView = \"maps\";");
        Assert.DoesNotContain("IsBusy", handler, StringComparison.Ordinal);
        Assert.DoesNotContain("_openCancellation", handler, StringComparison.Ordinal);
        SourceContract.AssertOrder(explore, "AssetsBrowser.ArchiveOpenRequested += OnArchiveOpenRequested;",
            "AssetsBrowser.MapViewRequested += OnMapViewRequested;");
        var availability = SourceContract.Extract(explore, "private void UpdateAvailability()", "\n    }\n");
        SourceContract.AssertOrder(availability, "ExploreViewPolicy.UsesClassicMaps(_hasRecords, DataBrowser.SourceType)",
            "AssetsBrowser.SetMapsRouteOwned(classicMaps);");
        var dispose = SourceContract.Extract(explore, "private async Task DisposeCoreAsync()", "\n    }\n");
        Assert.Contains("AssetsBrowser.MapViewRequested -= OnMapViewRequested;", dispose, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The pane's map card, compact button and accelerator reach the one command; a catalog's arrival and a Maps route
    ///     change re-resolve the previewed file, re-routing it only when the card appears or leaves; the gallery menu gets
    ///     the command's resolution and opener.
    /// </summary>
    [Fact]
    public void ThePane_ReachesTheCommandFromEveryEntryPoint()
    {
        var markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var card = Assert.Single(markup.Descendants(), element => (string?)element.Attribute(xaml + "Name") == "AssetMapCard");
        Assert.Equal("Assets.MapCard", (string?)card.Attribute("AutomationProperties.AutomationId"));
        var open = Assert.Single(markup.Descendants(),
            element => (string?)element.Attribute(xaml + "Name") == "AssetOpenInMapsButton");
        var compact = Assert.Single(markup.Descendants(),
            element => (string?)element.Attribute(xaml + "Name") == "AssetPreviewOpenInMapsButton");
        Assert.Equal("Assets.OpenInMaps", (string?)open.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("Assets.PreviewOpenInMaps", (string?)compact.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("OpenInMaps_Click", (string?)open.Attribute("Click"));
        Assert.Equal("OpenInMaps_Click", (string?)compact.Attribute("Click"));

        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        SourceContract.AssertOrder(tab, "_worldMaps = new ClassicWorldMapPane(WorldViewerSlot);",
            "_mapCommand = new AssetMapCommand(", "_worldMaps.CatalogChanged += WorldMaps_CatalogChanged;",
            "InitializeGallery(localization);");
        Assert.Contains("args.Handled = _mapCommand.Invoke(node);", tab, StringComparison.Ordinal);
        var dispose = SourceContract.Extract(tab, "private async Task DisposeCoreAsync()", "\n    }\n");
        Assert.Contains("_worldMaps.CatalogChanged -= WorldMaps_CatalogChanged;", dispose, StringComparison.Ordinal);

        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        var refresh = SourceContract.Extract(preview, "private void RefreshMapTarget()", "\n    }\n");
        SourceContract.AssertOrder(refresh, "_mapCommand.Resolve(node)",
            "if ((surface == AssetPreviewSurface.MapCard) != _mapCardShown)", "ShowPreview(node);",
            "ShowMapTarget(node, surface);");
        var explore = SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs");
        SourceContract.AssertOrder(explore, "internal void SetMapsRouteOwned(bool owned)",
            "_mapCommand.SetMapsRouteOwned(owned)", "RefreshMapTarget();");
        SourceContract.AssertContainsIgnoringWhitespace("_mapCommand.Resolve, OpenTileInMaps",
            SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"));
    }

    /// <summary>
    ///     The Maps viewer raises CatalogChanged after the host's own load and after the background load; closing the source
    ///     and disposing the pane cancel the background load and await it before the source is disposed.
    /// </summary>
    [Fact]
    public void TheBackgroundCatalog_IsAnnouncedAndDrainedBeforeTheSourceGoes()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");

        var open = SourceContract.Extract(pane, "private async Task OpenSourceAsync(", "\n    }\n");
        SourceContract.AssertOrder(open, "await host.SetSourceAsync(source, CancellationToken.None);",
            "ApplyPendingEntry();", "CatalogChanged?.Invoke(this, EventArgs.Empty);");
        var background = SourceContract.Extract(pane, "private async Task LoadCatalogInBackgroundAsync(", "\n    }\n");
        SourceContract.AssertOrder(background, "source.LoadCatalogAsync(token)", "ReferenceEquals(source, _source)",
            "_catalog = catalog;", "CatalogChanged?.Invoke(this, EventArgs.Empty);");
        var ensure = SourceContract.Extract(pane, "internal void EnsureCatalog()", "\n    }\n");
        SourceContract.AssertOrder(ensure, "_catalogLoadGeneration == source.CurrentGeneration",
            "_catalogLoad = LoadCatalogInBackgroundAsync(source, cancellation.Token);");

        var close = SourceContract.Extract(pane, "internal Task CloseSourceAsync()", "\n    }\n");
        SourceContract.AssertOrder(close, "_host?.ClearSource();", "CancelCatalogLoad();", "CloseSourceCoreAsync()");
        var closeCore = SourceContract.Extract(pane, "private async Task CloseSourceCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(closeCore, "await DrainCatalogLoadAsync();", "await source.DisposeAsync();");
        var dispose = SourceContract.Extract(pane, "private async Task DisposeCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "CancelCatalogLoad();", "await host.DisposeAsync();",
            "await DrainCatalogLoadAsync();", "await source.DisposeAsync();");
    }

    /// <summary>
    ///     A selection Maps follows is applied only when the shown catalog lists it; Open in Map Viewer's explicit request
    ///     always is, with its view, and a 3D request whose scene fails while its entry stays open falls back to the map and
    ///     says why in the log.
    /// </summary>
    [Fact]
    public void TheMapsViewer_GuardsImplicitEntriesAndFallsBackTo2D()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");

        Assert.Contains("_pending = new PendingEntry(entryId, null, Explicit: false);",
            SourceContract.Extract(pane, "internal void ShowAsset(AssetNode node)", "\n    }\n"), StringComparison.Ordinal);
        Assert.Contains("_pending = new PendingEntry(entryId, mode, Explicit: true);",
            SourceContract.Extract(pane, "internal bool OpenEntry(string entryId, WorldViewerMode mode)", "\n    }\n"),
            StringComparison.Ordinal);
        var apply = SourceContract.Extract(pane, "private void ApplyPendingEntry()", "\n    }\n");
        SourceContract.AssertOrder(apply, "if (!pending.Explicit && !catalog.TryGetEntry(pending.EntryId, out _))",
            "host.TrySetMode(mode);", "_ = SelectAsync(host, pending.EntryId, pending.Mode);");
        var select = SourceContract.Extract(pane, "private async Task SelectAsync(", "\n    }\n");
        SourceContract.AssertOrder(select,
            "var shown = await host.SelectEntryAsync(entryId, mode, CancellationToken.None);",
            "!shown && mode == WorldViewerMode.Scene3D", "host.CurrentEntry is { HasMap2D: true } entry",
            "host.TrySetMode(WorldViewerMode.Map2D)",
            "Logger.Instance.Warn(\"[Maps] {0}: the 3D scene could not be shown; showing its map: {1}\"");
        Assert.DoesNotContain("the host reports an unknown entry", pane, StringComparison.Ordinal);
    }
}
