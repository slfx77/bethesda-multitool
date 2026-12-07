using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Layouts;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>
///     The Layouts sub tab of Explore, Data (see the XAML): the list of what the loaded records offer
///     (<see cref="LayoutCatalog" />: Daggerfall's books today), its search, and the chosen entry's pages, drawn by
///     <see cref="LayoutPageHost" />. A collaborator of <see cref="SingleFileTab" />, which hands it the records and
///     Explore's browse source, shows the tab while <see cref="HasEntries" /> is true, opens a record's entry through
///     <see cref="Show" /> and keeps the navigation history. Use on the UI thread.
///     <para>
///         A new kind of layout needs nothing here: it is a provider in Core (<see cref="ILayoutProvider" />).
///     </para>
/// </summary>
public sealed partial class LayoutsView : UserControl
{
    private readonly LayoutPageHost _pages;
    private LayoutCatalog _catalog = LayoutCatalog.Empty;
    private IReadOnlyList<LayoutEntry> _rows = [];
    private bool _settingRows;

    /// <summary>Creates the view with nothing to show.</summary>
    public LayoutsView()
    {
        InitializeComponent();
        _pages = new LayoutPageHost(PagePicture, PageNumberText, StatusText, PreviousButton, NextButton);
        PagePicture.SetLocalization(MainWindow.Instance!.Localization);
        RuntimeLocalization.Set(PagePicture, AutomationProperties.NameProperty, "Layouts_PagePicture");
        Loaded += LayoutsView_Loaded;
    }

    /// <summary>
    ///     Raised before the user's choice of another row replaces the entry shown, while <see cref="Current" /> still
    ///     names the entry and page being left, so the owner can record them in its history. Not raised by
    ///     <see cref="Show" />, by the first entry the tab shows on its own, or by a page turn.
    /// </summary>
    internal event EventHandler? EntryChanging;

    /// <summary>Whether the loaded records offer anything to lay out: what puts the tab in the strip.</summary>
    internal bool HasEntries => _catalog.Offers;

    /// <summary>The entry shown and its page, or null when no entry is shown.</summary>
    internal (LayoutEntry Entry, int Page)? Current => _pages.Entry is { } entry ? (entry, _pages.Page) : null;

    /// <summary>Takes Explore's browse source, which the pages are read from, or none while it is replaced.</summary>
    /// <param name="snapshot">The source, or null.</param>
    internal void SetSource(BrowserSnapshot? snapshot) => _pages.SetSource(snapshot);

    /// <summary>
    ///     Lists what the given records offer; the same records again change nothing. Other records, or none, empty
    ///     the search box and the page area first.
    /// </summary>
    /// <param name="records">The loaded records, or null when none are loaded.</param>
    internal void SetRecords(RecordCollection? records)
    {
        if (ReferenceEquals(records, _catalog.Records))
        {
            return;
        }

        _catalog = LayoutCatalog.For(records);
        _pages.Clear();
        ShowHeading(null);
        SearchBox.Text = string.Empty;
        ShowRows(_catalog.Entries);
    }

    /// <summary>The entry a record opens, or null when the record has no layout.</summary>
    /// <param name="formId">The record's FormID.</param>
    /// <returns>The record's entry, or null.</returns>
    internal LayoutEntry? Find(uint formId) => _catalog.Find(formId);

    /// <summary>
    ///     Shows a page of an entry and selects its row, clearing a search that hides the row. An entry the loaded
    ///     records do not list changes nothing.
    /// </summary>
    /// <param name="entry">The entry: a record's (<see cref="Find" />) or a history location's.</param>
    /// <param name="page">The page, from zero.</param>
    internal void Show(LayoutEntry entry, int page)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_catalog.Find(entry.FormId) is not { } listed || listed != entry)
        {
            return;
        }

        ShowHeading(listed);
        _pages.Show(_catalog, listed, page);
        if (!_rows.Contains(listed))
        {
            SearchBox.Text = string.Empty;
            ShowRows(_catalog.Entries);
        }
        else
        {
            SelectRow(listed);
        }

        EntryList.ScrollIntoView(listed);
    }

    /// <summary>
    ///     A tab opened with no entry chosen shows the first row, so the page area is never empty beside a list.
    /// </summary>
    private void LayoutsView_Loaded(object sender, RoutedEventArgs e)
    {
        if (_pages.Entry is null && _rows.Count > 0)
        {
            Show(_rows[0], 0);
        }
        else if (EntryList.SelectedItem is { } selected)
        {
            EntryList.ScrollIntoView(selected);
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        ShowRows(_catalog.Search(SearchBox.Text));

    private void EntryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingRows || EntryList.SelectedItem is not LayoutEntry entry || entry == _pages.Entry)
        {
            return;
        }

        if (_pages.Entry is not null)
        {
            EntryChanging?.Invoke(this, EventArgs.Empty);
        }

        ShowHeading(entry);
        _pages.Show(_catalog, entry, 0);
    }

    private void PreviousButton_Click(object sender, RoutedEventArgs e) => _pages.TurnPage(-1);

    private void NextButton_Click(object sender, RoutedEventArgs e) => _pages.TurnPage(1);

    /// <summary>Replaces the rows and keeps the shown entry selected when it is among them, raising no choice.</summary>
    private void ShowRows(IReadOnlyList<LayoutEntry> rows)
    {
        _settingRows = true;
        try
        {
            _rows = rows;
            EntryList.ItemsSource = rows;
            EntryList.SelectedItem = _pages.Entry is { } shown && rows.Contains(shown) ? shown : null;
        }
        finally
        {
            _settingRows = false;
        }
    }

    private void SelectRow(LayoutEntry entry)
    {
        _settingRows = true;
        try
        {
            EntryList.SelectedItem = entry;
        }
        finally
        {
            _settingRows = false;
        }
    }

    private void ShowHeading(LayoutEntry? entry)
    {
        TitleText.Text = entry?.Title ?? string.Empty;
        DetailText.Text = entry?.Detail ?? string.Empty;
        DetailText.Visibility = entry?.Detail is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
