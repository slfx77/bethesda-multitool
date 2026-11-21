using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace BethesdaMultitool;

/// <summary>
///     The band of the content lists (R2-3): the primary text color at PropertyRowBanding.RowBandOpacity (0.05,
///     GUI-CONTRAST-P1's constant), in the theme of the element it is drawn for, not the application's: the app's own
///     theme setting sets RequestedTheme on the content root only, so a band read from Application.Current.Resources
///     would follow the system's theme (white at 5 % over a light pane on a dark system). The colors are those
///     AppColorContrast.TextFillColorPrimary holds (WinUI's #FFFFFF dark, #E4000000 light); under High Contrast the
///     system's text color is read from the resources (the HC dictionary maps it).
/// </summary>
internal static class BandBrushes
{
    private static readonly AccessibilitySettings Accessibility = new();

    /// <summary>
    ///     Paints a band on <paramref name="band" /> now and again whenever it enters the tree or its own theme
    ///     changes (FrameworkElement.Loaded, ActualThemeChanged): what redraws the bands when the app's theme changes
    ///     while rows are shown.
    /// </summary>
    internal static void Paint(Border band)
    {
        ArgumentNullException.ThrowIfNull(band);
        band.Background = For(band);
        band.Loaded += (_, _) => band.Background = For(band);
        band.ActualThemeChanged += (_, _) => band.Background = For(band);
    }

    /// <summary>The same for a panel that carries its band as its own background (a When line, a follow-up).</summary>
    internal static void Paint(Panel line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.Background = For(line);
        line.Loaded += (_, _) => line.Background = For(line);
        line.ActualThemeChanged += (_, _) => line.Background = For(line);
    }

    /// <summary>The band for <paramref name="element" />'s ActualTheme, or the system's under High Contrast.</summary>
    internal static SolidColorBrush For(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (Accessibility.HighContrast &&
            Application.Current.Resources["TextFillColorPrimaryBrush"] is SolidColorBrush system)
        {
            return new SolidColorBrush(system.Color) { Opacity = PropertyRowBanding.RowBandOpacity };
        }

        var color = AppColorContrast.TextFillColorPrimary(
            element.ActualTheme == ElementTheme.Light ? ContrastTheme.Light : ContrastTheme.Dark);
        return new SolidColorBrush(new Windows.UI.Color { A = color.A, R = color.R, G = color.G, B = color.B })
        {
            Opacity = PropertyRowBanding.RowBandOpacity
        };
    }
}
