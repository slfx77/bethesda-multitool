using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.WinUI.Layout;
using Slfx77.Multitool.WinUI.Localization;
using AssetPaneLayout = BethesdaMultitool.Core.Ui.AssetPaneLayout;

namespace BethesdaMultitool;

/// <summary>
///     Owns the three-column pane layout: the Shared collapsible side panels, the narrow-window width
///     clamp, the pane-toggle accelerators and the persisted widths and collapsed flags.
///     <para>
///         In-session the Shared controller restores the exact expanded width on expand. Across
///         sessions <see cref="AssetPaneLayout" /> is written to the workflow store, debounced after a
///         resize and immediately after a collapse or expand; the pending write is awaited at disposal.
///         Collapsing the preview pane hides its expanded card, an ancestor of every media host, so the
///         media hosts stop through their own presentation activity. The two Direct3D 12 surfaces (the
///         mesh viewer and the native document preview) observe no ancestor visibility, so they are told here.
///     </para>
///     <para>
///         Until the user drags the preview splitter, the preview column follows the window at half of the three
///         columns (<see cref="AssetPaneLayout.DefaultPreviewWidth" />); a width the pane applied itself is never stored
///         as a choice (<see cref="AssetPaneLayout.IsUserWidth" />), and a dragged width is kept from then on
///         (<see cref="AssetPaneLayout.PreviewWidthChosen" />).
///     </para>
/// </summary>
public sealed partial class AssetBrowserTab
{
    private static readonly TimeSpan LayoutSaveDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>The preview width this pane last applied itself (the XAML width until the first default).</summary>
    private double _appliedPreviewWidth = AssetPaneLayout.InitialPreviewWidth;

    private PanelWidthClamp? _paneClamp;
    private WorkflowSettingsStore? _layoutStore;
    private DispatcherQueueTimer? _layoutSaveTimer;
    private AssetPaneLayout _paneLayout = AssetPaneLayout.Default;
    private AssetPaneLayout? _savedPaneLayout;
    private Task _layoutSaveWork = Task.CompletedTask;
    private bool _paneLayoutRestored;
    private bool _applyingPaneLayout;
    private bool _previewCollapsed;
    private readonly Flyout _compactFileTree = new();
    private bool _treeIsOverlay;
    private bool _updatingTreePlacement;
    private bool _treePlacementQueued;
    private bool _openTreeAfterPlacement;

    /// <summary>Gives the retained Shared filter toolbar the full gallery width when tree and sort would clip its view selector.</summary>
    private void GalleryToolbar_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_disposed || args.NewSize.Width <= 0) return;
        var stacked = AssetPaneLayout.StackGalleryToolbar(args.NewSize.Width);
        var toolbarRow = stacked ? 1 : 0;
        if (Grid.GetRow(AssetGalleryFilter) == toolbarRow) return;

        Grid.SetRow(AssetGalleryFilter, toolbarRow);
        Grid.SetColumn(AssetGalleryFilter, stacked ? 0 : 1);
        Grid.SetColumnSpan(AssetGalleryFilter, stacked ? 3 : 1);
        GalleryToolbarHost.RowSpacing = stacked ? 4 : 0;
    }

    /// <summary>Connects both side panels, the clamp and the save timer, then restores the persisted layout.</summary>
    /// <param name="localization">The window's localization owner, which names the panels and their commands.</param>
    private void InitializePaneLayout(LocalizationController localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        TreePanel.Initialize(TreeColumn, TreeSplitter, localization, "Assets_TreePanel", "Assets.TreePanel",
            collapseToRight: false, stripWidth: AssetPaneLayout.StripWidth);
        PreviewPanel.Initialize(PreviewColumn, PreviewSplitter, localization, "Assets_PreviewPanel", "Assets.PreviewPanel",
            collapseToRight: true, stripWidth: AssetPaneLayout.StripWidth);
        // Shared splitters draw the single visible divider. The neighboring cards must not draw another.
        if (TreePanel.FindName("ExpandedCard") is Border treeCard)
        {
            treeCard.CornerRadius = new CornerRadius(8, 0, 0, 8);
            treeCard.BorderThickness = new Thickness(1, 1, 0, 1);
        }

        if (PreviewPanel.FindName("ExpandedCard") is Border previewCard)
        {
            previewCard.CornerRadius = new CornerRadius(0);
            previewCard.BorderThickness = new Thickness(0, 1, 0, 1);
        }
        TreePanel.CollapsedChanged += TreePanel_CollapsedChanged;
        _compactFileTree.OverlayInputPassThroughElement = FileTreeToggle;
        _compactFileTree.Closed += OnCompactFileTreeClosed;
        PreviewPanel.CollapsedChanged += PreviewPanel_CollapsedChanged;
        TreePanel.SizeChanged += Pane_SizeChanged;
        PreviewPanel.SizeChanged += Pane_SizeChanged;
        AssetColumns.SizeChanged += AssetColumns_SizeChanged;
        AssetGalleryView.ViewModeChanged += AssetGalleryView_ModeChanged;
        _paneClamp = new PanelWidthClamp(AssetColumns, TreeColumn, GalleryColumn, PreviewColumn);
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = LayoutSaveDelay;
        timer.IsRepeating = false;
        timer.Tick += LayoutSaveTimer_Tick;
        _layoutSaveTimer = timer;
        _ = InitializePaneLayoutAsync();
    }

    /// <summary>Reads the persisted layout off-thread once and applies widths before collapsed flags.</summary>
    /// <returns>Observed restoration; a failed read leaves the XAML defaults and logs.</returns>
    private async Task InitializePaneLayoutAsync()
    {
        try
        {
            var preferences = SettingsLocation.ForApplication("BethesdaMultitool");
            var store = new WorkflowSettingsStore(Path.Combine(Path.GetDirectoryName(preferences)!, "workflows.json"));
            _layoutStore = store;
            // This application preference read is independent of the browser source; disposal is checked below.
            var layout = await Task.Run(() => AssetPaneLayout.Parse(store.Load()), CancellationToken.None);
            if (_disposed) return;
            _savedPaneLayout = layout;
            ApplyPaneLayout(layout);
        }
        catch (Exception failure)
        {
            PaneLayoutFailed(failure);
        }
        finally
        {
            _paneLayoutRestored = true;
        }

        // A failed read keeps the default layout, whose preview width still follows the window.
        if (!_disposed)
        {
            UpdateTreePlacement();
            ApplyDefaultPreviewWidth();
        }
    }

    /// <summary>
    ///     Applies persisted widths to expanded columns (a preview width only when the user chose it, else the default
    ///     half of the columns), then the collapsed flags through the Shared panels.
    /// </summary>
    /// <param name="layout">The parsed, already clamped layout.</param>
    private void ApplyPaneLayout(AssetPaneLayout layout)
    {
        _applyingPaneLayout = true;
        try
        {
            _paneLayout = layout;
            if (!TreePanel.IsCollapsed) TreeColumn.Width = new GridLength(layout.TreeWidth);
            if (!PreviewPanel.IsCollapsed)
            {
                if (layout.PreviewWidthChosen)
                {
                    PreviewColumn.Width = new GridLength(layout.PreviewWidth);
                    _appliedPreviewWidth = layout.PreviewWidth;
                }
                else
                {
                    ApplyDefaultPreviewWidth();
                }
            }

            TreePanel.SetCollapsed(layout.TreeCollapsed);
            PreviewPanel.SetCollapsed(layout.PreviewCollapsed);
        }
        finally { _applyingPaneLayout = false; }
    }

    /// <summary>
    ///     Gives an expanded preview column the default width for the current columns (half of them, within the gallery's
    ///     and the preview's minima) while the user has not chosen one; a column not laid out yet waits for its size.
    /// </summary>
    private void ApplyDefaultPreviewWidth()
    {
        var columns = AssetColumns.ActualWidth;
        if (_paneLayout.PreviewWidthChosen || PreviewPanel.IsCollapsed || !double.IsFinite(columns) || columns <= 0)
        {
            return;
        }

        var tree = TreeColumn.Width.IsAbsolute ? TreeColumn.Width.Value : TreeColumn.ActualWidth;
        var width = AssetPaneLayout.DefaultPreviewWidth(columns, tree,
            AssetGalleryView.ViewMode == BrowserViewMode.List);
        _appliedPreviewWidth = width;
        if (!PreviewColumn.Width.IsAbsolute || AssetPaneLayout.IsUserWidth(PreviewColumn.Width.Value, width))
        {
            PreviewColumn.Width = new GridLength(width);
        }
    }

    /// <summary>Lets an undragged preview column follow the window once the persisted layout is restored.</summary>
    /// <param name="sender">The three-column grid.</param>
    /// <param name="args">The new size.</param>
    private void AssetColumns_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_disposed || !_paneLayoutRestored)
        {
            return;
        }

        UpdateTreePlacement();
        ApplyDefaultPreviewWidth();
    }

    /// <summary>Rebalances the default preview when the retained gallery changes between thumbnails and Details.</summary>
    private void AssetGalleryView_ModeChanged(object? sender, EventArgs args)
    {
        if (_disposed || !_paneLayoutRestored) return;
        UpdateTreePlacement();
        ApplyDefaultPreviewWidth();
    }

    /// <summary>Records the tree panel's collapsed flag; hiding the file list changes no presentation.</summary>
    /// <param name="sender">The tree panel.</param>
    /// <param name="args">The completed transition.</param>
    private void TreePanel_CollapsedChanged(object? sender, EventArgs args)
    {
        if (_disposed || _treeIsOverlay || _updatingTreePlacement) return;
        FileTreeToggle.IsChecked = !TreePanel.IsCollapsed;
        _paneLayout = _paneLayout.WithTreeCollapsed(TreePanel.IsCollapsed);
        if (_applyingPaneLayout) return;

        QueuePaneLayoutSave();
        if (!_paneLayoutRestored) return;
        _openTreeAfterPlacement = !TreePanel.IsCollapsed;
        if (!_treePlacementQueued)
        {
            // Let Shared's collapse controller finish its native transition before changing parents or opening the flyout.
            _treePlacementQueued = DispatcherQueue.TryEnqueue(UpdateTreeAfterUserToggle);
        }
    }

    private void UpdateTreeAfterUserToggle()
    {
        _treePlacementQueued = false;
        var openTree = _openTreeAfterPlacement;
        _openTreeAfterPlacement = false;
        if (_disposed || !_paneLayoutRestored) return;

        UpdateTreePlacement();
        ApplyDefaultPreviewWidth();
        if (openTree && _treeIsOverlay && !_paneLayout.TreeCollapsed && !_compactFileTree.IsOpen)
        {
            ShowCompactFileTree();
        }
    }

    /// <summary>Records the preview panel's collapsed flag and pauses the two Direct3D 12 surfaces; the media hosts stop by themselves.</summary>
    /// <param name="sender">The preview panel.</param>
    /// <param name="args">The completed transition.</param>
    private void PreviewPanel_CollapsedChanged(object? sender, EventArgs args)
    {
        if (_disposed) return;
        _previewCollapsed = PreviewPanel.IsCollapsed;
        // The section rail takes over the panel's collapsed column, including keyboard focus.
        var moveFocus = _previewCollapsed && XamlRoot is { } root &&
            ReferenceEquals(FocusManager.GetFocusedElement(root), PreviewPanel.FindName("ExpandButton"));
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(AssetPanelRail, _previewCollapsed ? 4 : 5);
        AssetPanelRail.Width = _previewCollapsed ? AssetPaneLayout.StripWidth : AssetPaneLayout.PreviewRailWidth;
        AssetPanelRail.CornerRadius = _previewCollapsed ? new CornerRadius(8) : new CornerRadius(0, 8, 8, 0);
        PreviewPanel.Visibility = _previewCollapsed ? Visibility.Collapsed : Visibility.Visible;
        if (moveFocus)
        {
            (_extraction.IsOpen ? ExtractionRailButton : PreviewRailButton).Focus(FocusState.Programmatic);
        }
        _extraction.UpdateExtractionPanels();
        _paneLayout = _paneLayout.WithPreviewCollapsed(PreviewPanel.IsCollapsed);
        // Expanding restores the width the column had; an undragged column takes the current default instead.
        if (_paneLayoutRestored)
        {
            UpdateTreePlacement();
            if (!_previewCollapsed) ApplyDefaultPreviewWidth();
        }

        if (!_applyingPaneLayout) QueuePaneLayoutSave();
    }

    /// <summary>Records an expanded panel's new width and restarts the debounced save.</summary>
    /// <param name="sender">The tree or preview panel.</param>
    /// <param name="args">The new size; a collapsed panel's strip width is never recorded.</param>
    /// <remarks>
    ///     A width the narrow-window clamp forced is not recorded either: the clamp only acts once the
    ///     gallery column sits at its minimum, so a gallery wider than that means the user dragged. Nor is
    ///     the default preview width this pane applied itself: until a drag moves the preview column more
    ///     than half a DIP from it, the column keeps following the window.
    /// </remarks>
    private void Pane_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_disposed || _applyingPaneLayout || !_paneLayoutRestored) return;
        var width = args.NewSize.Width;
        if (!double.IsFinite(width) || width <= 0) return;
        if (GalleryColumn.ActualWidth <= AssetPaneLayout.GalleryMinWidth + 0.5) return;
        AssetPaneLayout next;
        if (ReferenceEquals(sender, TreePanel))
        {
            if (TreePanel.IsCollapsed || _treeIsOverlay) return;
            next = _paneLayout.WithTreeWidth(width);
        }
        else
        {
            if (PreviewPanel.IsCollapsed)
            {
                return;
            }

            if (!_paneLayout.PreviewWidthChosen && !AssetPaneLayout.IsUserWidth(width, _appliedPreviewWidth))
            {
                return;
            }

            next = _paneLayout.WithChosenPreviewWidth(width);
        }

        if (next.Equals(_paneLayout)) return;
        _paneLayout = next;
        if (_layoutSaveTimer is { } timer)
        {
            timer.Stop();
            timer.Start();
        }
    }

    /// <summary>Flushes the debounced width change once the resize has settled.</summary>
    /// <param name="sender">The save timer.</param>
    /// <param name="args">The tick.</param>
    private void LayoutSaveTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        QueuePaneLayoutSave();
    }

    /// <summary>Queues one serialized write of the current layout unless it already matches the stored one.</summary>
    private void QueuePaneLayoutSave()
    {
        if (_disposed) return;
        QueuePaneLayoutSaveCore();
    }

    /// <summary>Queues the write without the disposal gate, so retirement can flush a pending change.</summary>
    private void QueuePaneLayoutSaveCore()
    {
        if (_layoutStore is not { } store) return;
        var layout = _paneLayout;
        if (layout.Equals(_savedPaneLayout)) return;
        var previous = _layoutSaveWork;
        _layoutSaveWork = SavePaneLayoutAsync(previous, store, layout);
    }

    /// <summary>Writes every layout setting off-thread after the preceding write has settled.</summary>
    /// <param name="previous">The preceding serialized write.</param>
    /// <param name="store">The workflow store.</param>
    /// <param name="layout">The layout captured when the write was queued.</param>
    /// <returns>Completion after this write is attempted; settings failures are logged.</returns>
    /// <remarks>Logging failures propagate to the next queued write or the disposal observer.</remarks>
    private async Task SavePaneLayoutAsync(Task previous, WorkflowSettingsStore store, AssetPaneLayout layout)
    {
        Exception? previousFailure = null;
        try { await previous; }
        catch (Exception failure)
        {
            previousFailure = failure;
        }

        try
        {
            // Retirement flushes these settings after source cancellation, so the write must finish.
            await Task.Run(() =>
            {
                foreach (var (name, value) in layout.ToSettings()) store.Set(name, value);
            }, CancellationToken.None);
            _savedPaneLayout = layout;
        }
        catch (Exception failure)
        {
            PaneLayoutFailed(failure);
        }

        // Attempt this write before reporting a predecessor failure: the log sink can also fail.
        if (previousFailure is not null) PaneLayoutFailed(previousFailure);
    }

    /// <summary>Logs a layout read or write failure the same way a gallery setting failure is logged.</summary>
    /// <param name="failure">The persistence failure.</param>
    private static void PaneLayoutFailed(Exception failure) =>
        Logger.Instance.Warn("[AssetBrowser] Pane layout setting failed: {0}", failure.Message);

    /// <summary>Ctrl+Shift+T while focus is inside the pane: shows or hides the asset tree panel.</summary>
    /// <param name="sender">The accelerator.</param>
    /// <param name="args">The invocation, marked handled.</param>
    private void ToggleTreePane_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_disposed) return;
        ToggleFileTree();
        args.Handled = true;
    }

    private void FileTreeToggle_Click(object sender, RoutedEventArgs args) => ToggleFileTree();

    private void ToggleFileTree()
    {
        if (_disposed) return;
        if (!_treeIsOverlay)
        {
            TreePanel.SetCollapsed(!TreePanel.IsCollapsed);
            return;
        }

        if (_compactFileTree.IsOpen)
        {
            _compactFileTree.Hide();
            return;
        }

        ShowCompactFileTree();
    }

    private void ShowCompactFileTree()
    {
        AssetTreeContent.Width = AssetPaneLayout.DefaultTreeWidth;
        AssetTreeContent.Height = Math.Clamp(AssetColumns.ActualHeight - 85, 160, 700);
        _compactFileTree.ShowAt(FileTreeToggle);
        FileTreeToggle.IsChecked = _compactFileTree.IsOpen;
    }

    private void OnCompactFileTreeClosed(object? sender, object args)
    {
        if (!_disposed && _treeIsOverlay) FileTreeToggle.IsChecked = false;
    }

    private void UpdateTreePlacement()
    {
        if (_updatingTreePlacement || AssetColumns.ActualWidth <= 0) return;
        var treeWidth = _paneLayout.TreeCollapsed ? AssetPaneLayout.StripWidth : _paneLayout.TreeWidth;
        var dockThreshold = AssetPaneLayout.TreeDockThreshold(AssetGalleryView.ViewMode == BrowserViewMode.List,
            PreviewPanel.IsCollapsed, treeWidth);
        var overlay = AssetColumns.ActualWidth < dockThreshold;
        if (_treeIsOverlay == overlay) return;
        _updatingTreePlacement = true;
        try
        {
            _treeIsOverlay = overlay;
            if (overlay)
            {
                FileTreeToggle.IsChecked = false;
                TreePanel.SetCollapsed(true);
                TreePanel.Visibility = Visibility.Collapsed;
                TreeColumn.MinWidth = 0;
                TreeColumn.MaxWidth = 0;
                TreeColumn.Width = new GridLength(0);
                TreeGapColumn.Width = new GridLength(0);
                GalleryCard.BorderThickness = new Thickness(1, 1, 0, 1);
                GalleryCard.CornerRadius = new CornerRadius(8, 0, 0, 8);
                TreePanel.PanelContent = null;
                _compactFileTree.Content = AssetTreeContent;
                return;
            }

            _compactFileTree.Hide();
            _compactFileTree.Content = null;
            AssetTreeContent.ClearValue(WidthProperty);
            AssetTreeContent.ClearValue(HeightProperty);
            TreePanel.PanelContent = AssetTreeContent;
            TreeGapColumn.Width = new GridLength(AssetPaneLayout.ColumnGap);
            GalleryCard.BorderThickness = new Thickness(0, 1, 0, 1);
            GalleryCard.CornerRadius = new CornerRadius(0);
            TreeColumn.MaxWidth = AssetPaneLayout.StripWidth;
            TreeColumn.MinWidth = AssetPaneLayout.StripWidth;
            TreeColumn.Width = new GridLength(AssetPaneLayout.StripWidth);
            TreePanel.Visibility = Visibility.Visible;
            TreePanel.SetCollapsed(_paneLayout.TreeCollapsed);
            FileTreeToggle.IsChecked = !TreePanel.IsCollapsed;
            if (!TreePanel.IsCollapsed)
                TreeColumn.Width = new GridLength(_paneLayout.TreeWidth);
        }
        finally { _updatingTreePlacement = false; }
    }

    /// <summary>Ctrl+Shift+P while focus is inside the pane: shows or hides the preview panel.</summary>
    /// <param name="sender">The accelerator.</param>
    /// <param name="args">The invocation, marked handled.</param>
    private void TogglePreviewPane_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_disposed) return;
        PreviewPanel.SetCollapsed(!PreviewPanel.IsCollapsed);
        args.Handled = true;
    }

    /// <summary>Stops the timer, flushes a pending write, awaits it, then retires the clamp and both panels.</summary>
    /// <returns>Completion after every stage has been attempted.</returns>
    /// <exception cref="AggregateException">One or more stages failed.</exception>
    private async Task DisposePaneLayoutAsync()
    {
        List<Exception> failures = [];
        TreePanel.CollapsedChanged -= TreePanel_CollapsedChanged;
        PreviewPanel.CollapsedChanged -= PreviewPanel_CollapsedChanged;
        TreePanel.SizeChanged -= Pane_SizeChanged;
        PreviewPanel.SizeChanged -= Pane_SizeChanged;
        AssetColumns.SizeChanged -= AssetColumns_SizeChanged;
        AssetGalleryView.ViewModeChanged -= AssetGalleryView_ModeChanged;
        _compactFileTree.Closed -= OnCompactFileTreeClosed;
        _compactFileTree.Hide();
        _compactFileTree.Content = null;
        if (_layoutSaveTimer is { } timer)
        {
            var pending = timer.IsRunning;
            try
            {
                timer.Stop();
                timer.Tick -= LayoutSaveTimer_Tick;
            }
            catch (Exception failure) { failures.Add(failure); }
            if (pending)
            {
                try { QueuePaneLayoutSaveCore(); }
                catch (Exception failure) { failures.Add(failure); }
            }
        }

        try { await _layoutSaveWork; }
        catch (Exception failure) { failures.Add(failure); }
        try { _paneClamp?.Dispose(); _paneClamp = null; }
        catch (Exception failure) { failures.Add(failure); }
        try { TreePanel.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { PreviewPanel.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        if (failures.Count != 0) throw new AggregateException("Asset browser pane layout retirement failed.", failures);
    }
}
