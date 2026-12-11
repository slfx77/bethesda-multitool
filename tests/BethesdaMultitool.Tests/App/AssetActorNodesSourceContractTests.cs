using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class AssetActorNodesSourceContractTests
{
    [Fact]
    public void AssetsUsesOnlyOccurrencesFromTheMountedFileTree()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        Assert.DoesNotContain("SetActorSource", explore, StringComparison.Ordinal);
        Assert.DoesNotContain("ActorsRequested", explore, StringComparison.Ordinal);

        var tree = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        Assert.Contains("_treeVisibility?.VisibleChildren(node) ?? node.Children", tree, StringComparison.Ordinal);
        var admission = SourceContract.ReadAppSource("AssetBrowserTab.Selection.cs");
        Assert.Contains("selection.ContainsCurrentNode(selection.Checks.Snapshot, node);", admission,
            StringComparison.Ordinal);
        Assert.DoesNotContain("||", SourceContract.Extract(admission, "private bool IsCurrentAssetNode(",
            "/// <summary>Initializes"), StringComparison.Ordinal);

        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        Assert.Contains("projection.TryShowScope(node, actors: null)", gallery, StringComparison.Ordinal);
        Assert.DoesNotContain("AssetNodeKind.Actor", gallery, StringComparison.Ordinal);
        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        Assert.DoesNotContain("AssetPreviewSurface.Actor", preview, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordOpensTheSameExactActorInData()
    {
        var markup = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var action = SourceContract.Extract(markup, "<Button x:Name=\"ViewNpcButton\"", "/>");
        Assert.Contains("Click=\"ViewNpc_Click\"", action, StringComparison.Ordinal);
        Assert.Contains("Records.OpenActor", action, StringComparison.Ordinal);

        var actor = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var open = SourceContract.Extract(actor, "private async void ViewNpc_Click(", "\n    }\n");
        SourceContract.AssertOrder(open, "PushUnifiedNav();", "TrySelectSubTab(AnalysisSubTab.Actors);",
            "PopulateNpcBrowserAsync);", "generation == _navAuthority.SourceGeneration",
            "SelectActorInList(npc.FormId, NpcActorKind.Npc);");
        var select = SourceContract.Extract(actor, "private NpcListItem? SelectActorInList(", "\n    }\n");
        SourceContract.AssertOrder(select, "_npcBrowser.FindVisible(formId)", "NpcActorsWorkspace.Toolbar.Query = string.Empty;",
            "actor = _npcBrowser.FindVisible(formId);", "ActorGallery?.Select(actor);");
    }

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

    }
}
