using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Ui;
using Windows.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     Handles rendering of hex data rows for the HexViewerControl.
/// </summary>
internal sealed class HexRowRenderer(
    TextBlock offsetTextBlock,
    TextBlock hexTextBlock,
    TextBlock asciiTextBlock,
    Func<long, FileRegion?> findRegion)
{
    private const int BytesPerRow = 16;

    private readonly TextBlock _asciiTextBlock = asciiTextBlock;

    // Brush cache to avoid repeated allocations during rendering: one per region base color, in the palette's
    // text color for it. Emptied when the palette changes.
    private readonly Dictionary<Color, SolidColorBrush> _brushCache = new();
    private readonly Func<long, FileRegion?> _findRegion = findRegion;
    private readonly TextBlock _hexTextBlock = hexTextBlock;
    private readonly TextBlock _offsetTextBlock = offsetTextBlock;
    private SolidColorBrush? _highlightBrush;
    private HexViewPalette _palette = HexViewPalette.Dark;

    /// <summary>
    ///     The palette the region colors and the search match are drawn in (the view's theme). The rows drawn next
    ///     use it; the control draws the visible rows again after it sets one.
    /// </summary>
    public HexViewPalette Palette
    {
        get => _palette;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _palette = value;
            _brushCache.Clear();
            _highlightBrush = null;
        }
    }

    // Highlight range for current search result
    public long HighlightStart { get; set; } = -1;
    public long HighlightEnd { get; set; } = -1;

    /// <summary>Empties the offset, hex, and ASCII text columns.</summary>
    public void Clear()
    {
        _offsetTextBlock.Text = "";
        _hexTextBlock.Inlines.Clear();
        _asciiTextBlock.Text = "";
    }

    /// <summary>Renders the offset, region-colored hex bytes, and ASCII columns for the given row range.</summary>
    public void RenderRows(byte[] buffer, long startRow, long endRow, long startOffset, long fileSize)
    {
        Clear();

        var offsetBuilder = new StringBuilder();
        var asciiBuilder = new StringBuilder();

        for (var row = startRow; row < endRow; row++)
        {
            var rowOffset = row * BytesPerRow;
            var bufferOffset = (int)(rowOffset - startOffset);
            var rowBytes = (int)Math.Min(BytesPerRow, fileSize - rowOffset);
            if (rowBytes <= 0) break;

            // Offset column
            offsetBuilder.Append(CultureInfo.InvariantCulture, $"{rowOffset:X8}");
            if (row < endRow - 1) offsetBuilder.Append('\n');

            // Hex bytes with per-byte coloring
            RenderHexRow(buffer, bufferOffset, rowOffset, rowBytes);

            // ASCII column
            RenderAsciiRow(asciiBuilder, buffer, bufferOffset, rowBytes);

            // Newline (except for last row)
            if (row < endRow - 1)
            {
                _hexTextBlock.Inlines.Add(new Run { Text = "\n" });
                asciiBuilder.Append('\n');
            }
        }

        _offsetTextBlock.Text = offsetBuilder.ToString();
        _asciiTextBlock.Text = asciiBuilder.ToString();
    }

    private void RenderHexRow(byte[] buffer, int bufferOffset, long rowOffset, int rowBytes)
    {
        // Find region for start of row (single lookup instead of per-byte)
        var currentRegion = _findRegion(rowOffset);
        var currentBrush = GetRegionBrush(currentRegion);
        var hexBuilder = new StringBuilder();

        for (var i = 0; i < BytesPerRow; i++)
        {
            if (i < rowBytes && bufferOffset + i < buffer.Length)
            {
                var byteOffset = rowOffset + i;
                var b = buffer[bufferOffset + i];

                // Check if this byte is within the highlight range (search result)
                var isHighlighted = HighlightStart >= 0 && byteOffset >= HighlightStart && byteOffset < HighlightEnd;

                // Check if we've crossed into a new region (only check when not highlighted)
                if (!isHighlighted && currentRegion != null && byteOffset >= currentRegion.End)
                {
                    // Flush accumulated hex text with current brush
                    if (hexBuilder.Length > 0)
                    {
                        AddRun(hexBuilder.ToString(), currentBrush);
                        hexBuilder.Clear();
                    }

                    // Find new region
                    currentRegion = _findRegion(byteOffset);
                    currentBrush = GetRegionBrush(currentRegion);
                }

                // If highlighted, flush and use highlight brush
                if (isHighlighted)
                {
                    if (hexBuilder.Length > 0)
                    {
                        AddRun(hexBuilder.ToString(), currentBrush);
                        hexBuilder.Clear();
                    }

                    AddRun($"{b:X2} ", GetHighlightBrush());
                }
                else
                {
                    hexBuilder.Append($"{b:X2} ");
                }
            }
            else
            {
                // Flush current run before adding padding
                if (hexBuilder.Length > 0)
                {
                    AddRun(hexBuilder.ToString(), currentBrush);
                    hexBuilder.Clear();
                }

                AddRun("   ", null);
            }
        }

        // Flush any remaining hex text
        if (hexBuilder.Length > 0)
        {
            AddRun(hexBuilder.ToString(), currentBrush);
        }
    }

    /// <summary>
    ///     Adds a run to the hex column. Without a brush the run takes the column's own foreground, the theme
    ///     resource the markup sets (HexByteForegroundBrush): the plain byte color, the system's under High Contrast.
    /// </summary>
    private void AddRun(string text, SolidColorBrush? foreground)
    {
        var run = new Run { Text = text };
        if (foreground != null)
        {
            run.Foreground = foreground;
        }

        _hexTextBlock.Inlines.Add(run);
    }

    /// <summary>The palette's text color for a region's base color; none where no region colors the byte.</summary>
    private SolidColorBrush? GetRegionBrush(FileRegion? region)
    {
        if (region == null || !_palette.Colors.TintsText)
        {
            return null;
        }

        if (!_brushCache.TryGetValue(region.Color, out var brush))
        {
            brush = HexViewTheme.Brush(_palette.RegionText(HexViewTheme.ToArgb(region.Color)));
            _brushCache[region.Color] = brush;
        }

        return brush;
    }

    private SolidColorBrush GetHighlightBrush() => _highlightBrush ??= HexViewTheme.Brush(_palette.HighlightText);

    private static void RenderAsciiRow(StringBuilder asciiBuilder, byte[] buffer, int bufferOffset, int rowBytes)
    {
        for (var i = 0; i < rowBytes && bufferOffset + i < buffer.Length; i++)
        {
            var b = buffer[bufferOffset + i];
            asciiBuilder.Append(b is >= 32 and < 127 ? (char)b : '.');
        }
    }
}
