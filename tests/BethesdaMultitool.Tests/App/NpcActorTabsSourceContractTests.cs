using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class NpcActorTabsSourceContractTests
{
    [Fact]
    public void SharedActorHostRetainsTheTitlePreviewAndInspector()
    {
        var layout = System.Xml.Linq.XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        System.Xml.Linq.XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        System.Xml.Linq.XElement Named(string name) => layout.Descendants().Single(node => (string?)node.Attribute(xaml + "Name") == name);
        Assert.Equal("ActorBrowserView", Named("NpcActorsWorkspace").Name.LocalName);
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        SourceContract.AssertOrder(host,
            "NpcActorPresentationParts.Children.Clear();",
            "NpcActorsWorkspace.Header = NpcActorKindTabView;",
            "NpcActorsWorkspace.Toolbar.Filters = NpcActorFilters;",
            "NpcActorsWorkspace.BrowserFooter = NpcBrowserFooter;",
            "NpcActorsWorkspace.Workspace.PreviewContent = NpcActorPreview;",
            "NpcActorsWorkspace.Workspace.InspectorContent = NpcSidePanelContent;");
        Assert.Equal("BethesdaSceneViewerControl", Named("NpcSceneViewer").Name.LocalName);
        Assert.Equal("Collapsed", (string?)Named("NpcDetailHeading").Attribute("Visibility"));
        Assert.Contains("NpcDetailHeading.Visibility = state == NpcSelectionState.Empty ? Visibility.Collapsed : Visibility.Visible",
            SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ActorsBrowserExposesSeparateNpcAndCreatureTabs()
    {
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");

        Assert.Contains("x:Name=\"NpcActorKindTabView\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NpcNpcListTab\"", xaml, StringComparison.Ordinal);
        Assert.Contains("live:RuntimeLocalization.Uid=\"SingleFileTab_NpcNpcListTab\"", xaml, StringComparison.Ordinal);
        Assert.Equal("NPCs", EnglishResources.All["SingleFileTab_NpcNpcListTab.Header"]);
        Assert.Contains("x:Name=\"NpcCreatureListTab\"", xaml, StringComparison.Ordinal);
        Assert.Contains("live:RuntimeLocalization.Uid=\"SingleFileTab_NpcCreatureListTab\"", xaml, StringComparison.Ordinal);
        Assert.Equal("Creatures", EnglishResources.All["SingleFileTab_NpcCreatureListTab.Header"]);
        Assert.Contains("SelectionChanged=\"NpcActorKindTabView_SelectionChanged\"", xaml,
            StringComparison.Ordinal);
        Assert.Contains("_npcBrowser.SetActorKind(", host, StringComparison.Ordinal);
        var row = SourceContract.ReadAppSource("ActorGalleryItem.cs");
        Assert.Contains("DisplayName = actor.DisplayName;", row, StringComparison.Ordinal);
        Assert.Contains("public override bool CanCheck => _checksChanged is not null && Actor.CanBatchSelect;",
            row, StringComparison.Ordinal);
        Assert.Contains("Actor.IsSelected = value;", row, StringComparison.Ordinal);
        Assert.Contains("NotifyCheckStateChanged();", row, StringComparison.Ordinal);
    }

    [Fact]
    public void ExactStartupSelectionSwitchesToTheResolvedActorFamilyBeforeLookup()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var selection = SourceContract.Extract(
            host,
            "private void SelectAutoOpenActor(",
            "#endregion");

        SourceContract.AssertOrder(
            selection,
            "var resolvedActor = resolution.Actor!;",
            "SelectActorInList(resolvedActor.FormId",
            "resolvedActor.IsCreature ? NpcActorKind.Creature : NpcActorKind.Npc");
        var list = SourceContract.Extract(host, "private NpcListItem? SelectActorInList(", "\n    }\n");
        SourceContract.AssertOrder(list, "ApplyNpcActorKind(kind);", "_npcBrowser.FindVisible(formId)");
    }

    [Fact]
    public void BrowserResolvesCreatureTypeNamesUsingTheDetectedGame()
    {
        var service = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Npc",
            "NpcBrowserService.cs");

        Assert.Contains("creature.GetCreatureTypeName(_game)", service, StringComparison.Ordinal);

        var cliRenderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "Npc", "NpcCreatureRenderer.cs");
        var cliExporter = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "Npc", "NpcExportPipeline.cs");
        Assert.Contains("creature.GetCreatureTypeName(game)", cliRenderer, StringComparison.Ordinal);
        Assert.Contains("creature.GetCreatureTypeName(resolver.Game)", cliExporter, StringComparison.Ordinal);
    }

    [Fact]
    public void TabSwitchPublishesMatchingRowsBeforeCanceledSceneDrain()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var handler = SourceContract.Extract(
            host,
            "private async void NpcActorKindTabView_SelectionChanged(",
            "private void ApplyNpcActorKind(");

        SourceContract.AssertOrder(
            handler,
            "ApplyNpcSelectionState(NpcSelectionState.Empty);",
            "ApplyNpcActorKind(requestedKind);",
            "await CancelNpcViewerLoadAndDrainAsync();");
    }

    [Fact]
    public void CreatureTabCannotInvokeNpcOnlyBatchOperations()
    {
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");

        Assert.Contains("x:Name=\"NpcBatchHelpText\"", xaml, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(xaml, "Click=\"NpcBatch"));
        Assert.Contains("_npcBrowser.ActorKind != NpcActorKind.Npc", host, StringComparison.Ordinal);
        Assert.Contains("_npcBrowser.ActorKind == NpcActorKind.Npc", host, StringComparison.Ordinal);
        Assert.Contains("Batch operations are currently available for NPCs only", host, StringComparison.Ordinal);
    }

    [Fact]
    public void SupersededActorSelectionStopsBeforeStartingAnotherComposition()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var load = SourceContract.Extract(
            host,
            "private async Task LoadNpcIntoViewerAsync(",
            "private async void NpcRenderOption_Changed(");

        SourceContract.AssertOrder(
            load,
            "await CancelNpcViewerLoadAndDrainAsync();",
            "!IsCurrentNpcSelection(npc) || IsActorInventoryPreviewBlocked ||",
            "!Equals(compositionOptions, BuildNpcRenderOptions())",
            "!_npcHavokSelection.IsCurrent(request, service, npc.FormId, npc.IsCreature)",
            "var options = BuildNpcPreviewOptions();",
            "BuildViewerSceneAsync(");
    }

    [Fact]
    public void AsyncFileActionsRetainTheirActorAndRestoreCurrentUiPolicy()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var render = SourceContract.Extract(
            host,
            "private async void NpcRenderPng_Click(",
            "#endregion");

        SourceContract.AssertOrder(
            render,
            "SelectedNpc is not NpcListItem npc",
            "!TryBeginNpcFileOperation()",
            "npc.FormId",
            "EndNpcFileOperation();");
        Assert.DoesNotContain("_npcBrowser.SelectedFormId.Value", render, StringComparison.Ordinal);

        var interaction = SourceContract.Extract(
            host,
            "private void RefreshNpcInteractionState()",
            "private bool IsActorInCurrentFamily(");
        Assert.Contains("!_npcFileOperationInProgress", interaction, StringComparison.Ordinal);
        Assert.Contains("_npcSelectionState.CanCaptureNative", interaction, StringComparison.Ordinal);
        Assert.Contains("_npcSelectionState.CanRenderPng", interaction, StringComparison.Ordinal);
    }
}
