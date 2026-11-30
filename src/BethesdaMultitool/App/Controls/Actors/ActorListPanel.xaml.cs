using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace BethesdaMultitool;

/// <summary>
///     The actor list card of every game's Actors view (see the XAML). It owns no actors: the view hands it rows and the
///     count line, and hears the search text and the selection through <see cref="SearchChanged" /> and
///     <see cref="SelectionChanged" />.
/// </summary>
public sealed partial class ActorListPanel : UserControl
{
    private bool _replacingRows;

    /// <summary>Creates the card.</summary>
    public ActorListPanel()
    {
        InitializeComponent();
    }

    /// <summary>Raised when the search text changes.</summary>
    internal event EventHandler? SearchChanged;

    /// <summary>Raised when the user selects a row (not while <see cref="ShowRows" /> replaces them).</summary>
    internal event EventHandler? SelectionChanged;

    /// <summary>The search box's text.</summary>
    internal string SearchText => SearchBox.Text;

    /// <summary>The selected row's item, or null.</summary>
    internal object? SelectedItem => RowList.SelectedItem;

    /// <summary>The command that collapses the card, for the view's panel collapse controller.</summary>
    internal ButtonBase CollapseButton => CollapsePanelButton;

    /// <summary>Shows rows, selects one of them (or none) and sets the count line, raising no selection event.</summary>
    /// <param name="rows">The rows, handed over in one assignment, one object per row (see ClassicActorRow).</param>
    /// <param name="selected">The row to select, or null.</param>
    /// <param name="countText">The count line.</param>
    internal void ShowRows(IReadOnlyList<object> rows, object? selected, string countText)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _replacingRows = true;
        try
        {
            RowList.ItemsSource = rows;
            RowList.SelectedItem = selected;
        }
        finally
        {
            _replacingRows = false;
        }

        CountText.Text = countText;
    }

    /// <summary>Empties the list, the search box and the count line.</summary>
    internal void Clear()
    {
        _replacingRows = true;
        try
        {
            RowList.ItemsSource = null;
            SearchBox.Text = string.Empty;
        }
        finally
        {
            _replacingRows = false;
        }

        CountText.Text = string.Empty;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_replacingRows)
        {
            SearchChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RowList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_replacingRows)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
