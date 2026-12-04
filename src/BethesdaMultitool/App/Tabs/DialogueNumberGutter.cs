using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace BethesdaMultitool;

/// <summary>The live width of the current transcript's number labels, including their fixed 8-DIP gap.</summary>
internal sealed class DialogueNumberGutter : IValueConverter
{
    private readonly ColumnDefinition _measured = new() { Width = new GridLength(0) };

    internal void Resize(double width) => _measured.Width = new GridLength(width);

    internal ColumnDefinition Column()
    {
        var column = new ColumnDefinition();
        BindingOperations.SetBinding(column, ColumnDefinition.WidthProperty, WidthBinding());
        return column;
    }

    internal void Indent(FrameworkElement element, Thickness original)
    {
        var binding = WidthBinding();
        binding.Converter = this;
        binding.ConverterParameter = original;
        element.SetBinding(FrameworkElement.MarginProperty, binding);
    }

    private Binding WidthBinding() => new() { Source = _measured, Path = new PropertyPath(nameof(ColumnDefinition.Width)),
        Mode = BindingMode.OneWay };

    object IValueConverter.Convert(object value, Type targetType, object parameter, string language)
    {
        var margin = (Thickness)parameter;
        return new Thickness(margin.Left + ((GridLength)value).Value, margin.Top, margin.Right, margin.Bottom);
    }

    object IValueConverter.ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();

    /// <summary>The width samples and the visible label use the same font, scale, alignment and trailing space.</summary>
    internal static TextBlock Label(string text)
    {
        var label = DialogueTreeRenderer.Body(text);
        label.Style = DialogueTreeRenderer.TextStyle("AppSecondaryBodyTextStyle");
        label.TextWrapping = TextWrapping.NoWrap;
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.VerticalAlignment = VerticalAlignment.Top;
        label.Margin = new Thickness(0, 0, 8, 0);
        AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
        return label;
    }
}
