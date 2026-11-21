using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace BethesdaMultitool;

/// <summary>
///     The Records and Dialogue trees' row icon (QUEST-DIALOGUE-UI R2-4): Visible for a row with a glyph
///     (EsmBrowserNode.IconGlyph, the Records tree's categories), Collapsed for a row without one, so its icon column
///     and margin take no room and the name starts at the row's indent.
/// </summary>
public sealed class TreeRowGlyphVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
