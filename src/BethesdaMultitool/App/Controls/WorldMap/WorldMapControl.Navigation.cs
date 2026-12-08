using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData;
using Microsoft.UI.Xaml;

namespace BethesdaMultitool;

/// <summary>Navigation between worldspaces / cells / placed objects, and view-focus sharing with the 3D viewer.</summary>
public sealed partial class WorldMapControl
{
    private Vector2 GetNavigationCanvasSize()
    {
        var size = WorldMapViewportMath.ResolveCanvasSize(
            (float)MapCanvas.ActualWidth, (float)MapCanvas.ActualHeight, _lastCanvasSize);
        // A navigation before first layout has already centred the pan in this fallback viewport.
        // Seed resize tracking so the first real layout carries that centre to its measured size.
        if (!WorldMapViewportMath.IsUsableCanvasSize(_lastCanvasSize)) _lastCanvasSize = size;
        return size;
    }

    internal WorldNavState CaptureNavState() => _state.Capture(WorldspaceComboBox.SelectedIndex);

    internal void RestoreNavState(WorldNavState state)
    {
        _suppressNavEvents = true;
        DismissPicker();
        DisposeCellDetailBitmaps();
        HoverInfoText.Text = "";

        switch (state.Mode)
        {
            case ViewMode.CellDetail when state.CellFormId.HasValue:
                if (state.WorldspaceComboIndex >= 0 &&
                    state.WorldspaceComboIndex != WorldspaceComboBox.SelectedIndex)
                {
                    WorldspaceComboBox.SelectedIndex = state.WorldspaceComboIndex;
                }

                var cell = _state.FindCellByFormId(state.CellFormId.Value);
                if (cell != null)
                {
                    NavigateToCell(cell);
                }

                break;

            default:
                NavigateToWorldspace(state.WorldspaceComboIndex);
                break;
        }

        _suppressNavEvents = false;
    }

    private void NotifyBeforeNavigate()
    {
        if (!_suppressNavEvents) BeforeNavigate?.Invoke();
    }

    // Toolbar Zoom-to-Fit and the R keybind share one framing path (WorldMapControl.Input).
    private void ZoomFit_Click(object sender, RoutedEventArgs e) => ResetViewToActiveExtent();

    /// <summary>Switches to cell-detail view for the given cell and zooms to fit it.</summary>
    public void NavigateToCell(CellRecord cell)
    {
        NotifyBeforeNavigate();
        _state.NavigateToCell(cell);
        _hoveredObject = null;
        DismissPicker();

        HoverInfoText.Text = FormatCellDisplayName(cell);
        // The overview's layer notice ("Heightmap produced no renderable data.") speaks for the overview's cells, not
        // for the cell opened here: an interior never carries a heightmap (owner, review page, December 7).
        HideLayerBuildStatus();

        RebuildCellDetailBitmaps(cell);

        var canvasSize = GetNavigationCanvasSize();
        WorldMapViewportHelper.ZoomToFitCell(cell,
            canvasSize.X, canvasSize.Y,
            out _zoom, out _panOffset);
        MapCanvas.Invalidate();
    }

    private static string FormatCellDisplayName(CellRecord cell) =>
        cell.FullName ?? cell.EditorId ?? $"0x{cell.FormId:X8}";

    internal void NavigateToCellPublic(CellRecord cell) => NavigateToCell(cell);

    /// <summary>Selects the given worldspace, then centers the overview on the given cell.</summary>
    public void NavigateToWorldspaceAndCell(int worldspaceIndex, CellRecord cell)
    {
        WorldspaceComboBox.SelectedIndex = worldspaceIndex;
        NavigateToCellInOverview(cell);
    }

    /// <summary>Centers the worldspace overview on the given exterior cell without entering cell-detail mode.</summary>
    public void NavigateToCellInOverview(CellRecord cell)
    {
        EnsureOverviewMode();
        if (!cell.GridX.HasValue || !cell.GridY.HasValue) return;

        var cellCenterX = (cell.GridX.Value + 0.5f) * _cellSize;
        var cellCenterY = -(cell.GridY.Value + 0.5f) * _cellSize;
        var canvasSize = GetNavigationCanvasSize();
        _zoom = Math.Min(canvasSize.X, canvasSize.Y) / (_cellSize * 3f);
        _panOffset = WorldMapViewportMath.CenterOnWorld(canvasSize, _zoom, new Vector2(cellCenterX, cellCenterY));
        MapCanvas.Invalidate();
    }

    /// <summary>Selects the worldspace at the given combo index.</summary>
    public void NavigateToWorldspace(int worldspaceIndex)
    {
        if (worldspaceIndex < 0 || worldspaceIndex >= WorldspaceComboBox.Items.Count) return;
        DismissPicker();
        if (worldspaceIndex == WorldspaceComboBox.SelectedIndex && _state.Mode != ViewMode.WorldOverview)
        {
            EnsureOverviewMode();
            SelectObject(null);
            ApplyZoomToFitWorldspace();
            MapCanvas.Invalidate();
            InspectionContextChanged?.Invoke(this, EventArgs.Empty);
        }
        else WorldspaceComboBox.SelectedIndex = worldspaceIndex;
    }

    // View-focus sharing with the 3D viewer ------------------------------------------------------

    /// <summary>
    ///     Captures the current location + selection as a <see cref="WorldViewFocus" /> so the 3D viewer
    ///     can resume in the same area when the user switches views. Exterior: the world XY at the map's
    ///     view center (the 2D map negates Y, so it's stored back in the shared frame). Interior: the
    ///     selected interior cell.
    /// </summary>
    internal WorldViewFocus CaptureViewFocus()
    {
        var selected = _state.SelectedObject;
        var center2D = WorldMapViewportMath.GetCenterWorld(GetNavigationCanvasSize(), _zoom, _panOffset);
        if (_state.SelectedCell is { IsInterior: true } interior)
        {
            return new WorldViewFocus(-1, true, interior, center2D.X, -center2D.Y, selected, CellList.SortMode);
        }

        // The 3D viewer teleports its camera straight to this point, so it must land INSIDE the
        // authored cells: a zoomed-out overview centre (or one panned past the data) would otherwise
        // drop the camera outside the worldspace with nothing around it. Clamped to the same
        // occupied-cell bounds ZoomToFitWorldspace frames on, so the two views agree.
        if (WorldMapViewportMath.TryGetOccupiedCellBounds(GetActiveCells()) is { } dataBounds)
        {
            center2D = dataBounds.Clamp(center2D);
        }

        // 2D-map Y is the negative of the shared (3D / PlacedReference) Y.
        return new WorldViewFocus(
            WorldspaceComboBox.SelectedIndex, false, null, center2D.X, -center2D.Y, selected, CellList.SortMode);
    }

    /// <summary>
    ///     Resumes the view at a <see cref="WorldViewFocus" /> captured from the 3D viewer: switches to
    ///     the same worldspace, centers the overview on the shared world XY (re-flipping Y), and restores
    ///     the selection + cell-list sort. Interiors load the captured cell.
    /// </summary>
    internal void ApplyViewFocus(WorldViewFocus focus)
    {
        if (_data is null) return;
        ApplyCellSortMode(focus.SortMode);

        if (focus.IsInterior && focus.InteriorCell is { } interior)
        {
            if (_state.SelectedCell?.FormId != interior.FormId)
            {
                var previous = _suppressNavEvents;
                _suppressNavEvents = true;
                try { NavigateToCell(interior); }
                finally { _suppressNavEvents = previous; }
            }
            _panOffset = WorldMapViewportMath.CenterOnWorld(GetNavigationCanvasSize(), _zoom,
                new Vector2(focus.WorldX, -focus.WorldY));
            SelectObject(focus.Selected);
            MapCanvas.Invalidate();
            return;
        }

        // Switching the worldspace combo resets to overview + clears the selection synchronously, so
        // select AFTER. No-op when already on the right worldspace.
        if (focus.WorldspaceComboIndex >= 0 &&
            focus.WorldspaceComboIndex < WorldspaceComboBox.Items.Count &&
            focus.WorldspaceComboIndex != WorldspaceComboBox.SelectedIndex)
        {
            WorldspaceComboBox.SelectedIndex = focus.WorldspaceComboIndex;
        }

        // Shared world XY → 2D-map frame (negate Y), center the overview there (keeping the user's zoom).
        CenterOverviewOnWorld(focus.WorldX, -focus.WorldY);
        SelectObject(focus.Selected);
    }

    /// <summary>Centers the overview on a 2D-map world point, preserving the current zoom.</summary>
    private void CenterOverviewOnWorld(float worldX, float worldY)
    {
        EnsureOverviewMode();
        var canvasSize = GetNavigationCanvasSize();
        if (_zoom <= 0f) _zoom = 0.05f;
        _panOffset = WorldMapViewportMath.CenterOnWorld(canvasSize, _zoom, new Vector2(worldX, worldY));
        MapCanvas.Invalidate();
    }

    // The CellListControl owns the sort state + combo; its setter syncs both and re-sorts in place.
    private void ApplyCellSortMode(CellSortMode mode) => CellList.SortMode = mode;

    internal void NavigateToPlacement(PlacedReference reference, CellRecord cell)
    {
        if (!cell.IsInterior)
        {
            if (_data is not null)
            {
                NavigateToWorldspace(_data.ExteriorWorldspaceIndex(cell));
            }
            NavigateToObjectInOverview(reference);
            return;
        }
        if (_state.SelectedCell?.FormId != cell.FormId) NavigateToCell(cell);
        _panOffset = WorldMapViewportMath.CenterOnWorld(GetNavigationCanvasSize(), _zoom,
            new Vector2(reference.X, -reference.Y));
        SelectObject(reference);
        MapCanvas.Invalidate();
    }

    /// <summary>Centers and zooms the overview on a placed object, sizing the view to its object bounds.</summary>
    public void NavigateToObjectInOverview(PlacedReference obj)
    {
        EnsureOverviewMode();

        var objCenter = new Vector2(obj.X, -obj.Y);
        float viewRadius = 2048f;
        if (_data?.BoundsIndex.TryGetValue(obj.BaseFormId, out var bounds) == true)
        {
            var size = Math.Max(bounds.X2 - bounds.X1, bounds.Y2 - bounds.Y1) * obj.Scale;
            viewRadius = Math.Max(size * 3f, 1024f);
        }

        var canvasSize = GetNavigationCanvasSize();
        _zoom = Math.Min(canvasSize.X, canvasSize.Y) / (viewRadius * 4f);
        _panOffset = WorldMapViewportMath.CenterOnWorld(canvasSize, _zoom, objCenter);
        _state.SelectObject(obj);
        MapCanvas.Invalidate();
    }

    private void EnsureOverviewMode()
    {
        var wasCellDetail = _state.Mode == ViewMode.CellDetail;
        _state.EnsureOverviewMode();
        if (wasCellDetail)
        {
            DisposeCellDetailBitmaps();
            // The overview's notice, hidden while the cell was open, holds for the overview again.
            if (_overviewLayerNotice is { } notice) ShowLayerBuildStatus(notice, busy: false);
        }

        DismissPicker();
    }
}
