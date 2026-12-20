using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Orchestration;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Coverage;
using BethesdaMultitool.Core.Recovery;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using HexOffsetInput = Slfx77.Multitool.Core.Documents.Hex.HexOffsetInput;

namespace BethesdaMultitool;

/// <summary>
///     High-performance hex viewer with virtual scrolling.
/// </summary>
public sealed partial class HexViewerControl : UserControl, IDisposable, IAsyncDisposable
{
    private const int BytesPerRow = 16;

    private readonly HexDataManager _dataManager = new();

    // The legend's swatches with the base color of the region each stands for (PaintLegend colors them).
    private readonly List<(Border Swatch, Color BaseColor)> _legendSwatches = [];
    private readonly SessionTaskRunner _loads = new("HexView");

    // The system's colors: a switch into or out of a Windows contrast theme while the app's own theme setting is Light
    // or Dark changes no ActualTheme, so ActualThemeChanged does not report it; ColorValuesChanged does.
    private readonly UISettings _systemColors = new();
    private (string Path, AnalysisResult Result, MemoryMappedViewAccessor Accessor)? _pendingData;
    private (CoverageResult Result, IReadOnlyList<DmpGapRecoveryCandidate>? Candidates)? _pendingCoverage;
    private int _sourceGeneration;
    private long? _pendingOffset;
    private long _currentTopRow;
    private bool _disposed;
    private bool _hasData;
    private double _lastMinimapContainerHeight;
    private HexMinimapRenderer? _minimapRenderer;
    private double _rowHeight;
    private HexRowRenderer? _rowRenderer;
    private HexSearcher? _searcher;
    private long _totalRows;
    private int _visibleRows;

    public HexViewerControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        ActualThemeChanged += OnActualThemeChanged;
        _systemColors.ColorValuesChanged += OnSystemColorsChanged;
        BuildLegend();
        HexDisplayArea.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(HexDisplayArea_PointerWheelChanged),
            true);
        KeyDown += HexViewerControl_KeyDown;
        PreviewKeyDown += HexViewerControl_PreviewKeyDown;
        IsTabStop = true;
        HexTextBlock.KeyDown += TextBlock_KeyDown;
        AsciiTextBlock.KeyDown += TextBlock_KeyDown;
        TextBoxContextMenuHelper.AttachContextMenu(OffsetTextBox);
        TextBoxContextMenuHelper.AttachContextMenu(SearchTextBox);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _systemColors.ColorValuesChanged -= OnSystemColorsChanged;
        try { Clear(); }
        finally
        {
            _loads.Dispose();
            _dataManager.Dispose();
        }
    }

    /// <summary>Cancels and drains metadata preparation at document retirement.</summary>
    public async ValueTask DisposeAsync()
    {
        try { Dispose(); }
        finally { await _loads.CancelAllAndDrainAsync(); }
    }

    private void BuildLegend()
    {
        // The text's size and color are the markup's HexLegendTextStyle: a theme resource, so it follows the theme.
        var textStyle = (Style)Resources["HexLegendTextStyle"];
        foreach (var category in FileTypeColors.LegendCategories)
        {
            var swatch = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(2)
            };
            _legendSwatches.Add((swatch, category.Color));
            var itemPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            itemPanel.Children.Add(swatch);
            itemPanel.Children.Add(new TextBlock { Text = category.Name, Style = textStyle });
            LegendPanel.Children.Add(itemPanel);
        }

        PaintLegend(HexViewTheme.For(this));
    }

    /// <summary>
    ///     Colors the legend's swatches from a palette: each region's band color, and an edge on a swatch whose fill
    ///     is too near the surface to be seen without one (the plain gap).
    /// </summary>
    private void PaintLegend(HexViewPalette palette)
    {
        foreach (var (swatch, baseColor) in _legendSwatches)
        {
            var region = HexViewTheme.ToArgb(baseColor);
            swatch.Background = HexViewTheme.Brush(palette.RegionMark(region));
            swatch.BorderBrush = HexViewTheme.Brush(palette.SwatchEdge);
            swatch.BorderThickness = new Thickness(palette.SwatchNeedsEdge(region) ? 1 : 0);
        }
    }

    /// <summary>
    ///     Hands the palette of this view's own theme (HexViewTheme) to the parts drawn in code: the legend's
    ///     swatches, the hex column's region colors and search match, and the minimap's strip and viewport frame.
    ///     The markup's brushes are theme resources and follow the theme by themselves.
    /// </summary>
    private void ApplyPalette()
    {
        var palette = HexViewTheme.For(this);
        PaintLegend(palette);
        if (_rowRenderer is { } rows) rows.Palette = palette;
        if (_minimapRenderer is { } minimap) minimap.Palette = palette;
    }

    /// <summary>The view's theme changed (the app's setting or High Contrast): the code-drawn parts follow.</summary>
    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        ApplyPalette();
        if (_hasData) RenderAll();
    }

    /// <summary>
    ///     The system's colors changed (a Windows contrast theme turned on or off, or its colors edited): the
    ///     code-drawn parts follow at once. Raised off the UI thread, so the work is queued onto it.
    /// </summary>
    private void OnSystemColorsChanged(UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_disposed) return;
            ApplyPalette();
            if (_hasData) RenderAll();
        });

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _minimapRenderer = new HexMinimapRenderer(MinimapCanvas, ViewportIndicator, MinimapScrollViewer,
            _dataManager.FindRegionForOffset);
        _rowRenderer =
            new HexRowRenderer(OffsetTextBlock, HexTextBlock, AsciiTextBlock, _dataManager.FindRegionForOffset);
        _searcher = new HexSearcher(() => _dataManager.Accessor, () => _dataManager.FileSize);
        ApplyPalette();
        DispatcherQueue.TryEnqueue(() =>
        {
            CalculateRowHeight();
            UpdateVisibleRowCount();
            if (_hasData) RenderAll();
        });
    }

    private void CalculateRowHeight()
    {
        var lineHeight = HexTextBlock.FontSize * 1.2;
        OffsetTextBlock.LineHeight = HexTextBlock.LineHeight = AsciiTextBlock.LineHeight = lineHeight;
        OffsetTextBlock.LineStackingStrategy = HexTextBlock.LineStackingStrategy =
            AsciiTextBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _rowHeight = lineHeight;
    }

    private void HexDisplayArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 1)
        {
            UpdateVisibleRowCount();
            if (_hasData)
            {
                RenderVisibleRows();
                UpdateMinimapViewport();
                UpdatePositionIndicator();
            }
        }
    }

    private void UpdateVisibleRowCount()
    {
        if (_rowHeight <= 0) CalculateRowHeight();
        _visibleRows = HexDisplayArea.ActualHeight - 8 > 0
            ? Math.Max(1, (int)Math.Floor((HexDisplayArea.ActualHeight - 8) / _rowHeight))
            : 30;
        VirtualScrollBar.Maximum = Math.Max(0, _totalRows - _visibleRows);
    }

    /// <summary>Unloads the current file and resets the view to an empty state.</summary>
    public void Clear()
    {
        _sourceGeneration++;
        _pendingCoverage = null;
        _loads.CancelAll();
        _pendingData = null;
        _pendingOffset = null;
        _dataManager.Clear();
        _hasData = false;
        _currentTopRow = _totalRows = 0;
        OffsetTextBox.Text = "";
        OffsetErrorText.Visibility = Visibility.Collapsed;
        OffsetTextBox.IsEnabled = GoToOffsetButton.IsEnabled = false;
        ClearSearchResults();
        _rowRenderer?.Clear();
        MinimapCanvas.Children.Clear();
        ViewportIndicator.Visibility = Visibility.Collapsed;
        VirtualScrollBar.Maximum = VirtualScrollBar.Value = 0;
        UpdatePositionIndicator();
    }

    internal void ShowSourceByte(long offset)
    {
        if (_rowRenderer is { } rows && offset >= 0 && offset < _dataManager.FileSize)
        {
            rows.HighlightStart = offset;
            rows.HighlightEnd = offset + 1;
            NavigateToOffset(offset);
        }
    }

    /// <summary>Scrolls the view so the row containing the given file offset is visible.</summary>
    public void NavigateToOffset(long offset)
    {
        if (_pendingData is not null)
        {
            _pendingOffset = offset;
            _ = EnsureDataLoadedAsync(); // The retained runner observes failures and disposal drains it.
            return;
        }
        if (_dataManager.FileSize == 0 || _totalRows == 0) return;
        var targetRow = Math.Clamp(offset / BytesPerRow, 0, Math.Max(0, _totalRows - _visibleRows));
        _currentTopRow = targetRow;
        VirtualScrollBar.Value = targetRow;
        RenderVisibleRows();
        UpdateMinimapViewport();
    }

    /// <summary>Loads a file (opening its own accessor) and renders it in the hex view.</summary>
    public void LoadData(string filePath, AnalysisResult analysisResult)
    {
        Clear();
        _dataManager.Load(filePath, analysisResult);
        InitializeAfterLoad();
    }

    /// <summary>
    ///     Loads data using an externally-owned accessor (not disposed by this control).
    /// </summary>
    public void LoadData(string filePath, AnalysisResult analysisResult, MemoryMappedViewAccessor accessor)
    {
        Clear();
        _dataManager.Load(filePath, analysisResult, accessor);
        InitializeAfterLoad();
    }

    /// <summary>
    ///     Async version that offloads region building to a background thread.
    /// </summary>
    public async Task LoadDataAsync(string filePath, AnalysisResult analysisResult,
        MemoryMappedViewAccessor accessor)
    {
        Clear();
        var generation = _sourceGeneration;
        if (await _dataManager.LoadAsync(filePath, analysisResult, accessor) &&
            !_disposed && generation == _sourceGeneration)
            InitializeAfterLoad();
    }

    /// <summary>Retains the current source without building its raw-region index until requested.</summary>
    /// <param name="filePath">The selected mapped file.</param>
    /// <param name="analysisResult">Completed record descriptors, retained until demand or clear.</param>
    /// <param name="accessor">Borrowed mapping; document clear precedes its retirement.</param>
    internal void DeferData(string filePath, AnalysisResult analysisResult, MemoryMappedViewAccessor accessor)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Clear();
        _pendingData = (filePath, analysisResult, accessor);
    }

    /// <summary>Prepares a deferred source once; source replacement cancels and invalidates its publication.</summary>
    /// <returns>The observed metadata load, or a completed task when nothing is deferred.</returns>
    internal Task EnsureDataLoadedAsync()
    {
        if (_disposed || _pendingData is not { } pending) return Task.CompletedTask;
        var generation = _sourceGeneration;
        return _loads.RunExclusiveAsync("raw-" + generation, async token =>
        {
            var elapsed = Stopwatch.StartNew();
            var loaded = await _dataManager.LoadAsync(pending.Path, pending.Result, pending.Accessor, token);
            token.ThrowIfCancellationRequested();
            if (!loaded || _disposed || generation != _sourceGeneration) return;
            _pendingData = null;
            if (_pendingCoverage is { } coverage)
            {
                _pendingCoverage = null;
                await _dataManager.AddCoverageGapRegionsAsync(coverage.Result, coverage.Candidates);
                token.ThrowIfCancellationRequested();
                if (_disposed || generation != _sourceGeneration) return;
            }
            InitializeAfterLoad();
            if (_pendingOffset is { } offset)
            {
                _pendingOffset = null;
                NavigateToOffset(offset);
            }
            Logger.Instance.Info("[Raw view] {0} metadata prepared on demand in {1:F1} ms",
                Path.GetFileName(pending.Path), elapsed.Elapsed.TotalMilliseconds);
        });
    }

    /// <summary>
    ///     Adds classified gap regions from coverage analysis and refreshes the minimap.
    /// </summary>
    public void AddCoverageGapRegions(
        CoverageResult coverage,
        IReadOnlyList<DmpGapRecoveryCandidate>? recoverableCandidates = null)
    {
        _dataManager.AddCoverageGapRegions(coverage, recoverableCandidates);
        RefreshMinimap();
    }

    /// <summary>
    ///     Async version that offloads gap region building to a background thread.
    /// </summary>
    public async Task AddCoverageGapRegionsAsync(
        CoverageResult coverage,
        IReadOnlyList<DmpGapRecoveryCandidate>? recoverableCandidates = null)
    {
        if (_pendingData is not null)
        {
            _pendingCoverage = (coverage, recoverableCandidates);
            return;
        }

        var generation = _sourceGeneration;
        await _dataManager.AddCoverageGapRegionsAsync(coverage, recoverableCandidates);
        if (!_disposed && generation == _sourceGeneration) RefreshMinimap();
    }

    /// <summary>
    ///     Re-renders the minimap and viewport indicator.
    /// </summary>
    public void RefreshMinimap()
    {
        RenderMinimap();
        UpdateMinimapViewport();
    }

    private void InitializeAfterLoad()
    {
        _hasData = true;
        _totalRows = (_dataManager.FileSize + BytesPerRow - 1) / BytesPerRow;
        _currentTopRow = 0;
        if (_rowHeight <= 0) CalculateRowHeight();
        UpdateVisibleRowCount();
        VirtualScrollBar.Minimum = 0;
        VirtualScrollBar.Value = 0;
        OffsetTextBox.IsEnabled = GoToOffsetButton.IsEnabled = _totalRows > 0;
        RenderAll();
        DispatcherQueue.TryEnqueue(UpdateMinimapViewport);
    }

    private void VirtualScrollBar_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        _currentTopRow = (long)e.NewValue;
        RenderVisibleRows();
        UpdateMinimapViewport();
        UpdatePositionIndicator();
    }

    private void UpdatePositionIndicator()
    {
        var offset = _currentTopRow * BytesPerRow;
        var endOffset = Math.Min(offset + _visibleRows * BytesPerRow, _dataManager.FileSize);
        RuntimeLocalization.SetText(PositionIndicator, "RawHex_PositionRange", offset, endOffset);
        PreviousPageButton.IsEnabled = _currentTopRow > 0;
        NextPageButton.IsEnabled = _currentTopRow < Math.Max(0, _totalRows - _visibleRows);
    }

    private void RenderAll()
    {
        RenderVisibleRows();
        RenderMinimap();
        UpdateMinimapViewport();
        UpdatePositionIndicator();
    }

    private void RenderVisibleRows()
    {
        if (_dataManager.FileSize == 0 || _rowRenderer == null) return;
        var endRow = Math.Min(_currentTopRow + _visibleRows, _totalRows);
        var startOffset = _currentTopRow * BytesPerRow;
        var bytesToRead = (int)(Math.Min(endRow * BytesPerRow, _dataManager.FileSize) - startOffset);
        if (bytesToRead <= 0)
        {
            _rowRenderer.Clear();
            return;
        }

        var buffer = new byte[bytesToRead];
        _dataManager.ReadBytes(startOffset, buffer);
        _rowRenderer.RenderRows(buffer, _currentTopRow, endRow, startOffset, _dataManager.FileSize);
    }

    private void ScrollByRows(long delta) => ScrollToRow(_currentTopRow + delta);

    private void ScrollToRow(long row)
    {
        var newVal = Math.Clamp(row, 0, (long)VirtualScrollBar.Maximum);
        if (newVal != _currentTopRow)
        {
            _currentTopRow = newVal;
            VirtualScrollBar.Value = newVal;
            RenderVisibleRows();
            UpdateMinimapViewport();
            UpdatePositionIndicator();
        }
    }

    #region Input Handling

    private void HexDisplayArea_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(HexDisplayArea).Properties;
        if (properties.IsHorizontalMouseWheel || e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift)) return;

        var rows = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control) ? 10 : 1;
        ScrollByRows(properties.MouseWheelDelta > 0 ? -rows : rows);
        e.Handled = true;
    }

    private void HexViewerControl_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var isCtrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        if (isCtrl && e.Key == VirtualKey.F)
        {
            SearchTextBox.Focus(FocusState.Programmatic);
            SearchTextBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.F3)
        {
            if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down))
                FindPrevious();
            else FindNext();
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.Escape &&
            (ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), SearchTextBox) ||
             SearchResultsText.Text.Length > 0))
        {
            ClearSearchResults();
            RenderVisibleRows();
            Focus(FocusState.Programmatic);
            e.Handled = true;
            return;
        }

        if (e.Key is VirtualKey.PageUp or VirtualKey.PageDown or VirtualKey.Home or VirtualKey.End or VirtualKey.Up
            or VirtualKey.Down)
            HexViewerControl_KeyDown(sender, e);
    }

    private void HexViewerControl_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;

        switch (e.Key)
        {
            case VirtualKey.PageUp: ScrollByRows(-_visibleRows); break;
            case VirtualKey.PageDown: ScrollByRows(_visibleRows); break;
            case VirtualKey.Home: ScrollToRow(0); break;
            case VirtualKey.End: ScrollToRow(Math.Max(0, _totalRows - _visibleRows)); break;
            case VirtualKey.Up: ScrollByRows(-1); break;
            case VirtualKey.Down: ScrollByRows(1); break;
            default: return;
        }

        e.Handled = true;
    }

    private void PreviousPageButton_Click(object sender, RoutedEventArgs e) => ScrollByRows(-_visibleRows);

    private void NextPageButton_Click(object sender, RoutedEventArgs e) => ScrollByRows(_visibleRows);

    private void OffsetTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        GoToEnteredOffset();
        e.Handled = true;
    }

    private void GoToOffsetButton_Click(object sender, RoutedEventArgs e) => GoToEnteredOffset();

    private void GoToEnteredOffset()
    {
        if (!HexOffsetInput.TryParse(OffsetTextBox.Text, _dataManager.FileSize, out var offset))
        {
            RuntimeLocalization.SetText(OffsetErrorText, "RawHex_InvalidOffset", _dataManager.FileSize);
            OffsetErrorText.Visibility = Visibility.Visible;
            return;
        }

        OffsetErrorText.Visibility = Visibility.Collapsed;
        NavigateToOffset(offset);
    }

    private void CopyHexMenuItem_Click(object _sender, RoutedEventArgs _e)
    {
        CopySelectedText(HexTextBlock);
    }

    private void CopyAsciiMenuItem_Click(object _sender, RoutedEventArgs _e)
    {
        CopySelectedText(AsciiTextBlock);
    }

    private static void TextBlock_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.C &&
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down) &&
            sender is TextBlock tb)
        {
            e.Handled = true;
            CopySelectedText(tb);
        }
    }

    private static void CopySelectedText(TextBlock tb)
    {
        var text = tb.SelectedText;
        if (!string.IsNullOrEmpty(text))
            ClipboardHelper.CopyText(tb.Name.Contains("Ascii") ? text.Replace("\n", "").Replace("\r", "") : text);
    }

    #endregion

    #region Minimap

    private void MinimapContainer_SizeChanged(object _sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Height - _lastMinimapContainerHeight) > 1)
        {
            _lastMinimapContainerHeight = e.NewSize.Height;
            if (_hasData) RenderAll();
        }
    }

    private void MinimapZoomSlider_ValueChanged(object _sender, RangeBaseValueChangedEventArgs e)
    {
        if (_minimapRenderer != null)
        {
            _minimapRenderer.Zoom = e.NewValue;
            if (_hasData) RenderAll();
        }
    }

    private void RenderMinimap()
    {
        _minimapRenderer?.Render(_dataManager.FileSize, MinimapContainer.ActualWidth - 8,
            MinimapContainer.ActualHeight - 8);
    }

    private void UpdateMinimapViewport()
    {
        _minimapRenderer?.UpdateViewport(_dataManager.FileSize, _totalRows,
            _currentTopRow, _visibleRows, BytesPerRow);
    }

    private void Minimap_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var y = e.GetCurrentPoint(MinimapCanvas).Position.Y;
        _minimapRenderer?.HandlePointerPressed(e, y);
        NavigateToMinimapPosition(y);
    }

    private void Minimap_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_minimapRenderer?.IsDragging == true)
            NavigateToMinimapPosition(e.GetCurrentPoint(MinimapCanvas).Position.Y);
    }

    private void Minimap_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _minimapRenderer?.HandlePointerReleased(e);
    }

    private void NavigateToMinimapPosition(double y)
    {
        var row = _minimapRenderer?.GetRowFromPositionWithOffset(y, _totalRows, _visibleRows);
        if (row.HasValue)
        {
            _currentTopRow = row.Value;
            VirtualScrollBar.Value = row.Value;
            RenderVisibleRows();
            UpdateMinimapViewport();
        }
    }

    #endregion

    #region Search

    private void ClearSearchResults()
    {
        _searcher?.Clear();
        SearchResultsText.Text = "";
        if (_rowRenderer != null)
        {
            _rowRenderer.HighlightStart = -1;
            _rowRenderer.HighlightEnd = -1;
        }
    }

    private void SearchTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            var isShift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(CoreVirtualKeyStates.Down);
            if (isShift) FindPrevious();
            else PerformSearch();
            e.Handled = true;
        }
    }

    private void SearchPrevButton_Click(object _sender, RoutedEventArgs _e)
    {
        FindPrevious();
    }

    private void SearchNextButton_Click(object _sender, RoutedEventArgs _e)
    {
        FindNext();
    }

    private void SearchButton_Click(object _sender, RoutedEventArgs _e)
    {
        PerformSearch();
    }

    private void PerformSearch()
    {
        if (_searcher == null) return;
        ClearSearchResults();
        var result = _searcher.Search(SearchTextBox.Text, SearchModeHex.IsChecked == true,
            SearchCaseSensitive.IsChecked == true);
        SearchResultsText.Text = result.IsInvalidHex ? "Invalid hex" : _searcher.GetResultsText();
        if (result.HasResults && result.MatchOffset.HasValue) NavigateToSearchResult(result.MatchOffset.Value);
        else RenderVisibleRows();
    }

    private void FindNext()
    {
        if (_searcher == null) return;
        if (_searcher.SearchResults.Count == 0 && _searcher.LastSearchPattern != null)
        {
            PerformSearch();
            return;
        }

        var offset = _searcher.FindNext();
        if (offset.HasValue)
        {
            SearchResultsText.Text = _searcher.GetResultsText();
            NavigateToSearchResult(offset.Value);
        }
    }

    private void FindPrevious()
    {
        if (_searcher == null) return;
        if (_searcher.SearchResults.Count == 0 && _searcher.LastSearchPattern != null)
        {
            PerformSearch();
            return;
        }

        var offset = _searcher.FindPrevious();
        if (offset.HasValue)
        {
            SearchResultsText.Text = _searcher.GetResultsText();
            NavigateToSearchResult(offset.Value);
        }
    }

    private void NavigateToSearchResult(long offset)
    {
        if (_rowRenderer != null && _searcher?.LastSearchPattern != null)
        {
            _rowRenderer.HighlightStart = offset;
            _rowRenderer.HighlightEnd = offset + _searcher.LastSearchPattern.Length;
        }

        NavigateToOffset(offset);
    }

    #endregion
}
