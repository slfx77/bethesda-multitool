using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Localization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool;

/// <summary>
///     Builds the legend panel UI for the world map, with toggleable category entries.
/// </summary>
internal static class WorldMapLegendBuilder
{
    internal static void Populate(
        StackPanel panel,
        HashSet<PlacedObjectCategory> hiddenCategories,
        Action invalidateCanvas,
        Action<PlacedObjectCategory>? onCategoryToggled = null,
        bool morrowind = false)
    {
        panel.Children.Clear();
        var grayBorder = new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(255, 100, 100, 100));
        var grayFill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(40, 128, 128, 128));
        var graySwatchBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(255, 100, 100, 100));
        var whiteBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Colors.White);
        var dimTextBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(128, 255, 255, 255));

        foreach (var category in Enum.GetValues<PlacedObjectCategory>())
        {
            var locationSquare = morrowind && category == PlacedObjectCategory.MapMarker;
            var color = locationSquare ? WorldMapDrawingHelper.MorrowindLocationColor
                : WorldMapColors.GetCategoryColor(category);
            var colorBorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
            var colorFillBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                Color.FromArgb(60, color.R, color.G, color.B));
            var colorSwatchBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
            var cornerRadius = category == PlacedObjectCategory.MapMarker ? 5 : 2;

            var swatch = new Border
            {
                Width = 10, Height = 10,
                CornerRadius = new CornerRadius(locationSquare ? 0 : cornerRadius),
                BorderThickness = new Thickness(locationSquare ? 1 : 0)
            };
            void SetSwatch(Microsoft.UI.Xaml.Media.SolidColorBrush brush)
            {
                if (locationSquare) swatch.BorderBrush = brush;
                else swatch.Background = brush;
            }
            SetSwatch(colorSwatchBrush);
            var label = new TextBlock
            {
                Text = WorldMapColors.GetCategoryDisplayName(category),
                FontSize = 10, Foreground = whiteBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            content.Children.Add(swatch);
            content.Children.Add(label);
            if (locationSquare)
            {
                RuntimeLocalization.InheritContext(label, panel);
                RuntimeLocalization.SetText(label, "WorldMap_Locations.Text");
            }

            var item = new Border
            {
                Child = content, BorderBrush = colorBorderBrush, Background = colorFillBrush,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var enabled = !hiddenCategories.Contains(category);
            var capturedCategory = category;

            // Reflect the persisted hidden state in the initial visuals so the legend stays
            // in sync with external toggles (e.g. the toolbar Map markers checkbox).
            if (!enabled)
            {
                item.BorderBrush = grayBorder;
                item.Background = grayFill;
                SetSwatch(graySwatchBrush);
                label.Foreground = dimTextBrush;
            }

            item.PointerPressed += (_, args) => args.Handled = true;
            item.PointerReleased += (_, args) =>
            {
                args.Handled = true;
                enabled = !enabled;
                if (enabled)
                {
                    hiddenCategories.Remove(capturedCategory);
                    item.BorderBrush = colorBorderBrush;
                    item.Background = colorFillBrush;
                    SetSwatch(colorSwatchBrush);
                    label.Foreground = whiteBrush;
                }
                else
                {
                    hiddenCategories.Add(capturedCategory);
                    item.BorderBrush = grayBorder;
                    item.Background = grayFill;
                    SetSwatch(graySwatchBrush);
                    label.Foreground = dimTextBrush;
                }

                invalidateCanvas();
                onCategoryToggled?.Invoke(capturedCategory);
            };

            panel.Children.Add(item);
        }
    }
}
