using System.Linq;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     "Export as PNG (render)" in the host's Export section (Projection / Include / Output), replacing the old modal
///     <c>MapExport3DDialog</c>. The viewer owns <see cref="ExportPanel" /> and wires it here; the
///     include toggles are an INDEPENDENT copy (seeded once from the live view, then separate), the
///     "Export…" button drives the same offscreen pipeline (<see cref="RunProjectionExportAsync" />)
///     writing to the folder/name fields (no save picker), and the projection/scale choices feed both
///     the live output-size readout and the Live preview: the framing overlay (<c>WorldView3DControl.Frame.cs</c>),
///     the export's projection on the live camera and its includes on the live view.
/// </summary>
public sealed partial class WorldView3DControl
{
    // Projection mode + per-mode direction labels (relocated from MapExport3DDialog).
    private static readonly (ProjectionMode Mode, string Caption)[] s_exportModes =
    [
        (ProjectionMode.Orthographic, "WorldView3DExportPanel_Orthographic"),
        (ProjectionMode.Isometric, "WorldView3DExportPanel_Isometric"),
        (ProjectionMode.Trimetric, "WorldView3DExportPanel_Trimetric")
    ];

    private static readonly string[] s_exportOrthoDirections =
    [
        "WorldView3DExportPanel_NorthAtTop", "WorldView3DExportPanel_EastAtTop",
        "WorldView3DExportPanel_SouthAtTop", "WorldView3DExportPanel_WestAtTop"
    ];

    private static readonly string[] s_exportIsoDirections =
    [
        "WorldView3DExportPanel_FromNorthEast", "WorldView3DExportPanel_FromSouthEast",
        "WorldView3DExportPanel_FromSouthWest", "WorldView3DExportPanel_FromNorthWest"
    ];

    // Amber — distinct from the collision cage (green) and the navmesh overlay.
    private static readonly Vector4 ExportFramingColor = new(1.0f, 0.75f, 0.1f, 0.9f);
    private bool _exportBoundsValid;
    private bool _exportFramingDirty = true;
    private Vector3[]? _exportFramingLines;
    private string? _exportLastFolder;
    private float _exportMinX, _exportMaxX, _exportMinY, _exportMaxY, _exportMinZ, _exportMaxZ;

    private float _exportScale = 1f;

    private bool _exportSeeded;

    // While the PNG render's Live preview runs (set by the host's export pane): the live view's own includes and
    // camera, put back when it ends. Null otherwise; Frame.cs draws the framing overlay only while it is set.
    private (Export3DIncludes Includes, ProjectionView Projection)? _exportPreviewRestore;

    // The camera as the running preview last framed it. Ending the preview puts the user's camera back only while the
    // camera is still there, so a pan, zoom or navigation (View in World, a link) made during the preview is kept.
    private ProjectionView? _exportPreviewPose;

    // While a cell terrain GLB's Live preview runs in this view: the cell's box, which the overlay frames instead.
    private (Vector3 Min, Vector3 Max)? _exportCellFraming;

    /// <summary>
    ///     The viewer's export panel, constructed in the ctor and displayed by the host's right-panel
    ///     Export tab. Owned here so the run action reaches the live renderer.
    /// </summary>
    internal WorldView3DExportPanel ExportPanel { get; }

    private ProjectionMode SelectedExportMode =>
        ExportPanel.ProjectionComboBox.SelectedIndex >= 0
        && ExportPanel.ProjectionComboBox.SelectedIndex < s_exportModes.Length
            ? s_exportModes[ExportPanel.ProjectionComboBox.SelectedIndex].Mode
            : ProjectionMode.Orthographic;

    private int SelectedExportDirectionQuadrant => Math.Max(0, ExportPanel.DirectionComboBox.SelectedIndex);

    /// <summary>Whether the framing overlay draws this frame: a PNG render's or a cell terrain GLB's Live preview runs.</summary>
    private bool ExportFramingVisible =>
        (_exportPreviewRestore is not null && _exportBoundsValid) || _exportCellFraming is not null;

    /// <summary>
    ///     Subscribes the export panel's controls, mirroring <c>WireSettingsPanel</c>. The 13
    ///     include checkboxes stay an independent export-only copy read at export time; they reach the live
    ///     view only while the Live preview runs (<see cref="RefreshExportPreview" />).
    /// </summary>
    private void WireExportPanel()
    {
        var p = ExportPanel;
        RuntimeLocalization.InheritContext(p, this);

        foreach (var entry in s_exportModes)
        {
            RuntimeLocalization.AddChoice(p.ProjectionComboBox, entry.Caption);
        }
        p.ProjectionComboBox.SelectionChanged += ExportProjection_SelectionChanged;
        p.DirectionComboBox.SelectionChanged += ExportDirection_SelectionChanged;

        p.TiledCheckBox.Checked += ExportTiled_Changed;
        p.TiledCheckBox.Unchecked += ExportTiled_Changed;
        p.NoHeightmapCheckBox.Checked += ExportNoHeightmap_Changed;
        p.NoHeightmapCheckBox.Unchecked += ExportNoHeightmap_Changed;

        p.Scale025Button.Click += ExportScalePreset_Click;
        p.Scale05Button.Click += ExportScalePreset_Click;
        p.Scale1Button.Click += ExportScalePreset_Click;
        p.Scale2Button.Click += ExportScalePreset_Click;
        p.Scale4Button.Click += ExportScalePreset_Click;

        p.BrowseFolderButton.Click += ExportBrowseFolder_Click;
        p.ExportRunButton.Click += ExportRun_Click;
        p.FolderTextBox.TextChanged += ExportPath_TextChanged;
        p.FileNameTextBox.TextChanged += ExportPath_TextChanged;
        foreach (var include in WorldView3DExportPreview.IncludeBoxes(p))
        {
            include.Checked += ExportInclude_Changed;
            include.Unchecked += ExportInclude_Changed;
        }

        // Fires SelectionChanged → PopulateExportDirections + UpdateExportOutputSize (bounds guard).
        p.ProjectionComboBox.SelectedIndex = 0;
    }

    private void ExportProjection_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        PopulateExportDirections();
        UpdateExportOutputSize();
        _exportFramingDirty = true;
        RefreshExportPreview();
    }

    private void ExportDirection_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateExportOutputSize();
        _exportFramingDirty = true;
        RefreshExportPreview();
    }

    private void ExportTiled_Changed(object sender, RoutedEventArgs e) => UpdateExportOutputSize();

    private void ExportNoHeightmap_Changed(object sender, RoutedEventArgs e) => RefreshExportBounds();

    /// <summary>
    ///     The active exterior worldspace's cells the export covers, as the 2D export takes them (WorldMapExportCells):
    ///     the rectangle of the cells with landscape, or with "Include cells with no heightmap" every gridded cell. Near
    ///     miss (owner report of December 19): every gridded cell, where one water cell far north of the Mojave made
    ///     WastelandNV's picture at 1x much smaller than its land.
    /// </summary>
    private List<CellRecord> ExportCells(WorldViewData data) =>
        WorldMapExportCells.Covered(GetSelectedWorldspaceCells(data).Cells, ExportPanel.NoHeightmapCheckBox.IsChecked != true);

    private void ExportInclude_Changed(object sender, RoutedEventArgs e) => RefreshExportPreview();

    private void ExportScalePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag }
            && double.TryParse(tag, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var scale))
        {
            _exportScale = (float)scale;
            UpdateExportOutputSize();
            RefreshExportPreview();
        }
    }

    private void ExportPath_TextChanged(object sender, TextChangedEventArgs e) => UpdateExportRunEnabled();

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

    private void PopulateExportDirections()
    {
        // SelectionChanged can fire before DirectionComboBox is realized during XAML load.
        if (ExportPanel.DirectionComboBox is null) return;
        var captions = SelectedExportMode == ProjectionMode.Orthographic
            ? s_exportOrthoDirections
            : s_exportIsoDirections;
        ExportPanel.DirectionComboBox.Items.Clear();
        foreach (var caption in captions)
        {
            RuntimeLocalization.AddChoice(ExportPanel.DirectionComboBox, caption);
        }
        ExportPanel.DirectionComboBox.SelectedIndex = 0;
    }

    private void UpdateExportOutputSize()
    {
        if (ExportPanel.OutputSizeText is null || ExportPanel.DirectionComboBox is null) return;
        if (!_exportBoundsValid)
        {
            RuntimeLocalization.SetText(ExportPanel.OutputSizeText, "WorldView3DExportPanel_OpenExterior");
            return;
        }

        var tiled = ExportPanel.TiledCheckBox.IsChecked == true;
        var plan = MapExport3DPlanner.Plan(
            SelectedExportMode, SelectedExportDirectionQuadrant,
            _exportMinX, _exportMaxX, _exportMinY, _exportMaxY, _exportMinZ, _exportMaxZ,
            _exportScale, tiled, Export3DMaxTileDimension, Export3DMaxImageDimension);

        var pxPerCell = (int)Math.Round(MapExport3DPlanner.BaseScalePxPerUnit * _exportScale * 4096f);
        var totalTiles = (long)plan.Cols * plan.Rows;
        var output = ExportPanel.OutputSizeText;
        if (tiled && totalTiles > 1)
        {
            RuntimeLocalization.SetText(output, "WorldView3DExportPanel_OutputSizeTiled", plan.ImageWidth,
                plan.ImageHeight, pxPerCell, _exportScale, plan.Cols, plan.Rows, totalTiles);
        }
        else if (totalTiles > 1)
        {
            RuntimeLocalization.SetText(output, "WorldView3DExportPanel_OutputSizeStitched", plan.ImageWidth,
                plan.ImageHeight, pxPerCell, _exportScale, plan.Cols, plan.Rows);
        }
        else
        {
            RuntimeLocalization.SetText(output, "WorldView3DExportPanel_OutputSize", plan.ImageWidth,
                plan.ImageHeight, pxPerCell, _exportScale);
        }
    }

    private void UpdateExportRunEnabled()
    {
        if (ExportPanel.ExportRunButton is null) return;
        ExportPanel.ExportRunButton.IsEnabled =
            _exportBoundsValid
            && _selectedInterior is null
            && !string.IsNullOrWhiteSpace(ExportPanel.FolderTextBox.Text)
            && !string.IsNullOrWhiteSpace(ExportPanel.FileNameTextBox.Text);
    }

    /// <summary>
    ///     Host hook (<c>WorldExportPaneController</c>): the PNG render's Live preview turned on or off. On, the live view
    ///     shows what Export… writes with the panel's settings: its includes, its projection framing its whole region,
    ///     and the framing overlay; it follows the panel while it runs. Off puts the view's own includes and camera back.
    /// </summary>
    internal void SetExportPreview(bool on)
    {
        if (on == _exportPreviewRestore is not null)
        {
            return;
        }

        if (on)
        {
            _exportPreviewRestore = (WorldView3DExportPreview.ReadLive(SettingsPanel), CaptureProjectionView());
            RefreshExportPreview();
        }
        else
        {
            var (includes, projection) = _exportPreviewRestore!.Value;
            _exportPreviewRestore = null;
            WorldView3DExportPreview.ApplyLive(SettingsPanel, includes);
            if (_exportPreviewPose is { } pose && CaptureProjectionView() == pose)
            {
                RestoreProjectionView(projection);
            }

            _exportPreviewPose = null;
        }

        _exportFramingDirty = true;
    }

    /// <summary>Host hook: a cell terrain GLB's Live preview frames <paramref name="cell" />'s grid square, or ends (null).</summary>
    internal void SetExportCellPreview(CellRecord? cell)
    {
        (Vector3 Min, Vector3 Max)? framing = null;
        if (cell is { GridX: int gridX, GridY: int gridY })
        {
            var (minZ, maxZ) = ComputeGridZExtent([cell]) ?? (Export3DFallbackMinZ, Export3DFallbackMaxZ);
            framing = (new Vector3(gridX * _cellSize, gridY * _cellSize, minZ),
                new Vector3((gridX + 1f) * _cellSize, (gridY + 1f) * _cellSize, maxZ));
        }

        if (framing != _exportCellFraming)
        {
            _exportCellFraming = framing;
            _exportFramingDirty = true;
        }
    }

    /// <summary>While the preview runs: the panel's includes on the live view and its projection on the live camera.</summary>
    private void RefreshExportPreview()
    {
        if (_exportPreviewRestore is null)
        {
            return;
        }

        WorldView3DExportPreview.ApplyLive(SettingsPanel, WorldView3DExportPreview.ReadExport(ExportPanel));
        if (_exportBoundsValid)
        {
            ShowProjectionFraming(SelectedExportMode, PlanExportFraming());
            _exportPreviewPose = CaptureProjectionView();
        }

        _exportFramingDirty = true;
    }

    /// <summary>The plan of the export the panel would run now over the captured bounds.</summary>
    private Export3DPlan PlanExportFraming() => MapExport3DPlanner.Plan(
        SelectedExportMode, SelectedExportDirectionQuadrant,
        _exportMinX, _exportMaxX, _exportMinY, _exportMaxY, _exportMinZ, _exportMaxZ, _exportScale,
        ExportPanel.TiledCheckBox.IsChecked == true, Export3DMaxTileDimension, Export3DMaxImageDimension);

    /// <summary>
    ///     Rebuilds the framing edge list when the projection/bounds changed. Called from the
    ///     live frame only while the overlay is visible, so an inactive preview costs nothing.
    /// </summary>
    private void EnsureExportFramingLines()
    {
        if (!_exportFramingDirty) return;
        _exportFramingDirty = false;
        _exportFramingLines = _exportCellFraming is { } cell
            ? ExportFramingGeometry.Build(cell.Min, cell.Max, eye: null)
            : _exportBoundsValid ? BuildExportFramingLines() : null;
    }

    /// <summary>
    ///     The export's captured world AABB (12 edges) + a view-direction gizmo from the box
    ///     center toward the ortho eye — a flat list of edge endpoint PAIRS in absolute world coords.
    /// </summary>
    private Vector3[] BuildExportFramingLines()
    {
        var plan = PlanExportFraming();
        return ExportFramingGeometry.Build(
            new Vector3(_exportMinX, _exportMinY, _exportMinZ),
            new Vector3(_exportMaxX, _exportMaxY, _exportMaxZ),
            OrthoViewProjBuilder.EyePosition(plan.Focus, plan.Azimuth, plan.Elevation));
    }

    /// <summary>
    ///     Recomputes the export's captured world bounds from the active exterior worldspace and
    ///     refreshes the output-size readout, the Export-enabled state, and the folder/name defaults.
    ///     Must be called on data load and on every worldspace/interior change — a persistent tab can't
    ///     capture bounds once the way the old dialog did.
    /// </summary>
    internal void RefreshExportBounds()
    {
        if (ExportPanel is null) return;

        _exportBoundsValid = false;
        if (_data is not null && _selectedInterior is null)
        {
            var cells = ExportCells(_data);
            if (cells.Count > 0)
            {
                var minGx = cells.Min(c => c.GridX!.Value);
                var maxGx = cells.Max(c => c.GridX!.Value);
                var minGy = cells.Min(c => c.GridY!.Value);
                var maxGy = cells.Max(c => c.GridY!.Value);
                _exportMinX = minGx * _cellSize;
                _exportMaxX = (maxGx + 1) * _cellSize;
                _exportMinY = minGy * _cellSize;
                _exportMaxY = (maxGy + 1) * _cellSize;
                (_exportMinZ, _exportMaxZ) =
                    ComputeGridZExtent(cells) ?? (Export3DFallbackMinZ, Export3DFallbackMaxZ);
                _exportBoundsValid = true;
            }
        }

        if (_exportBoundsValid && !_exportSeeded)
        {
            _exportSeeded = true;
            ExportPanel.TerrainCheckBox.IsChecked = _showTerrain;
            ExportPanel.MeshesCheckBox.IsChecked = _showReferences;
            ExportPanel.WaterCheckBox.IsChecked = _showWater;
            ExportPanel.TreesCheckBox.IsChecked = !_hiddenCategories.Contains(PlacedObjectCategory.Tree);
            ExportPanel.GrassCheckBox.IsChecked = _showGrass;
            ExportPanel.ActorsCheckBox.IsChecked = !_hiddenCategories.Contains(PlacedObjectCategory.Npc);
            ExportPanel.ActivatorsCheckBox.IsChecked =
                !_hiddenCategories.Contains(PlacedObjectCategory.Activator);
            ExportPanel.MarkersCheckBox.IsChecked = _showMarkers;
            ExportPanel.DisabledCheckBox.IsChecked = _showDisabled;
            ExportPanel.NavMeshCheckBox.IsChecked = _showNavMesh;
            ExportPanel.CollisionCheckBox.IsChecked = _showCollision;
            ExportPanel.GridCheckBox.IsChecked = _showWireframe;
            ExportPanel.LightingCheckBox.IsChecked = _showLighting;
            ExportPanel.FogCheckBox.IsChecked = _showFog;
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
                ExportPanel.FileNameTextBox.Text = $"{ExportWorldspaceName()}_3d";
            }
        }

        UpdateExportOutputSize();
        UpdateExportRunEnabled();
        _exportFramingDirty = true;
        RefreshExportPreview();
    }

    private string ExportWorldspaceName()
    {
        var wsIdx = WorldspaceComboBox.SelectedIndex;
        return _data?.Worldspaces is { } wss && wsIdx >= 0 && wsIdx < wss.Count
            ? wss[wsIdx].EditorId ?? wss[wsIdx].FullName ?? "worldspace"
            : "worldspace";
    }

    /// <summary>
    ///     Runs the export: reads the panel's current options, plans, and drives the offscreen
    ///     pipeline to <c>{folder}\{name}.png</c> (tiled runs add <c>_r{j}_c{i}</c> + a manifest). This is
    ///     the relocated body of the former <c>ExportButton_Click</c>, sourced from the panel + folder/name
    ///     fields instead of a modal dialog + save picker.
    /// </summary>
    private async void ExportRun_Click(object sender, RoutedEventArgs e)
    {
        if (_data is null) return;
        if (!CanRenderProjectionExport)
        {
            ShowStatus("3D export isn't ready yet — the renderer is still initializing.", autoDismiss: true);
            return;
        }

        if (_selectedInterior is not null)
        {
            ShowStatus("3D export covers exterior worldspaces. Switch to an exterior view first.", autoDismiss: true);
            return;
        }

        var cells = ExportCells(_data);
        if (cells.Count == 0)
        {
            ShowStatus("No exterior cells in the active worldspace to export.", autoDismiss: true);
            return;
        }

        var folder = ExportPanel.FolderTextBox.Text?.Trim();
        var name = ExportPanel.FileNameTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(name)) return;
        if (!Directory.Exists(folder))
        {
            ShowStatus($"Export folder does not exist:\n{folder}", autoDismiss: true);
            return;
        }

        _exportLastFolder = folder;
        var basePath = Path.Combine(folder, name + ".png");

        var inputs = PrepareProjectionExport(
            cells, SelectedExportMode, SelectedExportDirectionQuadrant, _exportScale,
            ExportPanel.TiledCheckBox.IsChecked == true);

        var progress = new ExportProgressController(XamlRoot);
        _ = progress.ShowAsync();
        // Pause the live render loop: the export records on the shared command recorder, which would
        // race the per-frame loop. Drain the GPU so no in-flight frame collides with the first tile.
        DetachRenderLoop();
        try
        {
            _commandRecorder12?.WaitForGpuIdle();
            await RunProjectionExportAsync(
                inputs.Plan, inputs.Options, basePath, inputs.ZSpan, inputs.TiledOutput,
                inputs.ContentCellCenters, progress, progress.Cts.Token);
        }
        catch (OperationCanceledException)
        {
            // User canceled — keep whatever tiles were already written.
        }
        catch (Exception ex)
        {
            Core.Diagnostics.Logger.Instance.Warn("3D export failed: {0}", ex.ToString());
        }
        finally
        {
            progress.Complete();
            AttachRenderLoop();
        }
    }

    /// <summary>
    ///     The inputs of one 3D export over <paramref name="cells" />: their world bounds (the grid rectangle and the
    ///     placed-object Z extent), the include options read from the panel's own checkboxes, the plan, whether the run
    ///     writes tiles plus a manifest, and the content inventory the tile loop's broadphase tests. Shared by
    ///     <see cref="ExportRun_Click" /> and the profiler's export-tile route
    ///     (<see cref="Profiler_RunProjectionExportAsync" />), so both export from identical inputs.
    /// </summary>
    private ProjectionExportInputs PrepareProjectionExport(
        List<CellRecord> cells, ProjectionMode mode, int directionQuadrant, float scale, bool tiledRequested)
    {
        var minGx = cells.Min(c => c.GridX!.Value);
        var maxGx = cells.Max(c => c.GridX!.Value);
        var minGy = cells.Min(c => c.GridY!.Value);
        var maxGy = cells.Max(c => c.GridY!.Value);
        var worldMinX = minGx * _cellSize;
        var worldMaxX = (maxGx + 1) * _cellSize;
        var worldMinY = minGy * _cellSize;
        var worldMaxY = (maxGy + 1) * _cellSize;
        var (worldMinZ, worldMaxZ) = ComputeGridZExtent(cells) ?? (Export3DFallbackMinZ, Export3DFallbackMaxZ);

        var hidden = new HashSet<PlacedObjectCategory>(_hiddenCategories);
        if (ExportPanel.ActivatorsCheckBox.IsChecked == true) hidden.Remove(PlacedObjectCategory.Activator);
        else hidden.Add(PlacedObjectCategory.Activator);
        foreach (var category in (ReadOnlySpan<PlacedObjectCategory>)
                 [PlacedObjectCategory.Npc, PlacedObjectCategory.Creature])
        {
            if (ExportPanel.ActorsCheckBox.IsChecked == true) hidden.Remove(category);
            else hidden.Add(category);
        }

        if (ExportPanel.TreesCheckBox.IsChecked == true) hidden.Remove(PlacedObjectCategory.Tree);
        else hidden.Add(PlacedObjectCategory.Tree);

        var opts = new Export3DOptions(
            ShowTerrain: ExportPanel.TerrainCheckBox.IsChecked == true,
            ShowReferences: ExportPanel.MeshesCheckBox.IsChecked == true,
            ShowGrass: ExportPanel.GrassCheckBox.IsChecked == true,
            ShowWater: ExportPanel.WaterCheckBox.IsChecked == true,
            ShowNavMesh: ExportPanel.NavMeshCheckBox.IsChecked == true,
            ShowCollision: ExportPanel.CollisionCheckBox.IsChecked == true,
            ShowGrid: ExportPanel.GridCheckBox.IsChecked == true,
            ShowDisabled: ExportPanel.DisabledCheckBox.IsChecked == true,
            ShowMarkers: ExportPanel.MarkersCheckBox.IsChecked == true,
            EnableLighting: ExportPanel.LightingCheckBox.IsChecked == true,
            EnableFog: ExportPanel.FogCheckBox.IsChecked == true,
            HiddenCategories: hidden);

        var plan = MapExport3DPlanner.Plan(
            mode, directionQuadrant,
            worldMinX, worldMaxX, worldMinY, worldMaxY, worldMinZ, worldMaxZ,
            scale, tiledRequested, Export3DMaxTileDimension, Export3DMaxImageDimension);

        // Per-tile PNGs + manifest only when the user asked for tiles AND there is more than one; a
        // one-tile "tiled" run stays a single PNG. A non-tiled grid > 1 tile is stitched into one PNG.
        var tiledOutput = tiledRequested && ((long)plan.Cols * plan.Rows) > 1;

        // World-space centers of the worldspace's ACTUAL cells — lets the tile loop skip a provably
        // empty tile before spending a full GPU render + readback (see RunProjectionExportAsync).
        var contentCellCenters = cells
            .Select(c => ((c.GridX!.Value + 0.5f) * _cellSize, (c.GridY!.Value + 0.5f) * _cellSize))
            .ToList();

        return new ProjectionExportInputs(plan, opts, worldMaxZ - worldMinZ, tiledOutput, contentCellCenters);
    }
}
