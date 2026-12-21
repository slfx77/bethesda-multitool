using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.WorldData;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Options collected by the 2D map's export tab. Formerly the return value of the modal
///     <c>MapExportDialog</c>; the panel is persistent, so this is now just the immutable snapshot the
///     run takes of the panel's controls.
/// </summary>
internal sealed record MapExportRequest(
    WorldMapLayer Layer,
    int LongEdgePx,
    bool IncludeMarkers,
    bool IncludeNavMesh,
    bool IncludeWater,
    bool IncludeGrid,
    bool Tiled,
    bool IncludeRenderedMeshes,
    bool IncludeMarkerLabels,
    bool ShadedRelief,
    bool LightingEnabled,
    float LightingHour,
    WeatherRecord? LightingWeather);

/// <summary>
///     "Export as PNG (map image)" in the host's Export section (Layer / Include / Output), replacing the old modal
///     <c>MapExportDialog</c> + toolbar button and mirroring <c>WorldView3DControl.ExportPanel.cs</c>.
///     The viewer owns <see cref="ExportPanel" /> and wires it here; the include toggles are an
///     INDEPENDENT copy (seeded once from the live map, then separate), as are its Lighting rows (the switch, the hour
///     and the Weather list; owner request of December 18), and the "Export…" button drives
///     the same tile pipeline (<see cref="RunExportAsync" />) writing to the folder/name fields instead
///     of a save picker. Its Live preview shows the export's layer and includes on the live map with the
///     frame and tile seams of the plan Export… would run (<see cref="WorldMapExportPlanner" />).
///     <para>
///         Resolution is expressed both as a px long-edge value and as a "px per cell" scale relative
///         to the selected layer's NATIVE source resolution — 33 px/cell for the heightmap family, 132
///         (up to 528) for the texture layer — so switching layers updates the meaningful scale.
///     </para>
/// </summary>
public sealed partial class WorldMapControl
{
    /// <summary>Layers offered for export, in display order (matches the viewer's layer dropdown).</summary>
    private static readonly (WorldMapLayer Layer, string Caption)[] s_exportLayers =
    [
        (WorldMapLayer.Heightmap, "WorldMapLayer_Heightmap"),
        (WorldMapLayer.VertexColors, "WorldMapLayer_VertexColors"),
        (WorldMapLayer.TerrainRegions, "WorldMapLayer_TerrainRegions"),
        (WorldMapLayer.TerrainTextures, "WorldMapLayer_TerrainTextures"),
        (WorldMapLayer.Slope, "WorldMapLayer_Slope")
    ];

    private bool _exportBoundsValid;

    private WorldMapExportGridBounds _exportGrid;
    private string? _exportLastFolder;
    private bool _exportRunning;

    private bool _exportSeeded;

    // Guards the long-edge NumberBox against the readout refresh that the scale presets trigger.
    private bool _suspendExportLongEdge;

    // The plan Export… would run with the panel as it stands (WorldMapExportPlanner), or null; the readout and the
    // Live preview's frame show it.
    private WorldMapExportPlan? _exportPlan;

    // While the PNG map image's Live preview runs (set by the host's export pane): the live map's own layer and
    // toggles, put back when it ends. Null otherwise.
    private WorldMapExportLayers? _exportPreviewRestore;

    // While a cell terrain GLB's Live preview runs in this view: the cell the map frames.
    private CellRecord? _exportCellPreview;

    /// <summary>
    ///     The viewer's export panel, constructed in the ctor and displayed by the host's right-panel
    ///     Export tab. Owned here so the run action reaches the live canvas + layer caches.
    /// </summary>
    internal WorldMapExportPanel ExportPanel { get; }

    private WorldMapLayer SelectedExportLayer =>
        ExportPanel.LayerComboBox.SelectedIndex >= 0
        && ExportPanel.LayerComboBox.SelectedIndex < s_exportLayers.Length
            ? s_exportLayers[ExportPanel.LayerComboBox.SelectedIndex].Layer
            : WorldMapLayer.Heightmap;

    /// <summary>Native source px/cell for a layer: 132 for the texture layer, 33 otherwise.</summary>
    private static int NativeExportPxPerCell(WorldMapLayer layer) =>
        layer == WorldMapLayer.TerrainTextures
            ? WorldMapLayerRenderer.TexturePixelsPerCell
            : WorldMapLayerRenderer.HeightmapPixelsPerCell;

    /// <summary>Ceiling on real source detail: 528 for texture, 4× native (132) for others.</summary>
    private static int MaxExportPxPerCell(WorldMapLayer layer) =>
        layer == WorldMapLayer.TerrainTextures
            ? WorldMapLayerRenderer.MaxTexturePixelsPerCell
            : WorldMapLayerRenderer.HeightmapPixelsPerCell * 4;

    /// <summary>
    ///     Subscribes the export panel's controls, mirroring <see cref="WireSettingsPanel" />. The
    ///     include checkboxes stay an export-only copy read at export time; they reach the live map only
    ///     while the Live preview runs (<see cref="RefreshExportPreview" />).
    /// </summary>
    private void WireExportPanel()
    {
        var p = ExportPanel;
        RuntimeLocalization.InheritContext(p, this);

        foreach (var entry in s_exportLayers)
        {
            RuntimeLocalization.AddChoice(p.LayerComboBox, entry.Caption);
        }

        p.LayerComboBox.SelectionChanged += ExportLayer_SelectionChanged;

        p.TiledCheckBox.Checked += ExportTiled_Changed;
        p.TiledCheckBox.Unchecked += ExportTiled_Changed;
        p.NoHeightmapCheckBox.Checked += ExportNoHeightmap_Changed;
        p.NoHeightmapCheckBox.Unchecked += ExportNoHeightmap_Changed;

        p.Scale025Button.Click += ExportScalePreset_Click;
        p.Scale05Button.Click += ExportScalePreset_Click;
        p.Scale1Button.Click += ExportScalePreset_Click;
        p.Scale2Button.Click += ExportScalePreset_Click;
        p.Scale4Button.Click += ExportScalePreset_Click;

        p.LongEdgeNumberBox.ValueChanged += ExportLongEdge_ValueChanged;
        p.BrowseFolderButton.Click += ExportBrowseFolder_Click;
        p.ExportRunButton.Click += ExportRun_Click;
        p.FolderTextBox.TextChanged += ExportPath_TextChanged;
        p.FileNameTextBox.TextChanged += ExportPath_TextChanged;
        foreach (var include in WorldMapExportPreview.IncludeBoxes(p))
        {
            include.Checked += ExportInclude_Changed;
            include.Unchecked += ExportInclude_Changed;
        }

        p.Lighting.LightingToggled += (_, _) => RefreshExportPreview();
        p.Lighting.TimeChanged += (_, _) => RefreshExportPreview();
        p.Lighting.WeatherChanged += (_, _) => RefreshExportPreview();

        _suspendExportLongEdge = true;
        p.LongEdgeNumberBox.Value = ExportLongEdge;
        _suspendExportLongEdge = false;
        // Fires SelectionChanged → UpdateExportOutputSize (which no-ops until bounds are valid).
        p.LayerComboBox.SelectedIndex = 0;
    }

    private void ExportLayer_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Relief shades the textured ground only; the box keeps its tick for when that layer is picked again.
        ExportPanel.ShadedReliefCheckBox.IsEnabled = SelectedExportLayer == WorldMapLayer.TerrainTextures;
        UpdateExportOutputSize();
        RefreshExportPreview();
    }

    private void ExportInclude_Changed(object sender, RoutedEventArgs e) => RefreshExportPreview();

    private void ExportTiled_Changed(object sender, RoutedEventArgs e) => UpdateExportOutputSize();

    private void ExportNoHeightmap_Changed(object sender, RoutedEventArgs e) => RefreshExportBounds();

    /// <summary>The export's cell rectangle: the cells with landscape, or with "Include cells with no heightmap" every gridded cell.</summary>
    private bool TryGetExportGrid(out WorldMapExportGridBounds bounds)
    {
        if (WorldMapExportCells.TryGetGridBounds(
                GetActiveCells(), ExportPanel.NoHeightmapCheckBox.IsChecked != true, out bounds, out var boundsError))
        {
            return true;
        }

        if (boundsError.Length > 0)
        {
            Logger.Instance.Warn("Map export rejected invalid grid bounds: {0}", boundsError);
        }

        return false;
    }

    private void ExportLongEdge_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_suspendExportLongEdge) return;
        UpdateExportOutputSize();
    }

    private void ExportPath_TextChanged(object sender, TextChangedEventArgs e) => UpdateExportRunEnabled();

    private void ExportScalePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        if (!double.TryParse(tag, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var scale)) return;
        if (!_exportBoundsValid) return;

        var layer = SelectedExportLayer;
        var maxCells = _exportGrid.MaxGridDimension;
        var pxPerCell = Math.Clamp(
            (int)Math.Round(NativeExportPxPerCell(layer) * scale), 1, MaxExportPxPerCell(layer));
        var longEdge = Math.Clamp(
            (long)pxPerCell * maxCells,
            32L,
            (long)ExportPanel.LongEdgeNumberBox.Maximum);

        _suspendExportLongEdge = true;
        ExportPanel.LongEdgeNumberBox.Value = longEdge;
        _suspendExportLongEdge = false;
        UpdateExportOutputSize();
    }

    private async void ExportBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        picker.FileTypeFilter.Add("*"); // WinRT requires at least one filter entry.
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null)
        {
            ExportPanel.FolderTextBox.Text = folder.Path;
            UpdateExportRunEnabled();
        }
    }

    /// <summary>
    ///     Recomputes the export's cell rectangle from the active worldspace and refreshes the
    ///     output-size readout, the Export-enabled state, and the folder/name defaults. Must be called
    ///     on data load and on every worldspace / browser-mode change — a persistent tab can't capture
    ///     bounds once the way the old dialog did.
    /// </summary>
    internal void RefreshExportBounds()
    {
        if (ExportPanel is null) return;

        _exportBoundsValid = false;
        if (TryGetExportGrid(out var bounds))
        {
            _exportGrid = bounds;
            _exportBoundsValid = true;
        }

        // The rendered-meshes overlay needs the 3D top-down provider; it comes up after the 3D viewer
        // initializes, so re-evaluate on every refresh rather than once at construction.
        var canRenderMeshes = _topDownProvider?.CanRenderTopDown == true;
        ExportPanel.RenderedMeshesCheckBox.IsEnabled = canRenderMeshes;
        if (!canRenderMeshes) ExportPanel.RenderedMeshesCheckBox.IsChecked = false;

        if (_exportBoundsValid && !_exportSeeded)
        {
            _exportSeeded = true;
            ExportPanel.LayerComboBox.SelectedIndex =
                Math.Max(0, Array.FindIndex(s_exportLayers, entry => entry.Layer == _currentLayer));
            ExportPanel.MarkersCheckBox.IsChecked =
                !_hiddenCategories.Contains(PlacedObjectCategory.MapMarker);
            ExportPanel.MarkerLabelsCheckBox.IsChecked = _showMarkerLabels;
            ExportPanel.NavMeshCheckBox.IsChecked = _showNavMesh;
            ExportPanel.WaterCheckBox.IsChecked = _showWater;
            ExportPanel.GridCheckBox.IsChecked = _showCellGrid;
            ExportPanel.ShadedReliefCheckBox.IsChecked = _shadedRelief;
            ExportPanel.Lighting.LightingEnabled = _gameLightingEnabled;
            ExportPanel.Lighting.GameHour = _gameHour;
            ExportPanel.Lighting.SelectWeather(_gameWeather);
        }

        if (_exportBoundsValid)
        {
            if (string.IsNullOrWhiteSpace(ExportPanel.FolderTextBox.Text))
            {
                ExportPanel.FolderTextBox.Text =
                    _exportLastFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            }

            if (string.IsNullOrWhiteSpace(ExportPanel.FileNameTextBox.Text))
            {
                ExportPanel.FileNameTextBox.Text = $"{ExportWorldspaceName()}_map";
            }
        }

        UpdateExportOutputSize();
        UpdateExportRunEnabled();
    }

    private string ExportWorldspaceName() =>
        _state.SelectedWorldspace?.EditorId ?? _state.SelectedWorldspace?.FullName ?? "worldspace";

    private void UpdateExportRunEnabled()
    {
        if (ExportPanel.ExportRunButton is null) return;
        ExportPanel.ExportRunButton.IsEnabled =
            _exportBoundsValid
            && !_exportRunning
            && !string.IsNullOrWhiteSpace(ExportPanel.FolderTextBox.Text)
            && !string.IsNullOrWhiteSpace(ExportPanel.FileNameTextBox.Text);
    }

    private void UpdateExportOutputSize()
    {
        // SelectionChanged fires while the panel's document is still being parsed; bail until ready.
        if (ExportPanel?.OutputSizeText is null || ExportPanel.LongEdgeNumberBox is null) return;

        _exportPlan = null;
        if (_exportPreviewRestore is not null)
        {
            MapCanvas?.Invalidate();
        }

        if (!_exportBoundsValid)
        {
            RuntimeLocalization.SetRaw(ExportPanel.WorldSizeText, TextBlock.TextProperty, string.Empty);
            RuntimeLocalization.SetText(ExportPanel.OutputSizeText, "WorldMapExportPanel_SelectWorldspace");
            return;
        }

        var cellsWide = _exportGrid.CellsWide;
        var cellsTall = _exportGrid.CellsTall;
        RuntimeLocalization.SetText(ExportPanel.WorldSizeText, "WorldMapExportPanel_WorldSize", cellsWide, cellsTall);

        var longEdge = (int)Math.Round(ExportPanel.LongEdgeNumberBox.Value);
        if (longEdge < 32 || double.IsNaN(ExportPanel.LongEdgeNumberBox.Value))
        {
            RuntimeLocalization.SetRaw(ExportPanel.OutputSizeText, TextBlock.TextProperty, string.Empty);
            return;
        }

        var layer = SelectedExportLayer;
        var native = NativeExportPxPerCell(layer);
        var tiled = ExportPanel.TiledCheckBox.IsChecked == true;

        // The run's own plan (Core, unit-tested, long-typed products): the readout and the preview's frame and seams
        // show exactly what Export… writes, the layer's source-detail cap included.
        if (!WorldMapExportPlanner.TryPlan(
                _exportGrid, longEdge, MaxExportPxPerCell(layer), tiled, WorldMapExporter.ExportMaxTileDimension,
                _cellSize, out var plan, out var tiling, out _) || plan is null)
        {
            RuntimeLocalization.SetRaw(ExportPanel.OutputSizeText, TextBlock.TextProperty, string.Empty);
            return;
        }

        _exportPlan = plan;
        var scaleX = (double)plan.PixelsPerCell / native;
        var output = ExportPanel.OutputSizeText;
        if (tiling.SingleImageCapped)
        {
            RuntimeLocalization.SetText(output, "WorldMapExportPanel_OutputSizeCapped", plan.ImageWidth,
                plan.ImageHeight, plan.PixelsPerCell, scaleX, native, WorldMapExporter.ExportMaxTileDimension);
        }
        else if (plan.TotalTiles > 1)
        {
            RuntimeLocalization.SetText(output, "WorldMapExportPanel_OutputSizeTiled", plan.ImageWidth,
                plan.ImageHeight, plan.PixelsPerCell, scaleX, native, plan.Columns, plan.Rows);
        }
        else
        {
            RuntimeLocalization.SetText(output, "WorldMapExportPanel_OutputSize", plan.ImageWidth,
                plan.ImageHeight, plan.PixelsPerCell, scaleX, native);
        }
    }

    /// <summary>
    ///     Host hook (<c>WorldExportPaneController</c>): the PNG map image's Live preview turned on or off. On, the live
    ///     map shows what Export… writes: the export's layer and includes (<see cref="WorldMapExportPreview" />) with the
    ///     plan's frame and tile seams drawn over it, following the panel. Off puts the map's own layer and toggles back.
    /// </summary>
    internal void SetExportPreview(bool on)
    {
        if (on == _exportPreviewRestore is not null)
        {
            return;
        }

        if (on)
        {
            _exportPreviewRestore = WorldMapExportPreview.ReadLive(SettingsPanel, _currentLayer);
            RefreshExportPreview();
        }
        else
        {
            var restore = _exportPreviewRestore!.Value;
            _exportPreviewRestore = null;
            ApplyLiveLayers(restore);
        }

        MapCanvas?.Invalidate();
    }

    /// <summary>Host hook: a cell terrain GLB's Live preview frames <paramref name="cell" />, or ends (null).</summary>
    internal void SetExportCellPreview(CellRecord? cell)
    {
        if (ReferenceEquals(cell, _exportCellPreview))
        {
            return;
        }

        _exportCellPreview = cell;
        MapCanvas?.Invalidate();
    }

    /// <summary>While the preview runs: the panel's layer and includes on the live map.</summary>
    private void RefreshExportPreview()
    {
        if (_exportPreviewRestore is null)
        {
            return;
        }

        ApplyLiveLayers(WorldMapExportPreview.ReadExport(ExportPanel, SelectedExportLayer));
        MapCanvas?.Invalidate();
    }

    /// <summary>Sets the live map's toolbar layer and its toggles through their own controls (their handlers do the rest).</summary>
    private void ApplyLiveLayers(WorldMapExportLayers layers)
    {
        LayerComboBox.SelectedIndex = (int)layers.Layer;
        WorldMapExportPreview.ApplyLiveToggles(SettingsPanel, layers);
    }

    /// <summary>
    ///     Runs the export: validates the active worldspace's grid, plans the tiles, and drives the same
    ///     tile pipeline (<see cref="RunExportAsync" />) to <c>{folder}\{name}.png</c> (tiled runs add
    ///     <c>_r{row}_c{col}</c> + a manifest). This is the relocated body of the former
    ///     <c>ExportButton_Click</c>, sourced from the panel + folder/name fields instead of a modal
    ///     dialog + save picker.
    /// </summary>
    private async void ExportRun_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null || _exportRunning) return;

        var activeCells = GetActiveCells();
        if (!TryGetExportGrid(out var gridBounds)) return;

        var req = BuildExportRequest();

        // The readout's and the Live preview's planner (Core, unit-tested): px/cell from the long edge, never above the
        // layer's real source detail (132/528 for texture, 132 for the 33-native heightmap-family layers); tiled runs
        // split within the GPU max-texture bound, a single image is scaled down until the whole worldspace fits one.
        if (!WorldMapExportPlanner.TryPlan(
                gridBounds,
                req.LongEdgePx,
                MaxExportPxPerCell(req.Layer),
                req.Tiled,
                WorldMapExporter.ExportMaxTileDimension,
                _cellSize,
                out var plan,
                out _,
                out var planError) || plan is null)
        {
            Logger.Instance.Warn("Map export rejected an unrepresentable plan: {0}", planError);
            return;
        }

        // Output path comes from the panel's folder + name fields. The legacy save picker is gone: it
        // returned a newly-created EMPTY StorageFile, truncating a same-name target before the atomic
        // writer could protect it. Composing the path ourselves leaves existing PNG bytes intact until
        // AtomicFileWriter commits.
        var folder = ExportPanel.FolderTextBox.Text?.Trim();
        var name = ExportPanel.FileNameTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(name)) return;
        if (!Directory.Exists(folder))
        {
            ShowLayerBuildStatus($"Export folder does not exist: {folder}", busy: false);
            return;
        }

        _exportLastFolder = folder;
        var basePath = Path.Combine(folder, name + ".png");

        EnsureMarkerIconSet(MapCanvas);

        // Apply markers preference: hidden if the user unchecked Map markers in the panel.
        var exportHiddenCategories = new HashSet<PlacedObjectCategory>(_hiddenCategories);
        if (!req.IncludeMarkers)
        {
            exportHiddenCategories.Add(PlacedObjectCategory.MapMarker);
        }
        else
        {
            exportHiddenCategories.Remove(PlacedObjectCategory.MapMarker);
        }

        var progressDialog = new ExportProgressController(XamlRoot);
        _ = progressDialog.ShowAsync();
        _exportRunning = true;
        UpdateExportRunEnabled();
        try
        {
            await RunExportAsync(
                req,
                activeCells,
                basePath,
                plan,
                exportHiddenCategories,
                progressDialog,
                progressDialog.Cts.Token);
        }
        catch (OperationCanceledException)
        {
            // User canceled — leave whatever tiles were already written.
        }
        catch (Exception ex)
        {
            Logger.Instance.Warn("Map export failed: {0}", ex.ToString());
        }
        finally
        {
            progressDialog.Complete();
            _exportRunning = false;
            UpdateExportRunEnabled();
        }
    }

    /// <summary>Snapshot of the panel's current options, taken once at the start of a run.</summary>
    private MapExportRequest BuildExportRequest() =>
        new(
            Layer: SelectedExportLayer,
            LongEdgePx: (int)Math.Round(ExportPanel.LongEdgeNumberBox.Value),
            IncludeMarkers: ExportPanel.MarkersCheckBox.IsChecked == true,
            IncludeNavMesh: ExportPanel.NavMeshCheckBox.IsChecked == true,
            IncludeWater: ExportPanel.WaterCheckBox.IsChecked == true,
            IncludeGrid: ExportPanel.GridCheckBox.IsChecked == true,
            Tiled: ExportPanel.TiledCheckBox.IsChecked == true,
            IncludeRenderedMeshes: ExportPanel.RenderedMeshesCheckBox.IsChecked == true,
            IncludeMarkerLabels: ExportPanel.MarkerLabelsCheckBox.IsChecked == true,
            ShadedRelief: ExportPanel.ShadedReliefCheckBox.IsChecked == true,
            LightingEnabled: ExportPanel.Lighting.LightingEnabled,
            LightingHour: (float)ExportPanel.Lighting.GameHour,
            LightingWeather: ExportPanel.Lighting.CurrentWeatherSelection.Weather);
}
