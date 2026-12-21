using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Layouts;
using Slfx77.Multitool.WinUI.Layout;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>Shows the authored menus of the Fallout terminal records in the current source.</summary>
internal sealed class FalloutTerminalLayoutsView : IDisposable
{
    private const string TerminalKind = "fallout-terminal";
    private readonly LocalizationController _localization;
    private readonly Action<uint> _openRecord;
    private readonly TextBox _search = new();
    private readonly ListView _list = new();
    private readonly TextBlock _title = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _document = new() { Spacing = 12 };
    private readonly StackPanel _inspector = new() { Spacing = 8 };
    private readonly Dictionary<uint, (LayoutEntry Entry, TerminalRecord Record)> _terminals = [];
    private RecordCollection? _records;
    private LayoutEntry[] _entries = [];
    private (LayoutEntry Entry, int Page)? _current;
    private bool _settingSelection;

    internal FalloutTerminalLayoutsView(LocalizationController localization, Action<uint> openRecord)
    {
        _localization = localization;
        _openRecord = openRecord;
        var styles = Application.Current.Resources;
        Workspace = BrowserWorkspace.CreateExploreWorkspace();
        Workspace.Initialize(localization, "TerminalLayouts_BrowserTitle", "TerminalLayouts_InspectorTitle", "TerminalLayouts");
        _list.ItemTemplate = (DataTemplate)styles["ExploreLayoutEntryTemplate"];
        _list.ItemContainerStyle = (Style)styles["ExploreLayoutEntryItemStyle"];
        _title.Style = (Style)styles["ExploreSectionHeadingStyle"];
        Workspace.BrowserHeader = _search;
        Workspace.BrowserContent = _list;
        Workspace.PreviewHeader = _title;
        Workspace.PreviewContent = new ScrollViewer
        {
            Content = new Border { Style = (Style)styles["ExploreStageStyle"], Child = _document }
        };
        Workspace.InspectorContent = new ScrollViewer { Content = _inspector };
        AutomationProperties.SetAutomationId(_search, "Layouts.Search");
        AutomationProperties.SetAutomationId(_list, "Layouts.List");
        _localization.Bind(_search, TextBox.PlaceholderTextProperty, "TerminalLayouts_Search");
        _localization.Bind(_search, AutomationProperties.NameProperty, "TerminalLayouts_Search");
        _search.TextChanged += OnSearchChanged;
        _list.SelectionChanged += OnEntrySelected;
    }

    internal BrowserWorkspace Workspace { get; }
    internal bool HasEntries => _entries.Length != 0;
    internal (LayoutEntry Entry, int Page)? Current => _current;
    internal event EventHandler? EntryChanging;

    internal static bool CanShow(RecordCollection? records) =>
        records is { Game: BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas, Terminals.Count: > 0 };

    internal void SetRecords(RecordCollection? records)
    {
        if (ReferenceEquals(_records, records))
        {
            return;
        }

        _records = records;
        _terminals.Clear();
        _current = null;
        _title.Text = string.Empty;
        _document.Children.Clear();
        _inspector.Children.Clear();
        if (CanShow(records))
        {
            foreach (var terminal in records!.Terminals)
            {
                var key = terminal.FormId.ToString("X8", CultureInfo.InvariantCulture);
                var title = terminal.FullName?.Trim();
                var detail = terminal.EditorId?.Trim();
                var entry = new LayoutEntry(TerminalKind, key, string.IsNullOrEmpty(title) ? key : title, detail, key);
                _terminals.TryAdd(terminal.FormId, (entry, terminal));
            }
        }

        _entries = _terminals.Values.Select(row => row.Entry)
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal).ToArray();
        _search.Text = string.Empty;
        SetVisibleEntries();
        if (_entries.FirstOrDefault() is { } first)
        {
            Show(first, 0);
        }
    }

    internal LayoutEntry? FindForRecord(uint formId) =>
        _terminals.TryGetValue(formId, out var row) ? row.Entry : null;

    internal void RefreshLocalization()
    {
        if (_current is { } selected)
        {
            Show(selected.Entry, selected.Page);
        }
    }

    internal bool Show(LayoutEntry entry, int page)
    {
        if (entry.Kind != TerminalKind
            || !uint.TryParse(entry.RecordId, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var formId)
            || !_terminals.TryGetValue(formId, out var row) || row.Entry != entry)
        {
            return false;
        }

        page = Math.Clamp(page, 0, row.Record.MenuItems.Count);
        _current = (row.Entry, page);
        if (_list.ItemsSource is LayoutEntry[] visible && !visible.Contains(row.Entry))
        {
            _search.Text = string.Empty;
        }

        _settingSelection = true;
        try
        {
            _list.SelectedItem = row.Entry;
        }
        finally
        {
            _settingSelection = false;
        }
        ShowTerminal(row.Entry, row.Record, page);
        return true;
    }

    private void SetVisibleEntries()
    {
        var query = _search.Text.Trim();
        _settingSelection = true;
        try
        {
            _list.ItemsSource = query.Length == 0 ? _entries : _entries.Where(entry =>
                entry.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Detail?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                || entry.RecordId?.Contains(query, StringComparison.OrdinalIgnoreCase) == true).ToArray();
            _list.SelectedItem = _current?.Entry;
        }
        finally
        {
            _settingSelection = false;
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs args) => SetVisibleEntries();

    private void OnEntrySelected(object sender, SelectionChangedEventArgs args)
    {
        if (!_settingSelection && _list.SelectedItem is LayoutEntry entry && entry != _current?.Entry)
        {
            EntryChanging?.Invoke(this, EventArgs.Empty);
            Show(entry, 0);
        }
    }

    private void ShowTerminal(LayoutEntry entry, TerminalRecord record, int page)
    {
        _title.Text = entry.Title;
        _document.Children.Clear();
        _inspector.Children.Clear();
        _inspector.Children.Add(ExplorePropertyRow.Text(Strings.Get("ClassicRecord_FormId"), entry.RecordId!));
        if (!string.IsNullOrEmpty(entry.Detail))
        {
            _inspector.Children.Add(ExplorePropertyRow.Text(Strings.Get("TerminalLayouts_EditorId"), entry.Detail));
        }
        _inspector.Children.Add(Command("TerminalLayouts_ViewRecord", () => _openRecord(record.FormId)));

        if (page == 0)
        {
            AddText(record.HeaderText, "TerminalLayouts_HeaderText", "Layouts.Terminal.HeaderText");
            for (var index = 0; index < record.MenuItems.Count; index++)
            {
                var itemPage = index + 1;
                var item = new Button { HorizontalAlignment = HorizontalAlignment.Stretch };
                item.Content = new TextBlock
                {
                    Text = record.MenuItems[index].Text ?? Strings.Get("TerminalLayouts_UntitledItem"),
                    TextWrapping = TextWrapping.Wrap
                };
                item.Click += (_, _) => Show(entry, itemPage);
                _document.Children.Add(item);
            }
            return;
        }

        var selected = record.MenuItems[page - 1];
        _document.Children.Add(Command("TerminalLayouts_BackToMenu", () => Show(entry, 0)));
        AddText(selected.Text, "TerminalLayouts_MenuItemText", "Layouts.Terminal.MenuItemText");
        AddText(selected.ResultText, "TerminalLayouts_ResultText", "Layouts.Terminal.ResultText");
        if (selected.DisplayNoteFormId is { } note && note != 0)
        {
            _document.Children.Add(Command("TerminalLayouts_ViewNote", () => _openRecord(note)));
        }
        if (selected.SubTerminal is { } terminal && terminal != 0 && FindForRecord(terminal) is { } linked)
        {
            var link = new Button { Content = linked.Title, HorizontalAlignment = HorizontalAlignment.Stretch };
            link.Click += (_, _) =>
            {
                EntryChanging?.Invoke(this, EventArgs.Empty);
                Show(linked, 0);
            };
            _document.Children.Add(link);
        }
    }

    private void AddText(string? text, string labelKey, string automationId)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var label = Strings.Get(labelKey);
        var plan = CodeBlockPlan.For(text, CodeBlockKind.Inline);
        var block = CodeBlockView.Build(plan, label, automationId, insideListRow: false);
        block.Margin = new Thickness(0);
        var section = new StackPanel { Spacing = 4 };
        section.Children.Add(CodeBlockView.BuildCopyButton(plan, label, automationId));
        section.Children.Add(block);
        _document.Children.Add(section);
    }

    private Button Command(string key, Action click)
    {
        var button = new Button();
        _localization.Bind(button, ContentControl.ContentProperty, key);
        button.Click += (_, _) => click();
        return button;
    }

    public void Dispose()
    {
        _search.TextChanged -= OnSearchChanged;
        _list.SelectionChanged -= OnEntrySelected;
        Workspace.Dispose();
    }
}
