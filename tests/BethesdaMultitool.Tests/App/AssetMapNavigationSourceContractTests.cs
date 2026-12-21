using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI-only wiring of Open in Map Viewer (assets preview rework D3), which the portable test target cannot
///     instantiate: the command's order, Explore's navigation guard, the Maps route availability, the Maps viewer's
///     background catalog and its lifetime, the implicit-follow guard, the 2D fallback, and outside an installed game the
///     classic 2D pane's load that decides a file's card (the owner's rule of 2026-10-27).
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target. What a file's
///     target is and how it routes is Core and is tested for real (<c>AssetMapTargetTests</c>,
///     <c>AssetLevel2DOpenStatesTests</c>, <c>AssetLevel2DSourceArenaTests</c>, <c>AssetPreviewRoutingTests</c>,
///     <c>ClassicWorldAssetEntryTests</c>).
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
            "AssetMapTarget.Resolve(node, MapsRouteOwned, world, catalog, _level2D.StateOf)");
        // Without a world adapter the pane's finished 2D loads decide, not the name alone: the command keeps them.
        Assert.DoesNotContain("AssetLevel2DSource.CanOpen", command, StringComparison.Ordinal);
        Assert.Contains("private readonly AssetLevel2DOpenStates _level2D = new();", command, StringComparison.Ordinal);
        Assert.Contains("_level2D.Record(node, opened);",
            SourceContract.Extract(command, "internal void RecordLevel2D(AssetNode node, bool opened)", "\n    }\n"),
            StringComparison.Ordinal);
        Assert.Contains("_level2D.Clear();",
            SourceContract.Extract(command, "internal void ClearLevel2D()", "\n    }\n"), StringComparison.Ordinal);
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
    ///     The pane's map card, the status row's compact button and the accelerator reach the one command; a catalog's
    ///     arrival and a Maps route change re-resolve the previewed file, re-routing it only when the card appears or
    ///     leaves; the gallery menu gets the command's resolution and opener. The compact button stands only for an Arena
    ///     level kept for its 3D preview outside an installed game (the owner's decision of 2026-10-28), never beside the
    ///     card. ⛔ Control: the two buttons are the only elements that click the command.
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
        Assert.Equal("Assets.OpenInMaps", (string?)open.Attribute("AutomationProperties.AutomationId"));
        var compact = Assert.Single(markup.Descendants(),
            element => (string?)element.Attribute(xaml + "Name") == "AssetPreviewOpenInMapsButton");
        Assert.Equal("Assets.PreviewOpenInMaps", (string?)compact.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("Collapsed", (string?)compact.Attribute("Visibility"));
        Assert.Equal(2, markup.Descendants().Count(static element =>
            (string?)element.Attribute("Click") == "OpenInMaps_Click"));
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
        Assert.DoesNotContain("AssetPreview_ShownInMaps", preview, StringComparison.Ordinal);
        var refresh = SourceContract.Extract(preview, "private void RefreshMapTarget()", "\n    }\n");
        SourceContract.AssertOrder(refresh, "_mapCommand.Resolve(node)",
            "if (AssetPreviewRouting.RoutesAgain(surface, _mapCardShown, _previewProbesDeclined))", "ShowPreview(node);",
            "ShowMapTarget(node, surface);");
        var explore = SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs");
        SourceContract.AssertOrder(explore, "internal void SetMapsRouteOwned(bool owned)",
            "_mapCommand.SetMapsRouteOwned(owned)", "RefreshMapTarget();");
        SourceContract.AssertContainsIgnoringWhitespace("_mapCommand.Resolve, OpenTileInMaps",
            SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"));
    }

    /// <summary>
    ///     The owner's exception of 2026-10-28 in the pane: an Arena level outside an installed game keeps its 3D preview
    ///     with the status row's compact button beside it while it has a target and no card shows; once the probes decline
    ///     it (a raw city quarter, or a level whose 3D assembly yields no scene) it shows the card, and a later
    ///     re-resolution moves it between the card and the no-preview line in place instead of probing again; every
    ///     selection and the source's close forget that. What a file routes to, whether the compact button stands and
    ///     whether a re-resolution routes again are Core and tested for real (<c>AssetPreviewRoutingTests</c>); the pane
    ///     only calls them. ⛔ Control: the compact button's visibility is written only where the card's is decided and
    ///     where the pane is cleared, so it never stands beside the card or for another file; the fallback returns before
    ///     the no-preview placeholder; the re-resolution never calls Select itself, so it cannot bypass the declined
    ///     state.
    /// </summary>
    [Fact]
    public void TheArenaException_KeepsTheCompactButtonAndFallsBackToTheCard()
    {
        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");

        var show = SourceContract.Extract(preview,
            "private void ShowPreview(AssetNode node, bool forExtraction = false)", "\n    }\n");
        SourceContract.AssertOrder(show, "_previewNode = node;", "_previewProbesDeclined = false;",
            "_previewMapTarget = _mapCommand.Resolve(node);", "ShowMapTarget(node, surface);", "ShowMeshOrLevel(node);");

        var target = SourceContract.Extract(preview, "private void ShowMapTarget(AssetNode node, AssetPreviewSurface surface)",
            "\n    }\n");
        SourceContract.AssertOrder(target, "_mapCardShown = surface == AssetPreviewSurface.MapCard && target is not null;",
            "AssetPreviewOpenInMapsButton.Visibility = AssetPreviewRouting.ShowsCompactButton(node, target, _mapCardShown)");
        Assert.Equal(2, SourceContract.CountOccurrences(preview, "AssetPreviewOpenInMapsButton.Visibility ="));

        var none = SourceContract.Extract(preview, "private void ShowNoPreview(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(none, "ReferenceEquals(node, _previewNode)",
            "AssetPreviewRouting.WhenProbesDecline(node, _previewMapTarget) == AssetPreviewSurface.MapCard",
            "_previewProbesDeclined = true;", "ShowMapTarget(node, AssetPreviewSurface.MapCard);", "return;",
            "ShowNoPreviewPlaceholder(node);");

        // The decisions are Core (AssetPreviewRoutingTests.AnArenaLevel_ReresolvedAcrossTheTwoDLoad_IsNeverProbedTwice);
        // the pane only calls them, and a declined file moves between the card and the no-preview line in place.
        var refresh = SourceContract.Extract(preview, "private void RefreshMapTarget()", "\n    }\n");
        SourceContract.AssertOrder(refresh, "_mapCommand.Resolve(node)",
            "AssetPreviewRouting.AfterReresolve(_sourceSnapshot, node, _nativeDocument is not null, target,",
            "_previewProbesDeclined);",
            "if (AssetPreviewRouting.RoutesAgain(surface, _mapCardShown, _previewProbesDeclined))", "ShowPreview(node);",
            "_previewMapTarget = target;", "ShowMapTarget(node, surface);", "if (_previewProbesDeclined)",
            "ShowNoPreviewPlaceholder(node);");
        Assert.DoesNotContain("AssetPreviewRouting.Select(", refresh, StringComparison.Ordinal);

        var clear = SourceContract.Extract(preview, "private void ClearPreview()", "\n    }\n");
        SourceContract.AssertOrder(clear, "_previewProbesDeclined = false;",
            "AssetPreviewOpenInMapsButton.Visibility = Visibility.Collapsed;");
    }

    /// <summary>
    ///     Under the map card the pane says only that there is no 3D preview: an Arena level outside an installed game
    ///     whose 3D preview cannot be built shows the card, the short line under it, and the reader's reason in the log
    ///     (the owner's note of 2026-11-11: the reasons shown in the pane have tended to be too long). ⛔ Control: every
    ///     other file keeps the full sentence with its reason on the status line; the reason is computed once, before
    ///     the branch, so the log and the line cannot disagree; and the short line is written only for the file the
    ///     card is showing.
    /// </summary>
    [Fact]
    public void UnderTheCard_AFailed3DPreviewShowsTheShortLineAndLogsTheReason()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var show = SourceContract.Extract(tab, "private void ShowMeshOrLevel(AssetNode node)", "\n    }\n");
        var failed = SourceContract.Extract(show, "if (scene is null)", "return;");

        SourceContract.AssertOrder(failed, "HideMesh();", "ShowNoPreview(node);",
            "var reason = prepared.Warning ?? Strings.Get(\"AssetPreview_NoModelGeometry\");",
            "if (_mapCardShown && ReferenceEquals(node, _previewNode))",
            "RuntimeLocalization.SetText(AssetPreviewStatusText, \"AssetMapCard_NoModelPreview\");",
            "Logger.Instance.Info(\"[AssetBrowser] {0} has no 3D preview: {1}\", node.Name, reason);",
            "else",
            "RuntimeLocalization.SetText(AssetPreviewStatusText, \"AssetPreview_ModelUnavailable\", node.Name,",
            "reason);");
        Assert.Equal(1, SourceContract.CountOccurrences(show, "\"AssetPreview_ModelUnavailable\""));
        Assert.Equal(1, SourceContract.CountOccurrences(show, "\"AssetMapCard_NoModelPreview\""));
    }

    /// <summary>
    ///     Outside an installed game the classic 2D pane's load decides a file's card (the owner's rule of 2026-10-27).
    ///     ShowLevel2D starts the load for every map file while the world viewer does not show the source: the world
    ///     viewer's exit and the not-a-map exit are the only ways out before it, and the load runs under no condition.
    ///     The worker only loads, through the pane's load, which answers a reader fault as "cannot open"; the apply
    ///     shows the result first and then, in a finally, records it and resolves the previewed file again, with no
    ///     early exit that could skip the record; a first layer that does not draw counts as "cannot open" (the catch
    ///     falls through to the could-not-read fallback), and the control draws that layer inside SetSource, so its
    ///     failure reaches the apply; closing the source forgets every record. ⛔ Control: each of these fails here: a
    ///     skipped load (an exit or a condition before it, such as a lazy load while Maps is hidden, would leave every
    ///     such file on a provisional card), an early exit in the apply (a refused file would keep its card), a record
    ///     on the worker (off the UI thread, and for superseded loads too) and a failed first draw answered as "opens"
    ///     or rethrown (the card would stay for a file the Map Viewer could not draw, or the Maps pane would show an
    ///     undrawn map instead of the could-not-read line).
    /// </summary>
    [Fact]
    public void TheTwoDLoad_DecidesTheCardOutsideAnInstall()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var showLevel = SourceContract.Extract(tab, "private void ShowLevel2D(AssetNode node)", "\n    }\n");
        var loadStart = showLevel.IndexOf("_levelPreviewWork = Task.WhenAll(_levelPreviewWork, RunPreviewAsync(_levelLoad,", StringComparison.Ordinal);
        Assert.True(loadStart >= 0, "ShowLevel2D no longer starts the pane's load.");
        // Only the world viewer's exit and the not-a-map exit come before the load, each on its own condition, and the
        // load starts a line of the method's own block: a load skipped any other way would leave the card provisional.
        var beforeLoad = showLevel[..loadStart];
        Assert.Equal(2, SourceContract.CountOccurrences(beforeLoad, "return;"));
        Assert.Contains("if (_worldMaps.IsActive)\n", beforeLoad, StringComparison.Ordinal);
        Assert.Contains("if (session is null || !AssetLevel2DSource.CanOpen(node))\n", beforeLoad,
            StringComparison.Ordinal);
        Assert.EndsWith("\n        ", beforeLoad, StringComparison.Ordinal);
        var load = showLevel[loadStart..];
        var applyStart = load.IndexOf("source =>", StringComparison.Ordinal);
        var discardStart = load.IndexOf("Level2dMap.DiscardSource", StringComparison.Ordinal);
        Assert.True(applyStart > 0 && discardStart > applyStart, "The pane's load has no apply and discard.");
        var work = load[..applyStart];
        var apply = load[applyStart..discardStart];

        Assert.Contains("token => AssetLevel2DSource.TryOpenForPane(session, node,", work, StringComparison.Ordinal);
        Assert.DoesNotContain("RecordLevel2D", work, StringComparison.Ordinal);
        Assert.DoesNotContain("RefreshMapTarget", work, StringComparison.Ordinal);
        SourceContract.AssertOrder(apply, "opened = ShowLevel2DSource(node, source);", "finally",
            "_mapCommand.RecordLevel2D(node, opened);", "RefreshMapTarget();");
        Assert.DoesNotContain("return", apply, StringComparison.Ordinal);
        Assert.Contains("Level2dMap.DiscardSource", load[discardStart..], StringComparison.Ordinal);
        // The bare TryOpen let a reader fault skip the apply, leaving the previous file's map and the card standing.
        Assert.DoesNotContain("AssetLevel2DSource.TryOpen(", showLevel, StringComparison.Ordinal);

        var shown = SourceContract.Extract(tab,
            "private bool ShowLevel2DSource(AssetNode node, ILevel2DSource? source)", "\n    }\n");
        SourceContract.AssertOrder(shown, "if (source is not null)", "Level2dMap.SetSource(source);",
            "return source.Layers.Count > 0;", "catch (Exception exception)", "Level2dMap.SetSource(null);",
            "MapViewerPlaceholder.Text = $\"{node.Name} could not be read as a level.\";", "return false;");
        // A first draw that throws falls through to the fallback: the catch neither returns nor rethrows, and the drawn
        // map's layer test and the fallback's false are the helper's only exits.
        var caught = shown.IndexOf("catch (Exception exception)", StringComparison.Ordinal);
        var drawFailed = shown[caught..shown.IndexOf("Level2dMap.SetSource(null);", caught, StringComparison.Ordinal)];
        Assert.DoesNotContain("return", drawFailed, StringComparison.Ordinal);
        Assert.DoesNotContain("throw", drawFailed, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(shown, "return "));
        Assert.DoesNotContain("RecordLevel2D", shown, StringComparison.Ordinal);

        var close = SourceContract.Extract(tab, "private async Task CloseSourceCoreAsync(int generation)", "\n    }\n");
        SourceContract.AssertOrder(close, "_levelLoad.Cancel();", "_mapCommand.ClearLevel2D();", "ClearPreview();");
        SourceContract.AssertOrder(close, "await _levelPreviewWork;", "Level2dMap.RetireSources();", "var lease = _sourceLease;",
            "_sourceLease = null;");

        var control = SourceContract.ReadAppSource("Level2dMapControl.cs");
        var setSource = SourceContract.Extract(control, "public void SetSource(ILevel2DSource? source)", "\n    }\n");
        SourceContract.AssertOrder(setSource, "_sources.Replace(source);", "ShowSource(source);", "finally", "TryReleaseRetiredSources();");
        var showSource = SourceContract.Extract(control, "private void ShowSource(ILevel2DSource? source)", "\n    }\n");
        SourceContract.AssertOrder(showSource, "_selectingFirstLayer = true;", "_layerPicker.SelectedIndex = 0;",
            "_selectingFirstLayer = false;", "ShowSelectedLayer();");
        SourceContract.AssertOrder(control, "_layerPicker.SelectionChanged +=", "if (!_selectingFirstLayer)",
            "ShowSelectedLayer();");
    }

    /// <summary>
    ///     Outside an installed game a file's card waits on the classic 2D pane's load, so every entry point that
    ///     previews a file starts that load first: the tree, the gallery and a revealed node call ShowLevel2D, under no
    ///     condition, on the line before ShowPreview. So do the three entry points of the extraction page: the checked
    ///     file shown as the trim or palette source, the browsed file shown again when the page returns to the preview,
    ///     and a played file that is not the previewed one; each of those previews only under its own condition, and
    ///     the load and the preview are the two statements of that one block. The first two conditions are the
    ///     extraction settings pane's (AssetExtractionSettingsPane, a collaborator of the tab), and their blocks are
    ///     two methods of the tab, ShowExtractionPreview and ShowBrowsedPreview: each is the load and then the preview
    ///     and nothing else, and they are all the pane is given to preview with. The only other ShowPreview call is
    ///     RefreshMapTarget's re-route, which a finished load triggers. ⛔ Control: a new entry point without the load
    ///     changes the count here, and an entry point that starts the load only sometimes (a lazy load) breaks its
    ///     pair, as does a pane handed ShowPreview itself; any of them would leave every such file on a provisional
    ///     card. A load skipped inside ShowLevel2D fails <see cref="TheTwoDLoad_DecidesTheCardOutsideAnInstall" />.
    /// </summary>
    [Fact]
    public void EveryPreviewEntryPoint_StartsThe2DLoadFirst()
    {
        // Each pair is two statements of the handler's own block: a condition around the load would indent it or part
        // it from the preview.
        Assert.Contains("\n        ShowLevel2D(node);\n        ShowPreview(node);",
            SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
                "private void AssetTreeView_SelectionChanged(", "\n    }\n"), StringComparison.Ordinal);
        Assert.Contains("\n        ShowLevel2D(item.Node);\n        ShowPreview(item.Node);",
            SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
                "private void GallerySelectionChanged(", "\n    }\n"), StringComparison.Ordinal);
        Assert.Contains("\n        ShowLevel2D(node);\n        ShowPreview(node);",
            SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs"),
                "private bool RevealNode(AssetNode node)", "\n    }\n"), StringComparison.Ordinal);
        // The extraction page's three: the condition decides whether the file is previewed at all, and the load is the
        // first of the block's two statements. The first two conditions are the settings pane's, a collaborator that
        // cannot preview by itself: what its block calls is a method of the tab whose two statements are the pair.
        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        Assert.Contains(
            "\n    private void ShowExtractionPreview(AssetNode required)\n    {\n        ShowLevel2D(required);\n" +
            "        ShowPreview(required, forExtraction: true);\n    }\n", preview, StringComparison.Ordinal);
        Assert.Contains(
            "\n    private void ShowBrowsedPreview(AssetNode browsed)\n    {\n        ShowLevel2D(browsed);\n" +
            "        ShowPreview(browsed);\n    }\n", preview, StringComparison.Ordinal);
        var pane = SourceContract.ReadAppSource("AssetExtractionSettingsPane.cs");
        Assert.Contains("\n        {\n            _showExtractionPreview(required);\n        }\n",
            SourceContract.Extract(pane, "internal void UpdateExtractionSelection()", "\n    }\n"),
            StringComparison.Ordinal);
        Assert.Contains("\n        {\n            _showBrowsedPreview(browsed);\n        }\n",
            SourceContract.Extract(pane, "internal void SetExtractionPage(bool extraction, bool toggle)", "\n    }\n"),
            StringComparison.Ordinal);
        // The pane names neither the load nor the preview, and the tab hands it the two methods and nothing else that
        // previews.
        Assert.Contains("internal sealed class AssetExtractionSettingsPane", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("partial class", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowLevel2D", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowPreview", pane, StringComparison.Ordinal);
        var create = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Export.cs"),
            "private AssetExtractionSettingsPane CreateExtractionSettingsPane()", "\n    }\n");
        SourceContract.AssertOrder(create, "showExtractionPreview: ShowExtractionPreview,",
            "showBrowsedPreview: ShowBrowsedPreview)");
        Assert.DoesNotContain("ShowLevel2D", create, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowPreview", create, StringComparison.Ordinal);
        Assert.Contains(
            "\n            {\n                ShowLevel2D(node);\n                ShowPreview(node);\n            }\n",
            SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
                "private async Task PlayAssetPreviewAsync(AssetNode node)", "\n    }\n"), StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
                "private void RefreshMapTarget()", "\n    }\n"),
            "ShowPreview(node);");

        var parts = Directory.EnumerateFiles(SourceContract.AppRoot, "AssetBrowserTab*.cs", SearchOption.AllDirectories)
            .Select(SourceContract.ReadSourceFile)
            .ToArray();
        // The definition, the six entry points and RefreshMapTarget's re-route.
        Assert.Equal(8, parts.Sum(static part => SourceContract.CountOccurrences(part, "ShowPreview(")));
        Assert.Equal(6, parts.Sum(static part => SourceContract.CountOccurrences(part, "ShowLevel2D(")) - 1);
        Assert.Single(parts, static part => part.Contains(
            "private void ShowPreview(AssetNode node, bool forExtraction = false)", StringComparison.Ordinal));
        // The pane is created in that one place, so the two methods are all it is ever given.
        Assert.Equal(1, parts.Sum(static part =>
            SourceContract.CountOccurrences(part, "new AssetExtractionSettingsPane(")));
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
        var open = SourceContract.Extract(pane,
            "internal bool OpenEntry(string entryId, WorldViewerMode mode, ulong? elementId = null)", "\n    }\n");
        Assert.Contains("_pending = new PendingEntry(entryId, mode, Explicit: true) { ElementId = elementId };",
            open, StringComparison.Ordinal);
        var apply = SourceContract.Extract(pane, "private void ApplyPendingEntry()", "\n    }\n");
        SourceContract.AssertOrder(apply, "if (!pending.Explicit && !catalog.TryGetEntry(pending.EntryId, out _))",
            "else if (pending.ElementId is { } elementId)",
            "_ = SelectAsync(host, pending.EntryId, pending.Mode, () =>",
            "version == _entryNavigationVersion", "host.Mode == WorldViewerMode.Map2D",
            "host.CurrentEntry?.Id == pending.EntryId", "host.NavigateToElement(elementId);",
            "_ = SelectAsync(host, pending.EntryId, pending.Mode);");
        // The requested mode belongs to the destination entry; preselecting it would change the current view.
        Assert.DoesNotContain("TrySetMode(", apply, StringComparison.Ordinal);
        var select = SourceContract.Extract(pane, "private async Task SelectAsync(", "\n    }\n");
        SourceContract.AssertOrder(select,
            "var shown = await host.SelectEntryAsync(entryId, mode, CancellationToken.None);",
            "!shown && mode == WorldViewerMode.Scene3D", "host.CurrentEntry is { HasMap2D: true } entry",
            "host.TrySetMode(WorldViewerMode.Map2D)",
            "Logger.Instance.Warn(\"[Maps] {0}: the 3D scene could not be shown; showing its map: {1}\"");
        Assert.DoesNotContain("the host reports an unknown entry", pane, StringComparison.Ordinal);
    }
}
