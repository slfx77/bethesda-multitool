using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using FontWeights = Microsoft.UI.Text.FontWeights;

namespace BethesdaMultitool;

public sealed partial class DialogueViewsControl
{
    /// <summary>Draws only the bounded, observed table profile; the status explicitly retains styling limits.</summary>
    private FrameworkElement CreateTableView(DialogueViewNode node, DialogueViewTable table,
        DialogueViewBounds bounds, double scale, DialogueViewDocument document, bool originalColors)
    {
        var width = bounds.Width * scale;
        var height = bounds.Height * scale;
        var canvas = new Canvas { Width = width, Height = height, Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) } };
        AddTableText(canvas, table.Caption, table.CaptionStyle, table, new DialogueViewBounds(0, 0, bounds.Width, table.CaptionHeight), scale, originalColors);
        foreach (var placement in table.PlaceCells(bounds.Width))
        {
            var cell = table.Cells[placement.Index];
            AddTableText(canvas, cell.Text, cell.Style, table, placement.Bounds, scale, originalColors);
        }
        var view = new ScrollViewer
        {
            Content = canvas, Width = width, Height = height, IsTabStop = true,
            HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        AutomationProperties.SetAutomationId(view, "DialogueViews.Node." + node.Id);
        var accessibleName = string.Concat(DialogueViewStyledText.Read(table.Caption, table.StyledText).Select(run => run.Text));
        if (string.IsNullOrWhiteSpace(accessibleName))
        {
            accessibleName = string.IsNullOrWhiteSpace(node.ToolTip) ? node.Id : node.ToolTip;
        }
        AutomationProperties.SetName(view, accessibleName);
        ToolTipService.SetToolTip(view, node.ToolTip);
        // Keep navigation outside the authored table layout. The menu works with right-click / Shift+F10.
        if (node.FormIds.Count != 0)
        {
            var revision = _listRevision;
            var references = new MenuFlyout();
            foreach (var formId in node.FormIds)
            {
                var reference = new MenuFlyoutItem { Text = $"{formId:X8}" };
                AutomationProperties.SetAutomationId(reference, $"DialogueViews.Reference.{node.Id}.{formId:X8}");
                reference.Click += (_, _) =>
                {
                    if (revision == _listRevision && IsLoaded && ReferenceEquals(CurrentDocument, document))
                    {
                        ReferenceRequested?.Invoke(this, formId);
                    }
                };
                references.Items.Add(reference);
            }
            view.ContextFlyout = references;
        }
        return view;
    }

    /// <summary>Uses source colors and simple non-executable styled runs, without guessed legacy formatting flags.</summary>
    private static void AddTableText(Canvas canvas, string rawText, DialogueViewTextStyle style,
        DialogueViewTable table, DialogueViewBounds bounds, double scale, bool originalColors)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            FontSize = Math.Clamp(table.Font.Size * scale, 1, 35791),
            TextAlignment = style.Alignment switch { 1 => TextAlignment.Center, 2 => TextAlignment.Right, _ => TextAlignment.Left },
            VerticalAlignment = style.LineAlignment switch { 1 => VerticalAlignment.Center, 2 => VerticalAlignment.Bottom, _ => VerticalAlignment.Top }
        };
        if (originalColors && style.Foreground is { } foreground) { text.Foreground = SourceBrush(foreground); }
        SetTextRuns(text, rawText, table.StyledText, table.Font.Name, table.Font.Bold, table.Font.Italic,
            table.Font.Underline, table.Font.Strikeout);
        var width = bounds.Width * scale;
        var height = bounds.Height * scale;
        var area = new Grid { Width = width, Height = height, Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) } };
        if (originalColors && style.Background is { } background) { area.Background = SourceBrush(background); }
        area.Children.Add(text);
        Canvas.SetLeft(area, bounds.X * scale);
        Canvas.SetTop(area, bounds.Y * scale);
        canvas.Children.Add(area);
    }

    /// <summary>Preserves legacy caller text while source-backed labels use only the bounded typography subset.</summary>
    /// <param name="text">The current document's new native label.</param>
    /// <param name="label">Optional source-bound label metadata.</param>
    /// <param name="fallback">The existing positional model's text when no label metadata was supplied.</param>
    private static void SetLabelText(TextBlock text, DialogueViewLabelText? label, string fallback)
    {
        if (label is null) { text.Text = fallback; return; }
        SetTextRuns(text, label.Text, label.StyledText, label.FontFamily, label.Bold, label.Italic,
            label.Underline, label.Strikeout);
    }

    /// <summary>Shares inert native run creation without sharing or changing table size, units or alignment.</summary>
    /// <param name="text">The new native text element receiving the source runs.</param>
    /// <param name="rawText">Literal source text.</param>
    /// <param name="styledText">Whether the existing balanced b/i/u parser is enabled.</param>
    /// <param name="fontFamily">A requested family name; empty preserves the inherited family.</param>
    /// <param name="bold">The explicit font's bold flag, combined with individual runs.</param>
    /// <param name="italic">The explicit font's italic flag, combined with individual runs.</param>
    /// <param name="underline">The explicit font's underline flag, combined with individual runs.</param>
    /// <param name="strikeout">The independent explicit strikeout flag.</param>
    private static void SetTextRuns(TextBlock text, string rawText, bool styledText, string fontFamily,
        bool bold, bool italic, bool underline, bool strikeout)
    {
        if (fontFamily.Length != 0) { text.FontFamily = new FontFamily(fontFamily); }
        foreach (var run in DialogueViewStyledText.Read(rawText, styledText))
        {
            text.Inlines.Add(new Run
            {
                Text = run.Text, FontWeight = run.Bold || bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = run.Italic || italic ? FontStyle.Italic : FontStyle.Normal,
                TextDecorations = (run.Underline || underline ? TextDecorations.Underline : TextDecorations.None) |
                                  (strikeout ? TextDecorations.Strikethrough : TextDecorations.None)
            });
        }
    }

    private static SolidColorBrush SourceBrush(uint argb) => new(Color.FromArgb((byte)(argb >> 24),
        (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
}
