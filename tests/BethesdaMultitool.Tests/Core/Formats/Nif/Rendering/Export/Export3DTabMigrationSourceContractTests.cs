using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Source contracts locking the 3D-export overhaul: the options moved from the modal
///     <c>MapExport3DDialog</c> (+ toolbar button) into a persistent right-panel "Export" tab whose
///     controls live in <c>WorldView3DExportPanel</c>, owned + wired by the viewer. These pin the tab
///     hosting, the viewer wiring, the picker-free folder/name output path, and the framing overlay
///     gate so a refactor can't silently regress the migration.
/// </summary>
public sealed class Export3DTabMigrationSourceContractTests
{
    [Fact]
    public void HostAddsAThirdExportSectionAndHostBesideSettingsAndInspection()
    {
        var xaml = ReadTab("SingleFileTab.xaml");
        Assert.Contains("<local:WorldExportNavigator x:Name=\"WorldExportHost\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("WorldExportPresenter", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ExportToggle\"", ReadTab("WorldPanelRail.xaml"), StringComparison.Ordinal);

        // The 3-way visibility switch moved from the SelectorBar handler into the icon rail's controller
        // (WorldPanelRailSourceContractTests pins the rail itself).
        var controller = ReadTab("WorldPanelRailController.cs");
        Assert.Contains(
            "_exportHost.Visibility = section == WorldPanelSection.Export ? Visibility.Visible : Visibility.Collapsed;",
            controller, StringComparison.Ordinal);

        // The preview gate. Export counts only while it is on screen (open, not collapsed to the rail); the export
        // pane turns the 3D view's Live preview (framing included) on only for the PNG render in the 3D view
        // (WorldExportPaneSourceContractTests pins the pane).
        var switching = SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs");
        SourceContract.AssertOrder(
            SourceContract.Extract(switching, "private void WorldPanelRail_Changed(", "\n    }"),
            "var export = _worldPanelRail?.IsShowing(WorldPanelSection.Export) == true;",
            "_worldExportPane?.SetSectionShowing(export);");
        var pane = ReadTab("WorldExportPaneController.cs");
        Assert.Contains("_view3D.SetExportPreview(open == WorldExportKind.RenderPng && _show3D);", pane,
            StringComparison.Ordinal);
        Assert.Contains("WorldExportKind.RenderPng => _view3D.ExportPanel,", pane, StringComparison.Ordinal);
    }

    [Fact]
    public void ViewerConstructsAndWiresTheExportPanelAndDropsTheToolbarButton()
    {
        var ctor = SourceContract.ReadAppSource("WorldView3DControl.xaml.cs");
        SourceContract.AssertOrder(
            ctor,
            "ExportPanel = new WorldView3DExportPanel();",
            "WireExportPanel();");

        // The old toolbar Export button and its click handler are gone (the tab is the entry point).
        var viewXaml = SourceContract.ReadAppSource("WorldView3DControl.xaml");
        Assert.DoesNotContain("x:Name=\"ExportButton\"", viewXaml, StringComparison.Ordinal);

        var run = SourceContract.ReadAppSource("WorldView3DControl.ExportButton.cs");
        Assert.DoesNotContain("new MapExport3DDialog", run, StringComparison.Ordinal);
        Assert.DoesNotContain("ExportButton_Click", run, StringComparison.Ordinal);
    }

    [Fact]
    public void RunReadsThePanelAndWritesToTheFolderNameFieldsInsteadOfASavePicker()
    {
        var panel = SourceContract.ReadAppSource("WorldView3DControl.ExportPanel.cs");

        // Output path comes from the folder + name fields, not a FileSavePicker.
        Assert.Contains("Path.Combine(folder, name + \".png\")", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("FileSavePicker", panel, StringComparison.Ordinal);
        Assert.Contains("new FolderPicker", panel, StringComparison.Ordinal);

        // Options are read from the panel's own (independent) include checkboxes.
        Assert.Contains("ShowTerrain: ExportPanel.TerrainCheckBox.IsChecked == true,", panel, StringComparison.Ordinal);
        Assert.Contains("RunProjectionExportAsync(", panel, StringComparison.Ordinal);
    }

    /// <summary>
    ///     "Include cells with no heightmap" (owner report of December 19, 2026), off by default as on the 2D export: the
    ///     bounds readout and the run both take their cells from WorldMapExportCells (WorldMapExportCellsTests), so a
    ///     far cell without landscape no longer widens WastelandNV's rectangle unless the box is on.
    /// </summary>
    [Fact]
    public void BoundsAndRunTakeTheCellsOfTheNoHeightmapChoice()
    {
        var panel = SourceContract.ReadAppSource("WorldView3DControl.ExportPanel.cs");
        var xaml = SourceContract.ReadAppSource("WorldView3DExportPanel.xaml");

        Assert.Contains("<CheckBox x:Name=\"NoHeightmapCheckBox\" x:FieldModifier=\"internal\" IsChecked=\"False\"", xaml,
            StringComparison.Ordinal);
        Assert.Equal("Include cells with no heightmap",
            EnglishResources.All["WorldView3DExportPanel_NoHeightmapCheckBox.Content"]);
        Assert.Contains(
            "WorldMapExportCells.Covered(GetSelectedWorldspaceCells(data).Cells, ExportPanel.NoHeightmapCheckBox.IsChecked != true)",
            panel, StringComparison.Ordinal);
        Assert.Contains("private void ExportNoHeightmap_Changed(object sender, RoutedEventArgs e) => RefreshExportBounds();",
            panel, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            SourceContract.Extract(panel, "internal void RefreshExportBounds()", "private string ExportWorldspaceName()"),
            "var cells = ExportCells(_data);", "ComputeGridZExtent(cells)");
        SourceContract.AssertOrder(
            SourceContract.Extract(panel, "private async void ExportRun_Click", "private ProjectionExportInputs PrepareProjectionExport("),
            "var cells = ExportCells(_data);", "PrepareProjectionExport(", "cells, SelectedExportMode");
        Assert.DoesNotContain(".Where(c => c.GridX is int && c.GridY is int)", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void ExportPanelUsesTheFormatAgnosticCollisionLabel()
    {
        var xaml = SourceContract.ReadAppSource("WorldView3DExportPanel.xaml");

        Assert.Contains("live:RuntimeLocalization.Uid=\"WorldView3DExportPanel_CollisionCheckBox\"", xaml, StringComparison.Ordinal);
        Assert.Equal("Collision mesh", EnglishResources.All["WorldView3DExportPanel_CollisionCheckBox.Content"]);
        Assert.Equal("Collision mesh", EnglishResources.All["WorldView3DExportPanel_CollisionCheckBox.AutomationProperties.Name"]);
        Assert.DoesNotContain("Havok collision", xaml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TiledExportOverlapsOneSaveWithTheNextRenderAndDrainsOnEveryExit()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.ExportButton.cs");
        var tileLoop = SourceContract.Extract(
            source,
            "for (var visitRow = 0; visitRow < plan.Rows; visitRow++)",
            "if (tiledSavePipeline is { HasPending: true })");
        var coordinator = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Export",
            "SingleOutstandingOperation.cs");

        // Each iteration renders before EnqueueAsync. EnqueueAsync is the only place that drains the
        // preceding save, so iteration N+1 reaches its render before waiting for save N.
        SourceContract.AssertOrder(
            tileLoop,
            "var result = await RenderProjectionTileAsync(",
            "await tiledSavePipeline!.EnqueueAsync(");
        Assert.DoesNotContain("DrainAsync(", tileLoop, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            coordinator,
            "await DrainAsync(commit);",
            "admissionToken.ThrowIfCancellationRequested();",
            "_pending = Task.Run(operation, CancellationToken.None);");

        Assert.Contains("ExportTilePixelAnalysis.IsTransparentClear(bgra)", tileLoop, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(
            source, "ExportTilePixelAnalysis.IsTransparentClear(bgra)"));
        Assert.DoesNotContain("IsUniformTile", source, StringComparison.Ordinal);
        Assert.Contains("PngWriter.SaveRgba(BgraToRgba(bgra)", tileLoop, StringComparison.Ordinal);

        SourceContract.AssertOrder(
            source,
            "await tiledSavePipeline!.EnqueueAsync(",
            "await tiledSavePipeline.DrainAsync(CommitTiledSave);",
            "progress.Report(\"MapExportProgress_WritingManifest\"");
        Assert.Contains("await tiledSavePipeline.DrainAndRethrowAsync(", source, StringComparison.Ordinal);
        Assert.Contains("primaryException,", source, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Delete(basePath)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SerpentineTraversalChangesOnlyVisitOrderAndKeepsPhysicalTileIdentity()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.ExportButton.cs");

        SourceContract.AssertOrder(
            source,
            "var coordinate = ExportTileTraversal.GetSerpentineCoordinate(",
            "var tj = coordinate.Row;",
            "var ti = coordinate.Column;",
            "var tileIndex = visitOrdinal + 1;");
        Assert.Contains(
            "progress.Report(totalTiles > 1 ? \"MapExportProgress_RenderingTile\" : \"MapExportProgress_Rendering\",",
            source,
            StringComparison.Ordinal);
        Assert.Contains("ti, tj, plan.Cols, plan.Rows);", source, StringComparison.Ordinal);
        Assert.Contains("var col = ti;", source, StringComparison.Ordinal);
        Assert.Contains("var row = tj;", source, StringComparison.Ordinal);
        Assert.Contains("$\"{name}_r{tj}_c{ti}{ext}\"", source, StringComparison.Ordinal);
        Assert.Contains("var physicalIndex = (tj * plan.Cols) + ti;", source, StringComparison.Ordinal);
        Assert.Contains("manifestTiles.Add((result.PhysicalIndex, new", source, StringComparison.Ordinal);
        Assert.Contains(
            ".OrderBy(static entry => entry.PhysicalIndex)",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            ".Select(static entry => entry.Tile)",
            source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FramingOverlayDrawsOnlyWhileALivePreviewRuns()
    {
        // "Show framing in view" became the Export section's Live preview: the overlay draws while the PNG render's
        // preview runs (its restore point is held) over valid bounds, or while a cell terrain GLB's preview frames a cell.
        var panel = SourceContract.ReadAppSource("WorldView3DControl.ExportPanel.cs");
        Assert.Contains(
            "(_exportPreviewRestore is not null && _exportBoundsValid) || _exportCellFraming is not null;",
            panel, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowFramingToggle", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowFramingToggle", SourceContract.ReadAppSource("WorldView3DExportPanel.xaml"),
            StringComparison.Ordinal);

        // R1 C1: OnRendering reads the toggle and rebuilds the edge list (which reads the Export panel)
        // under the same draw condition before the body runs; the body draws from LiveFrameInputs.
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var liveInputs = SourceContract.Extract(
            frame,
            "private LiveFrameInputs ReadLiveFrameInputs(",
            "private void PublishLiveFrameResult(");
        SourceContract.AssertOrder(
            liveInputs,
            "var exportFramingVisible = ExportFramingVisible;",
            "if (exportFramingVisible && _exportFraming is not null)",
            "EnsureExportFramingLines();",
            "ExportFramingVisible: exportFramingVisible,",
            "ExportFramingLines: _exportFramingLines,");
        SourceContract.AssertOrder(
            frame,
            "var exportFramingOverlay = inputs.ExportFramingVisible ? _exportFraming : null;",
            "if (exportFramingOverlay is not null && inputs.ExportFramingLines is { Length: >= 2 } framing)",
            "exportFramingOverlay.Render(");
        Assert.Equal(1, SourceContract.CountOccurrences(frame, "EnsureExportFramingLines();"));
    }

    private static string ReadTab(string fileName)
    {
        return SourceContract.ReadAppSource(fileName);
    }
}