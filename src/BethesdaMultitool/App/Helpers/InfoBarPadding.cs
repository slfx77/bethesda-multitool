using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     Evens the space above and below a message-only InfoBar. With only a message, the WinUI template lays its
///     InfoBarPanel out vertically with VerticalOrientationPadding 0,14,0,18 (WinUI 2.3.6 generic.xaml), so the text
///     sits 4 pixels nearer the top edge than the bottom one and the bar grows past its 48-pixel minimum. The template
///     reads that padding with StaticResource, so a resource override in the bar's Resources does not reach it; the
///     panel's own property is set once the template is applied instead. Shared's SourceContextRow (SH-1) carries the
///     same rule, so this helper goes when Explore adopts it.
/// </summary>
internal static class InfoBarPadding
{
    private static readonly Thickness EvenVertical = new(0, 14, 0, 14);

    /// <summary>
    ///     Sets 14 pixels above and below the message from the bar's first load on; the panel exists while the bar
    ///     is closed too.
    /// </summary>
    /// <param name="bar">The InfoBar.</param>
    internal static void MakeEven(InfoBar bar)
    {
        bar.Loaded += static (sender, _) =>
        {
            var loaded = (InfoBar)sender;
            loaded.ApplyTemplate();
            if (FindPanel(loaded) is { } panel)
            {
                panel.VerticalOrientationPadding = EvenVertical;
            }
        };
    }

    /// <summary>The first InfoBarPanel under the bar, or null before its template is applied.</summary>
    /// <param name="root">The bar.</param>
    /// <returns>The panel, or null.</returns>
    private static InfoBarPanel? FindPanel(DependencyObject root)
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is InfoBarPanel panel)
            {
                return panel;
            }

            for (var child = VisualTreeHelper.GetChildrenCount(current) - 1; child >= 0; child--)
            {
                pending.Push(VisualTreeHelper.GetChild(current, child));
            }
        }

        return null;
    }
}
