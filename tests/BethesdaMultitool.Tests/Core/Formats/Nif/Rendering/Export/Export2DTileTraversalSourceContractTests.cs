using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Pins the 2D export integration of the shared serpentine traversal. Physical coordinates remain
///     the output contract even though rendering visits alternating rows in opposite directions.
/// </summary>
public sealed class Export2DTileTraversalSourceContractTests
{
    [Fact]
    public void RunPathValidatesBoundsAndTheSharedPlanBeforeComposingTheOutputPath()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs");
        var click = SourceContract.Extract(
            source,
            "private async void ExportRun_Click",
            "private MapExportRequest BuildExportRequest()");

        // The run takes its plan from the planner the readout and the Live preview use (WorldMapExportPlannerTests).
        SourceContract.AssertOrder(
            click,
            "if (!TryGetExportGrid(out var gridBounds)) return;",
            "var req = BuildExportRequest();",
            "WorldMapExportPlanner.TryPlan(",
            "Path.Combine(folder, name + \".png\")",
            "RunExportAsync(",
            "plan,");
        Assert.DoesNotContain("req.LongEdgePx / maxGridDim", click, StringComparison.Ordinal);
        Assert.DoesNotContain("maxGx - minGx + 1", click, StringComparison.Ordinal);
        Assert.DoesNotContain("maxGy - minGy + 1", click, StringComparison.Ordinal);
        // The rectangle comes from WorldMapExportCells (WorldMapExportCellsTests), which keeps the plan's bounds check;
        // unless "Include cells with no heightmap" is on, it spans only the cells with landscape.
        var grid = SourceContract.Extract(source, "private bool TryGetExportGrid(", "private void ExportLongEdge_ValueChanged(");
        SourceContract.AssertOrder(grid, "WorldMapExportCells.TryGetGridBounds(",
            "ExportPanel.NoHeightmapCheckBox.IsChecked != true", "Map export rejected invalid grid bounds");
        Assert.Contains("WorldMapExportPlan.TryCreateGridBounds(", SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "WorldData", "WorldMapExportCells.cs"), StringComparison.Ordinal);
        Assert.Contains("Map export rejected an unrepresentable plan", click, StringComparison.Ordinal);
        // The save picker is gone with the modal: it returned a newly-created EMPTY StorageFile, which
        // truncated a same-name target before AtomicFileWriter could protect it.
        Assert.DoesNotContain("FileSavePicker", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Microsoft.Windows.Storage.Pickers", source, StringComparison.Ordinal);
        Assert.Contains("new FolderPicker", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SerpentineVisitOrderDoesNotReplacePhysicalTileIdentity()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        var loop = SourceContract.Extract(
            source,
            "for (var visitOrdinal = 0; visitOrdinal < totalTiles; visitOrdinal++)",
            "if (tiled)");

        SourceContract.AssertOrder(
            loop,
            "var coordinate = ExportTileTraversal.GetSerpentineCoordinate(",
            "var tj = coordinate.Row;",
            "var ti = coordinate.Column;",
            "var tileIndex = visitOrdinal + 1;",
            "progress.Report(tiled ? \"MapExportProgress_RenderingTile\" : \"MapExportProgress_Rendering\",");

        Assert.Contains("((long)minGx + ((long)ti * cellsPerTile))", loop, StringComparison.Ordinal);
        Assert.Contains("((long)minGy + ((long)tj * cellsPerTile))", loop, StringComparison.Ordinal);
        Assert.Contains(
            "var tileWorldBounds = plan.GetTileWorldBounds(tgx0, tgx1, tgy0, tgy1);",
            loop,
            StringComparison.Ordinal);
        Assert.Contains("overlayProvider, tileWorldBounds, tileW, tileH", loop, StringComparison.Ordinal);
        Assert.Contains(
            "tilePath, tileW, tileH, ppc, plan.CellWorldSize,",
            loop,
            StringComparison.Ordinal);
        Assert.Contains("$\"{name}_r{tj}_c{ti}{ext}\"", loop, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            loop,
            "row = tj,",
            "col = ti,",
            "gridX0 = tgx0,",
            "gridX1 = tgx1,",
            "gridY0 = tgy0,",
            "gridY1 = tgy1,");
        Assert.Contains("var physicalIndex = checked((tj * cols) + ti);", loop, StringComparison.Ordinal);
        Assert.Contains("manifestTiles.Add((physicalIndex, new", loop, StringComparison.Ordinal);
    }

    [Fact]
    public void ManifestSerializationRestoresHistoricalPhysicalRowMajorOrder()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.Export.cs");

        Assert.Contains(
            "var manifestTiles = new List<(int PhysicalIndex, object Tile)>();",
            source,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            source,
            "manifestTiles.Add((physicalIndex, new",
            "tiles = manifestTiles",
            ".OrderBy(static entry => entry.PhysicalIndex)",
            ".Select(static entry => entry.Tile)");
    }

    [Fact]
    public void OutputPublicationInvalidatesTheCompanionAtFirstWriteAndUsesAtomicFiles()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        var exporter = SourceContract.ReadAppSource("WorldMapExporter.cs");

        SourceContract.AssertOrder(
            source,
            "var tiled = req.Tiled;",
            "var fullBasePath = Path.GetFullPath(basePath);",
            "var manifestPath = Path.Combine(dir, $\"{name}_manifest.json\");",
            "var manifestInvalidated = false;",
            "WorldMapExportManifestOwnership.EnsureSelectedPathIsNotAnOwnedTile(basePath);",
            "WorldMapExportManifestOwnership.EnsureExistingCompanionIsOwned(",
            "LandscapeTexturePalette? palette = null;",
            "for (var visitOrdinal = 0; visitOrdinal < totalTiles; visitOrdinal++)",
            "if (!manifestInvalidated)",
            "ct.ThrowIfCancellationRequested();",
            "WorldMapExportManifestOwnership.EnsureExistingCompanionIsOwned(",
            "await WorldMapExporter.ExportWorldspacePngAsync(",
            "companionPathToInvalidate: manifestInvalidated ? null : manifestPath,",
            "manifestInvalidated = true;",
            "await AtomicFileWriter.WriteAsync(",
            "manifestPath,",
            "File.WriteAllTextAsync(temporaryPath, json, token)");

        Assert.DoesNotContain("File.WriteAllTextAsync(manifestPath", source, StringComparison.Ordinal);
        Assert.DoesNotContain("manifestTempPath", source, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Delete(tilePath)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Delete(manifestPath)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Delete(basePath)", source, StringComparison.Ordinal);
        Assert.Contains("var tiled = req.Tiled;", source, StringComparison.Ordinal);
        var exportCall = SourceContract.Extract(
            source,
            "await WorldMapExporter.ExportWorldspacePngAsync(",
            "finally");
        Assert.Contains("cancellationToken: ct,", exportCall, StringComparison.Ordinal);
        Assert.Contains("phaseObserver: writerPhaseObserver,", exportCall, StringComparison.Ordinal);
        // An analysis layer's export draws the live map's game-look world water over its water-free bitmap.
        Assert.Contains("worldWaterBitmap: singleWater,", exportCall, StringComparison.Ordinal);

        SourceContract.AssertOrder(
            exporter,
            "using var renderTarget = CreateRenderTarget(",
            "await AtomicFileWriter.WriteAsync(",
            "FileMode.CreateNew",
            "await renderTarget.SaveAsync(");
        Assert.DoesNotContain("new FileStream(filePath", exporter, StringComparison.Ordinal);
        Assert.Contains("using (var randomAccessStream = stream.AsRandomAccessStream())", exporter,
            StringComparison.Ordinal);
        Assert.Contains("float cellWorldSize,", exporter, StringComparison.Ordinal);
        Assert.DoesNotContain("data?.CellWorldSize", exporter, StringComparison.Ordinal);
    }

    [Fact]
    public void PerTileGpuInputsAreDisposedAcrossConstructionOverlayAndSaveFailures()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.Export.cs");

        SourceContract.AssertOrder(
            source,
            "tileBitmaps = new Dictionary<(int, int, int), CanvasBitmap>(perCell.Count);",
            "try",
            "CanvasBitmap.CreateFromBytes(",
            "catch",
            "foreach (var bitmap in tileBitmaps.Values) bitmap.Dispose();",
            "CanvasBitmap? overlayBitmap = null;",
            "try",
            "overlay = await RenderTileMeshOverlayAsync(",
            "await WorldMapExporter.ExportWorldspacePngAsync(",
            "finally",
            "overlayBitmap?.Dispose();",
            "foreach (var bmp in tileBitmaps.Values) bmp.Dispose();");
    }

    [Fact]
    public void UpperGridEdgesNeverUseOverflowingIntegerAddition()
    {
        var run = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        var exporter = SourceContract.ReadAppSource("WorldMapExporter.cs");
        var panel = SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs");

        Assert.DoesNotContain("(tgx1 + 1)", run, StringComparison.Ordinal);
        Assert.DoesNotContain("(tgy1 + 1)", run, StringComparison.Ordinal);
        Assert.DoesNotContain("maxGridX + 1", exporter, StringComparison.Ordinal);
        Assert.DoesNotContain("maxGridY + 1", exporter, StringComparison.Ordinal);
        Assert.Contains("WorldMapExportPlan.GetWorldBoundsChecked(", exporter, StringComparison.Ordinal);
        var gridHelper = SourceContract.ReadAppSource("WorldMapDrawingHelper.cs");
        Assert.DoesNotContain("maxGridX + 1", gridHelper, StringComparison.Ordinal);
        Assert.DoesNotContain("maxGridY + 1", gridHelper, StringComparison.Ordinal);
        Assert.Contains("cellOffsetX <= cellsWide", gridHelper, StringComparison.Ordinal);
        Assert.Contains("cellOffsetY <= cellsTall", gridHelper, StringComparison.Ordinal);
        // The panel's output-size arithmetic lives in Core as WorldMapExportPlanner over the checked
        // WorldMapExportPlan, where the 64-bit products are exercised by WorldMapExportPlannerTests and
        // WorldMapExportPlanTests rather than matched as source text. All that stays pinned here is that
        // the readout (and with it the Live preview's frame) and the run both route through it instead of
        // recomputing the sizes inline.
        Assert.Equal(2, SourceContract.CountOccurrences(panel, "WorldMapExportPlanner.TryPlan("));
        Assert.Contains("_exportPlan = plan;",
            SourceContract.Extract(panel, "private void UpdateExportOutputSize()", "internal void SetExportPreview("),
            StringComparison.Ordinal);
        Assert.DoesNotContain("effectivePpc", panel, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Pins the 2D-export overhaul: the options moved from the modal <c>MapExportDialog</c> (+ the
    ///     toolbar icon button) into the shared right-panel "Export" tab, whose controls live in
    ///     <c>WorldMapExportPanel</c> and are owned + wired by the viewer — the 2D half of the same
    ///     migration <see cref="Export3DTabMigrationSourceContractTests" /> pins for 3D.
    /// </summary>
    [Fact]
    public void OptionsLiveInTheSharedExportTabInsteadOfAModalDialog()
    {
        // The dialog and its toolbar entry point are gone.
        Assert.False(
            Directory.EnumerateFiles(SourceContract.AppRoot, "MapExportDialog.*", SearchOption.AllDirectories)
                .Any(),
            "MapExportDialog was replaced by WorldMapExportPanel and must not come back.");
        var viewXaml = SourceContract.ReadAppSource("WorldMapControl.xaml");
        Assert.DoesNotContain("x:Name=\"ExportButton\"", viewXaml, StringComparison.Ordinal);

        // The viewer constructs + wires the panel exactly like it does the settings panel.
        var ctor = SourceContract.ReadAppSource("WorldMapControl.xaml.cs");
        SourceContract.AssertOrder(
            ctor,
            "ExportPanel = new WorldMapExportPanel();",
            "WireSettingsPanel();",
            "WireExportPanel();");

        // The host's Export section opens the ACTIVE viewer's panel as that view's PNG type; it is no longer 3D-only.
        var switching = SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs");
        Assert.Contains("_worldExportPane?.SetView(show3D);",
            SourceContract.Extract(switching, "private void WorldViewMode_SelectionChanged(",
                "private void WorldPanelRail_Changed("),
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "WorldPanelExportItem.Visibility = show3D", switching, StringComparison.Ordinal);
        var pane = SourceContract.ReadAppSource("WorldExportPaneController.cs");
        SourceContract.AssertOrder(
            SourceContract.Extract(pane, "private UIElement PanelFor(", "private ContentPresenter SlotFor("),
            "WorldExportKind.MapImagePng => _map.ExportPanel,",
            "WorldExportKind.RenderPng => _view3D.ExportPanel,");

        // A persistent tab can't capture the worldspace's cell rectangle once, the way the modal did.
        var panel = SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs");
        Assert.Contains("internal void RefreshExportBounds()", panel, StringComparison.Ordinal);
        var switchWorldspace = SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs");
        Assert.Contains("RefreshExportBounds();", switchWorldspace, StringComparison.Ordinal);
    }
}