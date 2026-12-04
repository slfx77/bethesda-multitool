using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace BethesdaMultitool;

/// <summary>Shares the widest ordinary row label among the open triggers in one mission panel.</summary>
internal sealed class TriggerLabelColumns
{
    private readonly Dictionary<Grid, double> _open = [];

    internal void SetVisible(Grid details, bool visible)
    {
        if (visible)
        {
            var width = 0d;
            foreach (var label in details.Children.OfType<TextBlock>())
            {
                // AddNameValueSubItem puts the label, including its right padding, in columns 1 and 2.
                if (Grid.GetColumn(label) == 1 && Grid.GetColumnSpan(label) == 2)
                {
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    width = Math.Max(width, label.DesiredSize.Width);
                }
            }

            _open[details] = width;
        }
        else
        {
            _open.Remove(details);
        }

        var shared = _open.Values.DefaultIfEmpty().Max();
        foreach (var grid in _open.Keys)
        {
            grid.ColumnDefinitions[1].Width = new GridLength(shared);
            grid.ColumnDefinitions[2].Width = new GridLength(0);
        }
    }
}
