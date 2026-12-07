using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace BethesdaMultitool;

/// <summary>
///     The raw hex view's palette (HexViewPalette) for an element, and its colors as WinUI values. The palette is
///     the one of the element's own ActualTheme, never the application's: the app's theme setting sets RequestedTheme
///     on the content root only, so the application's theme is the system's (BandBrushes reads its band the same
///     way). Under High Contrast it is built from the system's window, window text and hotlight colors.
/// </summary>
internal static class HexViewTheme
{
    private static readonly AccessibilitySettings Accessibility = new();

    /// <summary>No fill: fully transparent. What a part is filled with where its palette states no fill.</summary>
    internal static ArgbColor NoFill => default;

    /// <summary>The palette for <paramref name="element" />'s theme, or the system's under High Contrast.</summary>
    /// <param name="element">An element of the hex view.</param>
    internal static HexViewPalette For(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (Accessibility.HighContrast
            && SystemColor("SystemColorWindowColor") is { } window
            && SystemColor("SystemColorWindowTextColor") is { } windowText
            && SystemColor("SystemColorHotlightColor") is { } hotlight)
        {
            return HexViewPalette.ForSystemColors(window, windowText, hotlight);
        }

        return HexViewPalette.For(
            element.ActualTheme == ElementTheme.Light ? ContrastTheme.Light : ContrastTheme.Dark);
    }

    /// <summary>A brush of a palette color.</summary>
    internal static SolidColorBrush Brush(ArgbColor color) => new(ToColor(color));

    /// <summary>A palette color as a WinUI color.</summary>
    internal static Color ToColor(ArgbColor color) => Color.FromArgb(color.A, color.R, color.G, color.B);

    /// <summary>A WinUI color (a region's base color) as the palette reads it.</summary>
    internal static ArgbColor ToArgb(Color color) => new(color.A, color.R, color.G, color.B);

    private static ArgbColor? SystemColor(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) && value is Color color
            ? ToArgb(color)
            : null;
}
