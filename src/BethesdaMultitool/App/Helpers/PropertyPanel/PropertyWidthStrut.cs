using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace BethesdaMultitool;

/// <summary>
///     Holds its grid column at the width of a text it measures and never draws (WEATHER-ALIGN-1). The record panel
///     puts one in a swatched value's text column, holding the widest text a value of the row's kind can have
///     (EsmPropertyEntry.WidestValue): the column is then that wide on every line, whatever the line's own numbers, and
///     the swatch in the column after it sits at one place down the list. Where the column has less room than the text
///     (a narrow panel), the strut asks for the room it has (PropertyValueSlot.Width) and the value wraps in it, as
///     before. A value wider than the strut's text (a face whose digits differ from the measured ones) widens only its
///     own line's column, as at the base: it never wraps earlier than there.
///     <para>
///         The text is a TextBlock child built by the panel in the value's own style and padding, so it is measured in
///         the tree, with what the value inherits: the same face for the same language, the text scale (Settings,
///         Accessibility, Text size: a change measures it again) and the display's layout rounding. It is measured with
///         unbounded room (one line, its natural width), arranged in an empty rectangle and transparent, so it never
///         shows; it takes no pointer or selection, and UI Automation sees it only in the raw view, so a reader meets
///         the value's own text once. The strut asks for no height: the row is as tall as its value.
///     </para>
/// </summary>
internal sealed class PropertyWidthStrut : Panel
{
    private readonly TextBlock _text;

    /// <summary>A strut as wide as <paramref name="text" /> (the value's style; made invisible here).</summary>
    internal PropertyWidthStrut(TextBlock text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        text.Opacity = 0;
        text.IsHitTestVisible = false;
        text.IsTextSelectionEnabled = false;
        text.TextWrapping = TextWrapping.NoWrap;
        AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);
        IsHitTestVisible = false;
        Children.Add(text);
    }

    /// <summary>The text's natural width, no wider than the column's room; no height.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        _text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(PropertyValueSlot.Width(availableSize.Width, _text.DesiredSize.Width), 0);
    }

    /// <summary>The text in an empty rectangle: it holds the width and draws nothing.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        _text.Arrange(new Rect(0, 0, 0, 0));
        return finalSize;
    }
}
