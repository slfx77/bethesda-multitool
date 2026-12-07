using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The controls above a long list of the record panel (a list of more rows than one page,
///     <see cref="PropertyListPaging" />): a filter box, Previous, Next and the range line ("101 to 200 of 1,000"), in
///     one line. PropertyPanelBuilder puts <see cref="View" /> in the list's first grid row and hands in the action
///     that draws the page's rows again; the controls themselves stay in place, so the box keeps the text being typed
///     and a pressed button keeps the keyboard focus. Every decision (which rows, which page, what the line says) is
///     PropertyListPaging's, tested without a window; this class only shows it. Built-in controls with their default
///     styles, so they follow the panel's theme and High Contrast.
/// </summary>
internal sealed class PropertyListPager
{
    private readonly PropertyListPaging _paging;
    private readonly Action _showPage;
    private readonly TextBox _filter;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly TextBlock _range;

    /// <summary>The controls of one list.</summary>
    /// <param name="paging">The list's pages and filter.</param>
    /// <param name="listName">The list's name ("Locations"): each control's accessible name ends with it.</param>
    /// <param name="showPage">Draws the rows of the page <paramref name="paging" /> now shows.</param>
    internal PropertyListPager(PropertyListPaging paging, string listName, Action showPage)
    {
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(showPage);
        _paging = paging;
        _showPage = showPage;

        _filter = new TextBox
        {
            PlaceholderText = Strings.Get("PropertyPanel_ListFilter"),
            IsSpellCheckEnabled = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_filter, Strings.GetFormat("PropertyPanel_ListFilterName", listName));
        AutomationProperties.SetAutomationId(_filter, "Records.List.Filter");
        _filter.TextChanged += (_, _) => Show(_paging.SetFilter(_filter.Text));

        _previous = PageButton("PropertyPanel_ListPrevious", "PropertyPanel_ListPreviousName", listName,
            "Records.List.Previous");
        _previous.Click += (_, _) => Show(_paging.GoPrevious());
        _next = PageButton("PropertyPanel_ListNext", "PropertyPanel_ListNextName", listName, "Records.List.Next");
        _next.Click += (_, _) => Show(_paging.GoNext());

        _range = new TextBlock
        {
            Style = (Style)Application.Current.Resources["AppSecondaryBodyTextStyle"],
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(_range, "Records.List.Range");
        AutomationProperties.SetLiveSetting(_range, AutomationLiveSetting.Polite);

        // The box takes the room the buttons and the line leave, between 120 and 280 epx; the rest follow it.
        var line = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 4, 4, 6) };
        line.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
            MinWidth = 120,
            MaxWidth = 280
        });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        FrameworkElement[] controls = [_filter, _previous, _next, _range];
        for (var column = 0; column < controls.Length; column++)
        {
            Grid.SetColumn(controls[column], column);
            line.Children.Add(controls[column]);
        }

        View = line;
        ShowState();
    }

    /// <summary>The line of controls, for the list's first grid row.</summary>
    internal FrameworkElement View { get; }

    /// <summary>A Previous or Next button: its word as content, "Previous page of {list}" as its name.</summary>
    private static Button PageButton(string contentKey, string nameKey, string listName, string automationId)
    {
        var button = new Button { Content = Strings.Get(contentKey), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, Strings.GetFormat(nameKey, listName));
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    /// <summary>
    ///     After a change of the page or the filter: the rows are drawn again, the controls show the new state, and a
    ///     screen reader is told the new range (the line is a polite live region).
    /// </summary>
    private void Show(bool changed)
    {
        if (!changed)
        {
            return;
        }

        _showPage();
        ShowState();
        FrameworkElementAutomationPeer.FromElement(_range)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    ///     The range line and which of Previous and Next can be pressed. A button that turns off while it holds the
    ///     focus (Next on reaching the last page, Previous on reaching the first) hands the focus to the other one, so
    ///     the keyboard stays on the paging controls.
    /// </summary>
    private void ShowState()
    {
        _range.Text = _paging.RangeText(Strings.Display);
        var previousFocused = _previous.FocusState != FocusState.Unfocused;
        var nextFocused = _next.FocusState != FocusState.Unfocused;
        _previous.IsEnabled = _paging.CanGoPrevious;
        _next.IsEnabled = _paging.CanGoNext;
        if (previousFocused && !_previous.IsEnabled && _next.IsEnabled)
        {
            _ = _next.Focus(FocusState.Programmatic);
        }
        else if (nextFocused && !_next.IsEnabled && _previous.IsEnabled)
        {
            _ = _previous.Focus(FocusState.Programmatic);
        }
    }
}
