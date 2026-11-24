using BethesdaMultitool.Core.EsmView;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     The swatch of a color value in the record panel (WEATHER-PRES-1): a 16 epx square whose inside is filled with
///     the value's stored red, green and blue (<see cref="RgbSwatch" />), opaque and unconverted, to the right of the
///     value's text. Its edge is two 1 epx rings, black outside and white inside, so one of them stands out on every
///     surface of the panel in the dark and the light theme alike: the black ring on a light fill, the white ring on a
///     dark one (the figures are in WEATHER-PRES-1's PACKAGE.md). The value's text states the numbers, so the swatch
///     adds no information of its own. UI Automation sees an image named by the three numbers (the panel's
///     RgbSwatch.AccessibleNameKey text); the mouse gets the same text as a tooltip. It takes no focus: it is not
///     interactive.
/// </summary>
internal sealed class PropertyColorSwatch : Grid
{
    private const double Size = 16;

    // Fixed colors, not theme brushes: a brush read in code follows the system's theme rather than the panel's
    // (LIGHT-THEME-FIX), and black outside white works on both themes' fills.
    private const byte OuterRing = 0;
    private const byte InnerRing = 255;

    /// <summary>Creates the swatch of <paramref name="color" />, named <paramref name="accessibleName" />.</summary>
    internal PropertyColorSwatch(RgbSwatch color, string accessibleName)
    {
        Width = Size;
        Height = Size;
        CornerRadius = new CornerRadius(2);
        BorderThickness = new Thickness(1);
        BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, OuterRing, OuterRing, OuterRing));
        Children.Add(new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(1),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, InnerRing, InnerRing, InnerRing)),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B))
        });
        AutomationProperties.SetName(this, accessibleName);
        ToolTipService.SetToolTip(this, accessibleName);
    }

    /// <summary>An image peer, so UI Automation reads the swatch's name (a Grid gets no peer of its own).</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PropertyColorSwatchAutomationPeer(this);
}

/// <summary>The swatch's peer: an image, named by AutomationProperties.Name (the swatch's three numbers).</summary>
internal sealed class PropertyColorSwatchAutomationPeer(PropertyColorSwatch owner)
    : FrameworkElementAutomationPeer(owner)
{
    /// <summary>The invariant class name UI Automation reads.</summary>
    protected override string GetClassNameCore() => nameof(PropertyColorSwatch);

    /// <summary>An image: a picture of a value, not a control to act on.</summary>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    /// <summary>In the control view, where a reader walking the panel meets it.</summary>
    protected override bool IsControlElementCore() => true;

    /// <summary>In the content view: the swatch shows a stored value.</summary>
    protected override bool IsContentElementCore() => true;
}
