using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Drives the Explore &gt; Maps pane's Export section (owner design of December 2, 2026, targets 2 to 4). The rule is
///     <see cref="WorldExportPaneState" />'s; this collaborator applies it to <see cref="WorldExportNavigator" />: it
///     lists one "Export as …" button per export the active view supports, opens the chosen type's panel (the 2D map's
///     or the 3D view's own export panel, or the cell terrain GLB's) with the section's Live preview box seated above
///     its Export button, and turns the preview on and off in the active viewer. Leaving the section, collapsing the
///     pane, the back arrow and a view that no longer offers the type all turn the preview off and uncheck the box.
///     Nothing is persisted.
/// </summary>
/// <remarks>Construct, change state and dispose on the UI thread.</remarks>
internal sealed class WorldExportPaneController : IDisposable
{
    private readonly WorldExportPaneState _state = new();
    private readonly WorldExportNavigator _navigator;
    private readonly WorldMapControl _map;
    private readonly WorldView3DControl _view3D;
    private readonly Func<CellRecord?> _selectedCell;
    private readonly CellTerrainGlbExportDriver _cellTerrain = new();
    private readonly (WorldExportKind Kind, Button Button)[] _typeButtons;
    private bool _show3D;
    private bool _syncingPreview;
    private bool _disposed;

    /// <summary>Connects the section to both viewers and shows the 2D list.</summary>
    /// <param name="navigator">The Export section's two levels.</param>
    /// <param name="map">The 2D map, owner of the PNG map image's panel and preview.</param>
    /// <param name="view3D">The 3D view, owner of the PNG render's panel and preview.</param>
    /// <param name="selectedCell">The cell the user inspected (not an object's cell), or null.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public WorldExportPaneController(WorldExportNavigator navigator, WorldMapControl map, WorldView3DControl view3D,
        Func<CellRecord?> selectedCell)
    {
        ArgumentNullException.ThrowIfNull(navigator);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(view3D);
        ArgumentNullException.ThrowIfNull(selectedCell);
        _navigator = navigator;
        _map = map;
        _view3D = view3D;
        _selectedCell = selectedCell;
        _typeButtons =
        [
            (WorldExportKind.MapImagePng, navigator.MapImagePngButton),
            (WorldExportKind.RenderPng, navigator.RenderPngButton),
            (WorldExportKind.CellTerrainGlb, navigator.CellTerrainGlbButton)
        ];
        foreach (var (_, button) in _typeButtons)
        {
            button.Click += OnTypeClick;
        }

        navigator.LivePreviewCheckBox.Checked += OnPreviewChanged;
        navigator.LivePreviewCheckBox.Unchecked += OnPreviewChanged;
        navigator.BackButton.Click += OnBackClick;
        Present(slide: false);
    }

    /// <summary>
    ///     The 2D/3D view changed: the list follows the incoming view, an open type it does not offer closes, the
    ///     preview moves with it, and the incoming viewer recomputes its export bounds.
    /// </summary>
    /// <param name="show3D">Whether the 3D view is active now.</param>
    public void SetView(bool show3D)
    {
        if (_disposed)
        {
            return;
        }

        _show3D = show3D;
        RefreshActiveExportBounds();
        Refresh();
    }

    /// <summary>
    ///     The icon rail opened the pane on Export, or left it (another section, or collapsed to the rail): leaving
    ///     turns the preview off; opening re-reads the selection and the active viewer's export bounds.
    /// </summary>
    /// <param name="showing">Whether Export is on screen now.</param>
    public void SetSectionShowing(bool showing)
    {
        if (_disposed)
        {
            return;
        }

        _state.SetSectionShowing(showing);
        if (showing)
        {
            RefreshActiveExportBounds();
        }

        Refresh();
    }

    /// <summary>Whether the view shows an export's Live preview now.</summary>
    public bool PreviewActive => !_disposed && _state.PreviewActive;

    /// <summary>
    ///     The inspected cell or object changed: the list re-reads what can be exported (the cell terrain GLB follows the
    ///     inspected cell), and a running cell preview frames the new cell or ends with its type.
    /// </summary>
    public void SelectionChanged()
    {
        if (_disposed)
        {
            return;
        }

        Refresh();
    }

    /// <summary>Detaches every control and cancels a running GLB export once; the viewers retire on their own.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var (_, button) in _typeButtons)
        {
            button.Click -= OnTypeClick;
        }

        _navigator.LivePreviewCheckBox.Checked -= OnPreviewChanged;
        _navigator.LivePreviewCheckBox.Unchecked -= OnPreviewChanged;
        _navigator.BackButton.Click -= OnBackClick;
        _cellTerrain.Dispose();
    }

    /// <summary>An "Export as …" button: slides its panel in, and moves focus to the back arrow at its head.</summary>
    /// <param name="sender">The type's button.</param>
    /// <param name="args">The click.</param>
    private void OnTypeClick(object sender, RoutedEventArgs args)
    {
        var kind = _typeButtons.First(entry => ReferenceEquals(entry.Button, sender)).Kind;
        if (_disposed || !_state.Supported.Contains(kind))
        {
            return;
        }

        _state.Choose(kind);
        Present(slide: true);
        FocusAfterLayout(_navigator.BackButton);
    }

    /// <summary>The back arrow: returns to the list, preview off, focus on the type the user came from.</summary>
    /// <param name="sender">The back arrow.</param>
    /// <param name="args">The click.</param>
    private void OnBackClick(object sender, RoutedEventArgs args)
    {
        if (_disposed || _state.Open is not { } open)
        {
            return;
        }

        _state.Back();
        Present(slide: false);
        FocusAfterLayout(_typeButtons.First(entry => entry.Kind == open).Button);
    }

    /// <summary>The Live preview box flipped (pointer, Space or UI Automation's Toggle); a refused check is undone.</summary>
    /// <param name="sender">The Live preview check box.</param>
    /// <param name="args">The native state notification.</param>
    private void OnPreviewChanged(object sender, RoutedEventArgs args)
    {
        if (_syncingPreview || _disposed)
        {
            return;
        }

        _state.RequestPreview(_navigator.LivePreviewCheckBox.IsChecked == true);
        SyncPreviewBox();
        ApplyPreview();
    }

    /// <summary>Re-reads what the view can export and shows the result.</summary>
    private void Refresh()
    {
        var cellTerrain = CellTerrainGlbExport.TryGetTerrain(_selectedCell(), out _);
        _state.SetSupported(WorldExportCatalog.Supported(_show3D, cellTerrain));
        Present(slide: false);
    }

    /// <summary>Shows the listed buttons and the open page, syncs the preview box and applies the preview.</summary>
    /// <param name="slide">True when the user just chose the open type.</param>
    private void Present(bool slide)
    {
        foreach (var (kind, button) in _typeButtons)
        {
            button.Visibility = _state.Supported.Contains(kind) ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_state.Open is { } open)
        {
            if (open == WorldExportKind.CellTerrainGlb)
            {
                _cellTerrain.Show(_selectedCell());
            }

            _navigator.SeatLivePreview(SlotFor(open));
            _navigator.ShowPage(TitleKey(open), PanelFor(open), slide);
        }
        else
        {
            _navigator.ShowList();
        }

        SyncPreviewBox();
        ApplyPreview();
    }

    /// <summary>Checks the Live preview box exactly while the rule has the preview checked.</summary>
    private void SyncPreviewBox()
    {
        var box = _navigator.LivePreviewCheckBox;
        if (box.IsChecked == _state.PreviewChecked)
        {
            return;
        }

        _syncingPreview = true;
        try
        {
            box.IsChecked = _state.PreviewChecked;
        }
        finally
        {
            _syncingPreview = false;
        }
    }

    /// <summary>
    ///     Tells each viewer what to preview: the PNG map image on the 2D map, the PNG render in the 3D view, a cell
    ///     terrain GLB's cell in whichever view is active; everything else off, which restores that viewer's own view.
    /// </summary>
    private void ApplyPreview()
    {
        var open = _state.PreviewActive ? _state.Open : null;
        _map.SetExportPreview(open == WorldExportKind.MapImagePng && !_show3D);
        _view3D.SetExportPreview(open == WorldExportKind.RenderPng && _show3D);
        var cell = open == WorldExportKind.CellTerrainGlb ? _selectedCell() : null;
        _map.SetExportCellPreview(_show3D ? null : cell);
        _view3D.SetExportCellPreview(_show3D ? cell : null);
    }

    /// <summary>The active viewer recomputes its export rectangle, readout and defaults for the current worldspace.</summary>
    private void RefreshActiveExportBounds()
    {
        if (_show3D)
        {
            _view3D.RefreshExportBounds();
        }
        else
        {
            _map.RefreshExportBounds();
        }
    }

    /// <summary>
    ///     Moves keyboard focus once the level just shown has been laid out: the clicked button collapses with its level,
    ///     so focus would otherwise fall out of the pane.
    /// </summary>
    /// <param name="target">The control to focus.</param>
    private void FocusAfterLayout(Control target)
    {
        _navigator.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_disposed)
            {
                target.Focus(FocusState.Programmatic);
            }
        });
    }

    /// <summary>The type's panel.</summary>
    /// <param name="kind">The open type.</param>
    /// <returns>The viewer-owned PNG panel, or the cell terrain GLB's.</returns>
    private UIElement PanelFor(WorldExportKind kind) => kind switch
    {
        WorldExportKind.MapImagePng => _map.ExportPanel,
        WorldExportKind.RenderPng => _view3D.ExportPanel,
        _ => _cellTerrain.Panel
    };

    /// <summary>The type panel's slot for the Live preview box, above its Export button.</summary>
    /// <param name="kind">The open type.</param>
    /// <returns>The panel's <c>LivePreviewSlot</c>.</returns>
    private ContentPresenter SlotFor(WorldExportKind kind) => kind switch
    {
        WorldExportKind.MapImagePng => _map.ExportPanel.LivePreviewSlot,
        WorldExportKind.RenderPng => _view3D.ExportPanel.LivePreviewSlot,
        _ => _cellTerrain.Panel.LivePreviewSlot
    };

    /// <summary>The Resources.resw key of the type's "Export as …" heading.</summary>
    /// <param name="kind">The open type.</param>
    /// <returns>The key.</returns>
    private static string TitleKey(WorldExportKind kind) => kind switch
    {
        WorldExportKind.MapImagePng => "WorldExport_TitleMapImagePng",
        WorldExportKind.RenderPng => "WorldExport_TitleRenderPng",
        _ => "WorldExport_TitleCellTerrainGlb"
    };
}
