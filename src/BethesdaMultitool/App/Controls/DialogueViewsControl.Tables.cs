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
        DialogueViewBounds bounds, double scale, DialogueViewDocument document)
    {
        var width = bounds.Width * scale;
        var height = bounds.Height * scale;
        var canvas = new Canvas { Width = width, Height = height, Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) } };
        AddTableText(canvas, table.Caption, table.CaptionStyle, table, new DialogueViewBounds(0, 0, bounds.Width, table.CaptionHeight), scale);
        foreach (var placement in table.PlaceCells(bounds.Width))
        {
            var cell = table.Cells[placement.Index];
            AddTableText(canvas, cell.Text, cell.Style, table, placement.Bounds, scale);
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
            var generation = _generation;
            var references = new MenuFlyout();
            foreach (var formId in node.FormIds)
            {
                var reference = new MenuFlyoutItem { Text = $"{formId:X8}" };
                AutomationProperties.SetAutomationId(reference, $"DialogueViews.Reference.{node.Id}.{formId:X8}");
                reference.Click += (_, _) =>
                {
                    if (generation == _generation && ReferenceEquals(_documents.SelectedItem, document))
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
        DialogueViewTable table, DialogueViewBounds bounds, double scale)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
            FontSize = Math.Clamp(table.Font.Size * scale, 1, 35791),
            TextAlignment = style.Alignment switch { 1 => TextAlignment.Center, 2 => TextAlignment.Right, _ => TextAlignment.Left },
            VerticalAlignment = style.LineAlignment switch { 1 => VerticalAlignment.Center, 2 => VerticalAlignment.Bottom, _ => VerticalAlignment.Top }
        };
        if (table.Font.Name.Length != 0) { text.FontFamily = new FontFamily(table.Font.Name); }
        if (style.Foreground is { } foreground) { text.Foreground = SourceBrush(foreground); }
        foreach (var run in DialogueViewStyledText.Read(rawText, table.StyledText))
        {
            text.Inlines.Add(new Run
            {
                Text = run.Text, FontWeight = run.Bold || table.Font.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = run.Italic || table.Font.Italic ? FontStyle.Italic : FontStyle.Normal,
                TextDecorations = (run.Underline || table.Font.Underline ? TextDecorations.Underline : TextDecorations.None) |
                                  (table.Font.Strikeout ? TextDecorations.Strikethrough : TextDecorations.None)
            });
        }
        var width = bounds.Width * scale;
        var height = bounds.Height * scale;
        var area = new Grid { Width = width, Height = height, Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) } };
        if (style.Background is { } background) { area.Background = SourceBrush(background); }
        area.Children.Add(text);
        Canvas.SetLeft(area, bounds.X * scale);
        Canvas.SetTop(area, bounds.Y * scale);
        canvas.Children.Add(area);
    }

    private static SolidColorBrush SourceBrush(uint argb) => new(Color.FromArgb((byte)(argb >> 24),
        (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
}
