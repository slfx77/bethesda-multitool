using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Checks the WinUI-only retained-control topology that the portable test target cannot instantiate.</summary>
/// <remarks>Source ownership behavior is covered by BethesdaBrowseSourceTests; policy and status use executable Core tests.</remarks>
public sealed class ExploreShellMarkupSourceContractTests
{
    /// <summary>Explore owns the only source toolbar and mounts one rich document plus the retained Assets control.</summary>
    [Fact]
    public void Workspace_OwnsTheOnlySourceBarAndBothRetainedPanes()
    {
        var explore = XDocument.Parse(SourceContract.ReadAppSource("ExploreTab.xaml"));
        var assets = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        // The Explore page's one source line is Shared's SourceBar, made in code above the status bar (the design's
        // source line); the markup holds only the header it is inserted into. Near miss: the retired SourceToolbar
        // left in the markup beside it, two source lines.
        Assert.DoesNotContain(explore.Descendants(), element => element.Name.LocalName == "SourceToolbar");
        Assert.Single(explore.Descendants(), element => (string?)element.Attribute(xaml + "Name") == "WorkspaceSourceHeader");
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.ReadAppSource("ExploreTab.xaml.cs"), "new SourceBar("));
        Assert.Single(explore.Descendants().Where(element => element.Name.LocalName == "SingleFileTab"));
        Assert.Single(explore.Descendants().Where(element => element.Name.LocalName == "AssetBrowserTab"));
        Assert.DoesNotContain(assets.Descendants(), element => element.Name.LocalName is "SourceToolbar" or "TabView");
        Assert.DoesNotContain(assets.Descendants(), element => (string?)element.Attribute(xaml + "Name") is
            "SourcePathTextBox" or "RecordTreeView" or "RecordDetailGrid");
        Assert.DoesNotContain(assets.Descendants(), element => element.Name.LocalName == "KeyboardAccelerator" &&
            (string?)element.Attribute("Key") == "O");
    }

    [Fact]
    public void FilesTree_UserExpansionReevaluatesPlacementBeforeOpeningTheOverlay()
    {
        var source = SourceContract.ReadAppSource("AssetBrowserTab.Layout.cs");
        var toggle = SourceContract.Extract(source, "private void ToggleFileTree()", "\n    }\n");
        Assert.Contains("TreePanel.SetCollapsed(!TreePanel.IsCollapsed)", toggle, StringComparison.Ordinal);

        var changed = SourceContract.Extract(source, "private void TreePanel_CollapsedChanged(", "\n    }\n");
        SourceContract.AssertOrder(changed, "_updatingTreePlacement", "_paneLayout.WithTreeCollapsed(",
            "if (_applyingPaneLayout) return;", "_openTreeAfterPlacement = !TreePanel.IsCollapsed;",
            "DispatcherQueue.TryEnqueue(UpdateTreeAfterUserToggle)");

        var deferred = SourceContract.Extract(source, "private void UpdateTreeAfterUserToggle()", "\n    }\n");
        SourceContract.AssertOrder(deferred, "UpdateTreePlacement();", "ApplyDefaultPreviewWidth();",
            "openTree && _treeIsOverlay && !_paneLayout.TreeCollapsed", "ShowCompactFileTree();");
    }

    /// <summary>A shell change between Data and Maps during the scan must win over the opening tab.</summary>
    [Fact]
    public void LoadingRecordsDispatchesTheCurrentExploreTabAfterSelectionEventsResume()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var load = SourceContract.Extract(host, "private async Task AnalyzeCurrentSourceCoreAsync(",
            "private async void OpenMinidumpButton_Click(");
        SourceContract.AssertOrder(load,
            "SetPipelinePhase(AnalysisPipelinePhase.Scanning);",
            "openedSource = artifacts.Result;",
            "ConfigureSubTabsForFileType(fileType);",
            "if (_exploreHost) selectedTabForAutoPopulate = SubTabView.SelectedItem;",
            "ReferenceEquals(selectedTabForAutoPopulate, NpcBrowserTab)",
            "await RunSemanticParsePipelineAsync(",
            "await ApplyPendingLoadOrderAsync(filePath, cancellationToken);");
        var standalone = SourceContract.Extract(load, "if (!_exploreHost)", "// Run coverage analysis");
        Assert.Contains("await PopulateLoadTabAsync(selectedTabForAutoPopulate);", standalone, StringComparison.Ordinal);
        var settlement = SourceContract.Extract(load, "catch (OperationCanceledException)",
            "async Task PopulateLoadTabAsync(");
        SourceContract.AssertOrder(settlement,
            "finally",
            "SetPipelinePhase(AnalysisPipelinePhase.Idle);",
            "if (_exploreHost)",
            "cancellationToken.ThrowIfCancellationRequested();",
            "_retirement?.IsStopping == true || !ReferenceEquals(openedSource, _session.AnalysisResult)",
            "await PopulateLoadTabAsync(SubTabView.SelectedItem);");

        var selection = SourceContract.ReadAppSource("SingleFileTab.Analysis.cs");
        SourceContract.AssertOrder(selection,
            "ReferenceEquals(selected, WorldMapTab) && _session.HasEsmRecords && !_session.WorldMapPopulated",
            """_tasks.Post("populate-worldmap", PopulateWorldMapAsync);""");
    }

    /// <summary>The ownership cleanup retains the classic map, gallery, media, native preview and export controls.</summary>
    [Fact]
    public void Assets_RetainsMapPreviewExportAndPersistentCacheControls()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var names = document.Descendants().Select(element => (string?)element.Attribute(xaml + "Name")).ToHashSet();
        foreach (var name in new[] { "WorkspaceMapPane", "Level2dMap", "AssetColumns", "AssetTreeView",
                     "AssetGalleryView", "ImagePreview", "NativeAudioPreview", "NativeVideoPreview",
                     "NativeDocumentView", "MeshSceneViewer", "ClearThumbnailCacheButton", "OpenSelectedArchiveButton",
                     "ExtractionSettings", "ArchiveSettings", "RecursiveArchives", "AssetExportOverwrite", "ExtractionProgressTable", "ClipTimeline",
                     "ExtractionDestinationText", "ExtractIntoOneFolder" })
        {
            Assert.Contains(name, names);
        }
        Assert.Contains(document.Descendants(), element => (string?)element.Attribute("Click") == "ExtractSelected_Click");
        Assert.Contains(document.Descendants(), element => (string?)element.Attribute("Click") == "StartExtraction_Click");
    }
}
