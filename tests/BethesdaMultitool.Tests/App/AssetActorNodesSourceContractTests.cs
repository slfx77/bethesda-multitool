using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the App wiring of the Assets pane's actor nodes (plan slice A9) that cannot run headless, because App/**
///     is not compiled into the test framework: a selected actor is composed by the Actors tab's viewer route behind a tile
///     hold and shown only through the realized 3D viewer; tiles in both panes draw through the one tile route, which the
///     Actors tab's loader retires before its disk cache; Explore lends the Data pane's actor source and builds it when the
///     tree asks; and the tree offers an actor no export check. The rules themselves are tested for real in
///     AssetActorBranchTests, AssetActorBrowsingTests, AssetActorSourceTests, ActorTileRouteTests and ActorTileLaneTests.
/// </summary>
public sealed class AssetActorNodesSourceContractTests
{
    /// <summary>The Assets pane composes an actor exactly as the Actors tab's 3D view does, and shows it in its own viewer.</summary>
    [Fact]
    public void ASelectedActorIsComposedByTheActorsTabsViewerRoute()
    {
        var lend = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.AssetActors.cs"),
            "private Func<CancellationToken, BethesdaViewerScene?> PrepareAssetActorScene(", "\n    }\n");
        SourceContract.AssertOrder(lend,
            "var options = BuildNpcRenderOptions() with { Generation = null };",
            "using (gallery?.HoldForForeground())",
            "NpcBrowserWorkflowService.BuildViewerScene(service, actor, options, token)");

        var workflow = SourceContract.ReadAppSource("NpcBrowserWorkflowService.cs");
        SourceContract.AssertOrder(workflow,
            "return Task.Run(() => BuildViewerScene(service, npc, options, cancellationToken, includeModelFamilyAnimations),",
            "cancellationToken);");

        var show = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Actors.cs"),
            "private void ShowActor(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(show,
            "_actorSource?.PrepareScene(actor)",
            "RunPreviewAsync(_meshLoad, compose,",
            "var viewer = RealizeMeshViewer();",
            "viewer.SetScene(scene);");
        Assert.DoesNotContain("FindName(", show, StringComparison.Ordinal);

        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        Assert.Contains("else if (surface == AssetPreviewSurface.Actor) ShowActor(node);", preview,
            StringComparison.Ordinal);
    }

    /// <summary>Both panes draw tiles through the Actors tab's route, each in its own lane, and the route retires before the disk cache.</summary>
    [Fact]
    public void ActorTilesDrawThroughTheActorsTabsRoute()
    {
        var loader = SourceContract.ReadAppSource("ActorThumbnailLoader.cs");
        var begin = SourceContract.Extract(loader, "internal void BeginSession(", "internal void Request(");
        SourceContract.AssertOrder(begin,
            "ActorTilePersistence.Begin(records, service.TileDependencyRefusal, recipe,",
            "new NativeActorTileProducer(service, recipe, _persistence)",
            "new ActorTileRoute(producer, source, _scheduler)",
            "_loader.BeginContentSession(");
        Assert.Contains("route.Draw(request, _scheduler.DefaultLane, sessionToken)", loader, StringComparison.Ordinal);
        var dispose = SourceContract.Extract(loader, "public async ValueTask DisposeAsync()",
            "private ThumbnailContent Decode(");
        SourceContract.AssertOrder(dispose,
            "await _loader.DisposeAsync();",
            "await route.RetireAsync();",
            "await producer.DisposeAsync();",
            "persistence.Dispose();");

        var assets = SourceContract.ReadAppSource("AssetActorThumbnailLoader.cs");
        SourceContract.AssertOrder(assets,
            "_lane = route.CreateLane();",
            "route.CreateRequest(actor)",
            "_route.Draw(request, _lane, sessionToken)");

        var requested = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private void GalleryThumbnailRequested(", "\n    }\n");
        SourceContract.AssertOrder(requested,
            "item.Node.Kind == AssetNodeKind.Actor",
            "_actorTiles?.Request(item)",
            "_loader?.Request(item)");
    }

    /// <summary>
    ///     Explore relays the Data pane's actor source when records load and whenever it changes, and the Actors tab's own
    ///     populate builds it when the Assets pane expands the plugin node; both of the tab's lists publish it.
    /// </summary>
    [Fact]
    public void ExploreLendsTheActorSourceAndBuildsItWhenTheTreeAsks()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        Assert.Contains("AssetsBrowser.ActorsRequested += OnAssetActorsRequested;", explore, StringComparison.Ordinal);
        Assert.Contains("DataBrowser.AssetActorSourceChanged += OnAssetActorSourceChanged;", explore,
            StringComparison.Ordinal);
        Assert.Contains("AssetsBrowser.ActorsRequested -= OnAssetActorsRequested;", explore, StringComparison.Ordinal);
        Assert.Contains("DataBrowser.AssetActorSourceChanged -= OnAssetActorSourceChanged;", explore,
            StringComparison.Ordinal);
        var load = SourceContract.Extract(explore, "private async Task LoadRecordsAsync(", "\n    }\n");
        SourceContract.AssertOrder(load, "UpdateAvailability();", "SynchronizeAssetActors();");
        var request = SourceContract.Extract(explore, "private async void OnAssetActorsRequested(", "\n    }\n");
        SourceContract.AssertOrder(request, "await DataBrowser.RequestAssetActorsAsync();", "SynchronizeAssetActors();");

        var lend = SourceContract.ReadAppSource("SingleFileTab.AssetActors.cs");
        Assert.Contains("_tasks.RunExclusiveAsync(\"populate-npcs\", PopulateNpcBrowserAsync)", lend,
            StringComparison.Ordinal);
        var populate = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private async Task PopulateNpcBrowserAsync(", "private async Task<NpcBrowserService?> PopulateFromDmpAsync(");
        SourceContract.AssertOrder(populate, "_session.NpcBrowserPopulated = true;",
            "PublishAssetActors(actorList, service);");
        Assert.Contains("PublishAssetActors(actors, null);", SourceContract.ReadAppSource("SingleFileTab.ActorDetails.cs"),
            StringComparison.Ordinal);

        Assert.Contains("AssetTreeView.Expanding += AssetTreeView_Expanding;",
            SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"), StringComparison.Ordinal);
    }

    /// <summary>The tree's export check is enabled only for checkable nodes, which an actor is not.</summary>
    [Fact]
    public void TheTreeOffersAnActorNoExportCheck()
    {
        var tree = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml"),
            "<TreeView.ItemTemplate>", "</TreeView.ItemTemplate>");

        Assert.Contains("IsEnabled=\"{Binding Content.IsCheckable}\"", tree, StringComparison.Ordinal);
    }
}
