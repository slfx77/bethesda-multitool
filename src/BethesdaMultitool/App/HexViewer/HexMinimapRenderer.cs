using BethesdaMultitool.Core.Ui;
using Windows.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace BethesdaMultitool;

/// <summary>
///     Minimap rendering and interaction logic for HexViewerControl.
///     Extracted to reduce complexity of the main control.
/// </summary>
internal sealed class HexMinimapRenderer(
    Canvas canvas,
    Border viewportIndicator,
    ScrollViewer scrollViewer,
    Func<long, FileRegion?> findRegion)
{
    private readonly Canvas _canvas = canvas;
    private readonly Func<long, FileRegion?> _findRegion = findRegion;

    // The palette's band color for each region base color drawn so far. Emptied when the palette changes.
    private readonly Dictionary<Color, Color> _markColors = new();
    private readonly ScrollViewer _scrollViewer = scrollViewer;
    private readonly Border _viewportIndicator = viewportIndicator;
    private double _dragOffset;
    private HexViewPalette _palette = HexViewPalette.Dark;

    public double Zoom { get; set; } = 1.0;

    /// <summary>
    ///     The palette the strip and the viewport frame are drawn in (the view's theme). The next
    ///     <see cref="Render" /> uses it; the control renders again after it sets one.
    /// </summary>
    public HexViewPalette Palette
    {
        get => _palette;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _palette = value;
            _markColors.Clear();
        }
    }

    public bool IsDragging { get; private set; }

    /// <summary>
    ///     Gets whether the initial click was on the viewport indicator itself.
    /// </summary>
    public bool IsDraggingFromIndicator { get; private set; }

    /// <summary>
    ///     Draws the full-file color strip onto the minimap canvas, one band per contiguous region color, each in the
    ///     palette's band color for it.
    /// </summary>
    public void Render(long fileSize, double containerWidth, double containerHeight)
    {
        _canvas.Children.Clear();
        _canvas.Children.Add(_viewportIndicator);
        PaintViewport();

        if (fileSize == 0)
        {
            _viewportIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        if (containerWidth <= 0 || containerHeight <= 0) return;

        var canvasWidth = Math.Max(20, containerWidth);
        var canvasHeight = Math.Max(containerHeight, containerHeight * Zoom);
        _canvas.Width = canvasWidth;
        _canvas.Height = canvasHeight;

        var bg = new Rectangle
        {
            Width = canvasWidth,
            Height = canvasHeight,
            Fill = HexViewTheme.Brush(_palette.Colors.Track)
        };
        _canvas.Children.Insert(0, bg);

        Color? currentColor = null;
        double currentStartY = 0;
        // Bytes no region covers are drawn as a plain gap is: the palette's track.
        var defaultColor = HexViewTheme.ToColor(HexViewPalette.GapBase);

        for (double y = 0; y < canvasHeight; y++)
        {
            var fileOffset = (long)(y / canvasHeight * fileSize);
            var region = _findRegion(fileOffset);
            var color = region?.Color ?? defaultColor;

            if (currentColor == null)
            {
                currentColor = color;
                currentStartY = y;
                continue;
            }

            if (color != currentColor.Value)
            {
                AddRect(canvasWidth, currentStartY, y - currentStartY, currentColor.Value);
                currentColor = color;
                currentStartY = y;
            }
        }

        if (currentColor != null) AddRect(canvasWidth, currentStartY, canvasHeight - currentStartY, currentColor.Value);

        _canvas.Children.Remove(_viewportIndicator);
        _canvas.Children.Add(_viewportIndicator);
    }

    private void AddRect(double width, double top, double height, Color color)
    {
        var rect = new Rectangle
        {
            Width = width,
            Height = Math.Max(1, height),
            Fill = new SolidColorBrush(MarkColor(color))
        };
        Canvas.SetTop(rect, top);
        Canvas.SetLeft(rect, 0);
        _canvas.Children.Insert(_canvas.Children.Count - 1, rect);
    }

    /// <summary>The palette's band color for a region's base color.</summary>
    private Color MarkColor(Color baseColor)
    {
        if (!_markColors.TryGetValue(baseColor, out var mark))
        {
            mark = HexViewTheme.ToColor(_palette.RegionMark(HexViewTheme.ToArgb(baseColor)));
            _markColors[baseColor] = mark;
        }

        return mark;
    }

    /// <summary>
    ///     Colors the viewport frame from the palette: its outer line, the inner line (the indicator's child) and
    ///     the fill, which High Contrast leaves out.
    /// </summary>
    private void PaintViewport()
    {
        _viewportIndicator.BorderBrush = HexViewTheme.Brush(_palette.ViewportEdge);
        _viewportIndicator.Background = HexViewTheme.Brush(_palette.Colors.ViewportFill ?? HexViewTheme.NoFill);
        if (_viewportIndicator.Child is Border inner)
        {
            inner.BorderBrush = HexViewTheme.Brush(_palette.ViewportInnerEdge);
        }
    }

    /// <summary>Repositions and resizes the viewport indicator to reflect the currently visible row range.</summary>
    public void UpdateViewport(
        long fileSize,
        long totalRows,
        long currentTopRow,
        int visibleRows,
        int bytesPerRow)
    {
        if (fileSize == 0 || totalRows == 0)
        {
            _viewportIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        var canvasHeight = _canvas.Height;
        var canvasWidth = _canvas.Width;
        if (double.IsNaN(canvasHeight) || canvasHeight <= 0) return;

        var viewStartOffset = currentTopRow * bytesPerRow;
        var viewEndOffset = Math.Min((currentTopRow + visibleRows) * bytesPerRow, fileSize);
        var viewCenterFraction = ((double)viewStartOffset / fileSize + (double)viewEndOffset / fileSize) / 2;
        var viewHeightFraction = (double)(viewEndOffset - viewStartOffset) / fileSize;

        var minimapHeight = Math.Max(12, viewHeightFraction * canvasHeight);
        // Canvas may be too small if control hasn't been laid out yet (e.g. inside unrendered tab)
        if (canvasHeight < minimapHeight) return;
        var minimapTop = viewCenterFraction * canvasHeight - minimapHeight / 2;
        minimapTop = Math.Clamp(minimapTop, 0, canvasHeight - minimapHeight);

        _viewportIndicator.Width = Math.Max(10, canvasWidth - 4);
        _viewportIndicator.Height = minimapHeight;
        Canvas.SetLeft(_viewportIndicator, 2);
        Canvas.SetTop(_viewportIndicator, minimapTop);
        _viewportIndicator.Visibility = Visibility.Visible;

        if (Zoom > 1)
        {
            var viewportHeight = _scrollViewer.ViewportHeight;
            if (viewportHeight > 0 && viewportHeight < canvasHeight)
            {
                var targetY = Math.Clamp(
                    minimapTop + minimapHeight / 2 - viewportHeight / 2,
                    0,
                    canvasHeight - viewportHeight);
                _scrollViewer.ChangeView(null, targetY, null, true);
            }
        }
    }

    /// <summary>Maps a vertical minimap position to the top row that centers the viewport there.</summary>
    public long? GetRowFromPosition(double y, long totalRows, int visibleRows)
    {
        var canvasHeight = _canvas.Height;
        if (canvasHeight <= 0 || totalRows == 0) return null;

        var fraction = Math.Clamp(y / canvasHeight, 0, 1);
        var targetRow = (long)(fraction * totalRows) - visibleRows / 2;
        return Math.Clamp(targetRow, 0, Math.Max(0, totalRows - visibleRows));
    }

    /// <summary>
    ///     Gets the row from a position, applying drag offset if dragging from indicator.
    /// </summary>
    public long? GetRowFromPositionWithOffset(double y, long totalRows, int visibleRows)
    {
        if (IsDraggingFromIndicator) y -= _dragOffset;

        return GetRowFromPosition(y, totalRows, visibleRows);
    }

    /// <summary>
    ///     Handle pointer pressed - determines if clicking on indicator or snapping to position.
    /// </summary>
    public void HandlePointerPressed(PointerRoutedEventArgs e, double clickY)
    {
        IsDragging = true;
        _canvas.CapturePointer(e.Pointer);

        // Check if click is within the viewport indicator bounds
        var indicatorTop = Canvas.GetTop(_viewportIndicator);
        var indicatorHeight = _viewportIndicator.Height;

        if (clickY >= indicatorTop && clickY <= indicatorTop + indicatorHeight)
        {
            // Clicked on indicator - enable relative dragging
            IsDraggingFromIndicator = true;
            _dragOffset = clickY - (indicatorTop + indicatorHeight / 2);
        }
        else
        {
            // Clicked outside indicator - snap center to click position
            IsDraggingFromIndicator = false;
            _dragOffset = 0;
        }
    }

    /// <summary>Ends a minimap drag and releases the pointer capture.</summary>
    public void HandlePointerReleased(PointerRoutedEventArgs e)
    {
        IsDragging = false;
        IsDraggingFromIndicator = false;
        _dragOffset = 0;
        _canvas.ReleasePointerCapture(e.Pointer);
    }
}
